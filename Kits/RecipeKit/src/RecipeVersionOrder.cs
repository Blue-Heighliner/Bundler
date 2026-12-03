namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// Orders version numbers number by number, so that <c>10.0.2</c> comes after <c>9.9.9</c>.
/// </summary>
internal sealed class RecipeVersionOrder : IComparer<string>
{
    /// <inheritdoc />
    public int Compare(string? left, string? right)
        => string.CompareOrdinal(Key(left ?? string.Empty), Key(right ?? string.Empty));

    private string Key(string version)
        => Regex.Replace(version, @"\d+", match => match.Value.PadLeft(10, '0'));
}
