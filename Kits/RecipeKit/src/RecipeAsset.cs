namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// A file attached to a GitHub release.
/// </summary>
/// <param name="FileName">The file name.</param>
/// <param name="Url">The download address.</param>
/// <param name="Hash">The checksum GitHub states as <c>sha256:HEX</c>, or <see langword="null" /> when it states none.</param>
public sealed record RecipeAsset(string FileName, string Url, string? Hash);
