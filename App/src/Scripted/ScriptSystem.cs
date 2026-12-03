namespace BlueHeighliner.Bundler;

/// <summary>
/// What a bundle needs of the Debian-based computer it is installed on, and nothing more: each part that is set has to fit, and a part
/// that is not set does not matter to the bundle. The bundle's id is built from it.
/// </summary>
internal sealed record ScriptSystem
{
    /// <summary>
    /// Gets the distribution the bundle is made for, such as <c>ubuntu</c> or <c>debian</c> (the whole family). A computer fits when it
    /// is that distribution or is based on it, by the <c>ID</c> and <c>ID_LIKE</c> of its <c>os-release</c>.
    /// </summary>
    public required string Distribution { get; init; }

    /// <summary>
    /// Gets the release of the distribution, such as <c>24.04</c>. It fits a computer that is that distribution itself on that release
    /// and on any point release of it (<c>24.04.5</c>); a release with a point (<c>24.04.5</c>) fits only that one. A derivative
    /// numbers its releases differently, so it never fits a release.
    /// </summary>
    public string? Release { get; init; }

    /// <summary>Gets the processor architecture by its dpkg name: <c>amd64</c> or <c>arm64</c>.</summary>
    public required string Architecture { get; init; }

    /// <summary>
    /// Gets the kernel the bundle was made for, such as <c>7.0.0-31</c>, when it carries modules for it. It fits a running kernel
    /// of that version with any suffix (<c>7.0.0-31-generic</c>).
    /// </summary>
    public string? Kernel { get; init; }
}
