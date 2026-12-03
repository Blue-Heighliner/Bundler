namespace BlueHeighliner.Bundler;

/// <summary>
/// The baseline a bundle was built against: which system's package list decided what the bundle carries.
/// </summary>
internal sealed record ScriptBaseline
{
    /// <summary>Gets the id of the baseline, from the recipe's <c>recipe.json</c>.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the SHA-256 of the package list, which tells whether two builds used the same one.</summary>
    public required string PackageListSha256 { get; init; }
}
