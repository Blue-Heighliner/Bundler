namespace BlueHeighliner.Bundler;

/// <summary>
/// The facts about a bundle in its recipe's <c>recipe.json</c>, which Bundler reads without running any code. The id of the bundle,
/// and the name of the recipe's folder, is built from <see cref="Name" /> and <see cref="System" />. A recipe that downloads Debian
/// packages also has a <see cref="Baseline" />.
/// </summary>
internal sealed record Recipe
{
    /// <summary>Gets the name of the bundle, such as <c>gimp</c>.</summary>
    public required string Name { get; init; }

    /// <summary>Gets what the bundle is for.</summary>
    public required string Description { get; init; }

    /// <summary>Gets what the bundle needs of a computer to install and work, and nothing more.</summary>
    public required ScriptSystem System { get; init; }

    /// <summary>Gets what Debian packages are resolved against, an input of the build and not a requirement of the bundle; <see langword="null" /> when the recipe downloads none.</summary>
    public RecipeBaselineEntry? Baseline { get; init; }

    /// <summary>Gets the position among the bundles.</summary>
    public int Order { get; init; } = 1000;

    /// <summary>Gets the bundles it needs.</summary>
    public IReadOnlyList<string> Requires { get; init; } = [];

    /// <summary>Gets the file of each license the services table names: short name to the path of its full text in the recipe folder.</summary>
    public required IReadOnlyDictionary<string, string> Licenses { get; init; }

    /// <summary>Gets the services table.</summary>
    public required IReadOnlyList<ScriptService> Services { get; init; }

    /// <summary>
    /// Finds the file with the text of a license.
    /// </summary>
    /// <param name="folder">The recipe folder.</param>
    /// <param name="license">The short name of the license.</param>
    /// <returns>The full path, or <see langword="null" /> when <see cref="Licenses" /> has no entry for the name or the entry points outside the recipe folder.</returns>
    public string? LicenseFile(string folder, string license)
        => Licenses.TryGetValue(license, out string? path) && Path.GetFullPath(Path.Combine(folder, path)) is string full && full.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? full
            : null;
}
