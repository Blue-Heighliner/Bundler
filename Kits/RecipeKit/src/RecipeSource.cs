namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// One apt repository of a baseline, written as a <c>deb</c> line of its sources list.
/// </summary>
/// <param name="Uri">The address of the archive, such as <c>http://deb.debian.org/debian</c>.</param>
/// <param name="Suites">The suites to read, such as <c>bookworm</c> and <c>bookworm-updates</c>.</param>
/// <param name="Components">The components to read, such as <c>main</c>.</param>
public sealed record RecipeSource(string Uri, IReadOnlyList<string> Suites, IReadOnlyList<string> Components);
