namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// The system the bundle is made for, as <c>system</c> in the recipe's <c>recipe.json</c> says it, so a build script does not say it a
/// second time.
/// </summary>
public sealed record RecipeTarget
{
    /// <summary>Gets the distribution, such as <c>ubuntu</c>.</summary>
    public required string Distribution { get; init; }

    /// <summary>Gets the architecture by its dpkg name, such as <c>amd64</c>.</summary>
    public required string Architecture { get; init; }

    /// <summary>Gets the release, such as <c>24.04</c>, or <see langword="null" /> when any fits.</summary>
    public string? Release { get; init; }

    /// <summary>Gets the kernel without its flavour, such as <c>7.0.0-31</c>, or <see langword="null" /> when any fits.</summary>
    public string? Kernel { get; init; }
}
