namespace BlueHeighliner.Bundler;

/// <summary>
/// One row of the bundle list.
/// </summary>
internal sealed record BundleStatus
{
    /// <summary>Gets the bundle name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the one line description.</summary>
    public required string Description { get; init; }

    /// <summary>Gets the system the bundle is made for, such as <c>Ubuntu 24.04</c>.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the bundles it needs.</summary>
    public required IReadOnlyList<string> Requires { get; init; }

    /// <summary>Gets where the bundle stands.</summary>
    public required BundleStanding State { get; init; }

    /// <summary>Gets when the bundle file in the Bundles folder was last changed (local time), or <see langword="null" /> when there is none.</summary>
    public DateTime? FileModified { get; init; }

    /// <summary>Gets the number of files the bundle is in: 0 when it is not built, 1 for a single file, more for a bundle in parts.</summary>
    public int FileCount { get; init; }

    /// <summary>Gets why the signature of the bundle file does not verify, or <see langword="null" /> when it does or there is no file.</summary>
    public string? SignatureWarning { get; init; }

    /// <summary>Gets what is wrong with the bundle's parts (one is missing, for example), or <see langword="null" /> when nothing is.</summary>
    public string? FileProblem { get; init; }
}
