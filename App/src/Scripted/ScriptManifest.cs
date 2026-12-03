namespace BlueHeighliner.Bundler;

/// <summary>
/// What a recipe bundle says about itself in <c>manifest.json</c>, enough to list, check and show it without its recipe.
/// </summary>
internal sealed record ScriptManifest
{
    /// <summary>Gets the version of the manifest and bundle layout.</summary>
    public required int Format { get; init; }

    /// <summary>Gets the name of the bundle, such as <c>gimp</c>.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the bundle id, built from the name and <see cref="System" />.</summary>
    public required string Id { get; init; }

    /// <summary>Gets what the bundle is for.</summary>
    public required string Description { get; init; }

    /// <summary>Gets the position among the bundles.</summary>
    public int Order { get; init; } = 1000;

    /// <summary>Gets the bundles it needs.</summary>
    public IReadOnlyList<string> Requires { get; init; } = [];

    /// <summary>Gets what it needs of a computer.</summary>
    public required ScriptSystem System { get; init; }

    /// <summary>Gets the version of the protocol the install script speaks.</summary>
    public required int Protocol { get; init; }

    /// <summary>Gets the major version of .NET the install script is compiled for.</summary>
    public required int Runtime { get; init; }

    /// <summary>Gets the baseline its packages were resolved against, or <see langword="null" /> when it carries none.</summary>
    public ScriptBaseline? Baseline { get; init; }

    /// <summary>Gets the services table.</summary>
    public required IReadOnlyList<ScriptService> Services { get; init; }

    /// <summary>Gets the full text of every license the services name.</summary>
    public IReadOnlyDictionary<string, string> Licenses { get; init; } = new Dictionary<string, string>();
}
