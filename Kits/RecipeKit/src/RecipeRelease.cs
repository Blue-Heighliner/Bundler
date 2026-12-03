namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// A stable release on GitHub with the assets a recipe asked for.
/// </summary>
/// <param name="Tag">The tag of the release, such as <c>v2.2.5</c>.</param>
/// <param name="Assets">The assets, in the order of the patterns asked for.</param>
public sealed record RecipeRelease(string Tag, IReadOnlyList<RecipeAsset> Assets);
