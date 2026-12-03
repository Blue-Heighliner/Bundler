namespace BlueHeighliner.Bundler;

/// <summary>
/// What this computer is, to compare with what a bundle needs.
/// </summary>
internal sealed record SystemFacts
{
    /// <summary>Gets the processor architecture by its dpkg name.</summary>
    public required string Architecture { get; init; }

    /// <summary>Gets the distribution (<c>ID</c> of <c>os-release</c>), when it is known.</summary>
    public string? Distribution { get; init; }

    /// <summary>
    /// Gets what the distribution is based on, nearest first and starting with the distribution itself: <c>ID</c> then <c>ID_LIKE</c> of
    /// <c>os-release</c>, such as <c>ubuntu, debian</c> or <c>linuxmint, ubuntu, debian</c>.
    /// </summary>
    public IReadOnlyList<string> Lineage { get; init; } = [];

    /// <summary>Gets the release with its point release when the system says it (<c>24.04.5</c>), else the release.</summary>
    public string? Release { get; init; }

    /// <summary>Gets the running kernel, such as <c>7.0.0-43-generic</c>.</summary>
    public string? Kernel { get; init; }
}
