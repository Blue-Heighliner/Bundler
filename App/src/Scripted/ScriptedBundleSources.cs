namespace BlueHeighliner.Bundler;

/// <summary>
/// Where what is known about one recipe bundle comes from. At least one of the three is there.
/// </summary>
internal sealed record ScriptedBundleSources
{
    /// <summary>Gets the bundle id.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the manifest saved with the install records.</summary>
    public ScriptManifest? Installed { get; init; }

    /// <summary>Gets the manifest in the bundle file.</summary>
    public ScriptManifest? File { get; init; }

    /// <summary>Gets the recipe.</summary>
    public Recipe? Recipe { get; init; }

    /// <summary>Gets the folder of the recipe.</summary>
    public string? RecipeDirectory { get; init; }
}
