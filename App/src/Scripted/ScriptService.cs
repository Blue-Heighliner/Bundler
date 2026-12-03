namespace BlueHeighliner.Bundler;

/// <summary>
/// A row of the services table a recipe bundle carries.
/// </summary>
internal sealed record ScriptService
{
    /// <summary>Gets the service in a few words.</summary>
    public required string Service { get; init; }

    /// <summary>Gets the component of the build whose version the row shows, in a recipe.</summary>
    public string? Component { get; init; }

    /// <summary>Gets the version.</summary>
    public string Version { get; init; } = "-";

    /// <summary>Gets what it is.</summary>
    public required string Description { get; init; }

    /// <summary>Gets the short license names.</summary>
    public required IReadOnlyList<string> Licenses { get; init; }

    /// <summary>Gets what may be done with it.</summary>
    public required string Usage { get; init; }
}
