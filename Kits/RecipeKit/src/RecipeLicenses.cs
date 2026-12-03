namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// Judges the license expressions that packages state: permissive ones need no review, any other has to be read by a person first.
/// </summary>
internal interface IRecipeLicenses
{
    /// <summary>Tells whether every license of an SPDX expression is on the permissive list.</summary>
    /// <param name="expression">The expression, such as <c>MIT AND (Apache-2.0 OR BSD-2-Clause)</c>.</param>
    /// <returns>Whether it is.</returns>
    bool IsPermissive(string expression);
}

/// <inheritdoc />
internal sealed partial class RecipeLicenses : IRecipeLicenses
{
    private readonly HashSet<string> permissive = new(StringComparer.Ordinal)
    {
        "MIT", "MIT-0", "Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "0BSD", "ISC", "MS-PL", "Zlib", "Unlicense", "CC0-1.0",
        "BSL-1.0", "MPL-2.0", "Python-2.0", "PSF-2.0", "PostgreSQL", "X11", "WTFPL", "BlueOak-1.0.0",
    };

    /// <inheritdoc />
    public bool IsPermissive(string expression)
    {
        string[] ids = [.. SeparatorPattern().Split(expression).Where(token => token.Length > 0 && token is not ("OR" or "AND" or "WITH")).Select(token => token.TrimEnd('+'))];
        return ids.Length > 0 && ids.All(id => permissive.Contains(id) || id.EndsWith("exception", StringComparison.Ordinal));
    }

    [GeneratedRegex(@"[\s()]+")]
    private static partial Regex SeparatorPattern();
}
