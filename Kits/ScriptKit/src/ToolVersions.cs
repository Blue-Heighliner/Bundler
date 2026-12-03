namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// Compares the versions of programs that are not Debian packages (<c>26.13.1</c>, <c>3.15.2</c>).
/// </summary>
public interface IToolVersions
{
    /// <summary>Compares two versions number by number.</summary>
    /// <param name="left">One version.</param>
    /// <param name="right">The other.</param>
    /// <returns>Less than zero, zero or more than zero as <paramref name="left" /> is older, the same or newer.</returns>
    int Compare(string left, string right);

    /// <summary>Finds the first dotted version in some text, such as the output of <c>--version</c>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The version, or an empty string when there is none.</returns>
    string Find(string text);
}

/// <inheritdoc />
internal sealed partial class ToolVersions : IToolVersions
{
    /// <inheritdoc />
    public int Compare(string left, string right)
    {
        List<string> a = Tokens(left);
        List<string> b = Tokens(right);
        for (int index = 0; index < Math.Min(a.Count, b.Count); index++)
        {
            bool numbers = char.IsDigit(a[index][0]) && char.IsDigit(b[index][0]);
            int result = numbers ? CompareNumbers(a[index], b[index]) : string.CompareOrdinal(a[index], b[index]);
            if (result != 0)
            {
                return result;
            }
        }

        return a.Count.CompareTo(b.Count);
    }

    /// <inheritdoc />
    public string Find(string text)
        => VersionPattern().Match(text) is { Success: true } match ? match.Value : string.Empty;

    [GeneratedRegex(@"[0-9]+(\.[0-9]+)+")]
    private static partial Regex VersionPattern();

    [GeneratedRegex(@"[0-9]+|[^0-9]+")]
    private static partial Regex TokenPattern();

    private List<string> Tokens(string version)
        => TokenPattern().Matches(version).Select(match => match.Value).ToList();

    private int CompareNumbers(string left, string right)
    {
        string a = left.TrimStart('0');
        string b = right.TrimStart('0');
        return a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a, b);
    }
}
