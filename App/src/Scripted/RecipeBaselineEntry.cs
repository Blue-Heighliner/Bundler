namespace BlueHeighliner.Bundler;

/// <summary>
/// The <c>baseline</c> of a recipe's <c>recipe.json</c>, as far as Bundler reads it: which system's package list the Debian packages are
/// resolved against. The list is the recipe's <c>installed-packages.txt</c>; the apt sources beside the id are read by the build recipe's kit.
/// </summary>
internal sealed record RecipeBaselineEntry
{
    /// <summary>Gets the id of the baseline, such as <c>ubuntu-24.04.5-desktop-amd64</c>.</summary>
    public required string Id { get; init; }
}
