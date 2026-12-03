namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// A package that was downloaded into a bundle.
/// </summary>
/// <param name="Name">The package name.</param>
/// <param name="Version">Its version.</param>
public sealed record DownloadedPackage(string Name, string Version);
