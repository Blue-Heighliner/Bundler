namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// Compares Debian package versions the way dpkg orders them.
/// </summary>
internal interface IDebianVersions
{
    /// <summary>Compares two versions.</summary>
    /// <param name="left">One version.</param>
    /// <param name="right">The other.</param>
    /// <returns>Less than zero, zero or more than zero as <paramref name="left" /> is older, the same or newer.</returns>
    int Compare(string left, string right);
}

/// <inheritdoc />
internal sealed class DebianVersions : IDebianVersions
{
    /// <inheritdoc />
    public int Compare(string left, string right)
    {
        (int epochA, string upstreamA, string revisionA) = Split(left);
        (int epochB, string upstreamB, string revisionB) = Split(right);
        if (epochA != epochB)
        {
            return epochA.CompareTo(epochB);
        }

        int upstream = ComparePart(upstreamA, upstreamB);
        return upstream != 0 ? upstream : ComparePart(revisionA, revisionB);
    }

    private (int Epoch, string Upstream, string Revision) Split(string version)
    {
        int epoch = 0;
        int colon = version.IndexOf(':');
        if (colon > 0 && int.TryParse(version[..colon], out int parsed))
        {
            epoch = parsed;
            version = version[(colon + 1)..];
        }

        int dash = version.LastIndexOf('-');
        return dash < 0 ? (epoch, version, string.Empty) : (epoch, version[..dash], version[(dash + 1)..]);
    }

    private int ComparePart(string left, string right)
    {
        int a = 0;
        int b = 0;
        while (a < left.Length || b < right.Length)
        {
            int firstDifference = 0;
            while ((a < left.Length && !char.IsDigit(left[a])) || (b < right.Length && !char.IsDigit(right[b])))
            {
                int orderA = a < left.Length ? Order(left[a]) : 0;
                int orderB = b < right.Length ? Order(right[b]) : 0;
                if (orderA != orderB)
                {
                    return orderA.CompareTo(orderB);
                }

                a++;
                b++;
            }

            while (a < left.Length && left[a] == '0')
            {
                a++;
            }

            while (b < right.Length && right[b] == '0')
            {
                b++;
            }

            while (a < left.Length && char.IsDigit(left[a]) && b < right.Length && char.IsDigit(right[b]))
            {
                if (firstDifference == 0)
                {
                    firstDifference = left[a].CompareTo(right[b]);
                }

                a++;
                b++;
            }

            if (a < left.Length && char.IsDigit(left[a]))
            {
                return 1;
            }

            if (b < right.Length && char.IsDigit(right[b]))
            {
                return -1;
            }

            if (firstDifference != 0)
            {
                return firstDifference;
            }
        }

        return 0;
    }

    private int Order(char character)
    {
        if (character == '~')
        {
            return -1;
        }

        if (char.IsDigit(character))
        {
            return 0;
        }

        return char.IsLetter(character) ? character : character + 256;
    }
}
