namespace BlueHeighliner.Bundler;

/// <summary>
/// A bundle file in the Bundles folder that cannot be installed.
/// </summary>
internal sealed record UnusableFile
{
    /// <summary>Gets the name of the file, or of the first of its parts.</summary>
    public required string File { get; init; }

    /// <summary>Gets why it cannot be installed.</summary>
    public required string Reason { get; init; }
}
