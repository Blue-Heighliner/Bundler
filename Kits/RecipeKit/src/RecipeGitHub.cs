namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// Finds releases on GitHub.
/// </summary>
public interface IRecipeGitHub
{
    /// <summary>
    /// Finds the newest stable release of a repository whose tag matches a pattern, by the version in the pattern's first group.
    /// </summary>
    /// <param name="repository">The repository, such as <c>owner/name</c>.</param>
    /// <param name="tagPattern">A regular expression for the tag with the version in its first group, such as <c>^v(2\.\d+\.\d+)$</c>.</param>
    /// <param name="assetPatterns">One regular expression for the name of each asset wanted.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The release.</returns>
    /// <exception cref="InvalidOperationException">No stable release has a matching tag, or an asset is missing.</exception>
    Task<RecipeRelease> Newest(string repository, string tagPattern, IReadOnlyList<string> assetPatterns, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class RecipeGitHub(IRecipeWeb web) : IRecipeGitHub
{
    /// <inheritdoc />
    public async Task<RecipeRelease> Newest(string repository, string tagPattern, IReadOnlyList<string> assetPatterns, CancellationToken cancellation = default)
    {
        JsonNode releases = await web.GetJson($"https://api.github.com/repos/{repository}/releases?per_page=100", cancellation);
        (JsonNode Release, string Tag, Version Version)? newest = null;
        foreach (JsonNode? node in releases.AsArray())
        {
            string tag = node!["tag_name"]!.GetValue<string>();
            Match match = Regex.Match(tag, tagPattern);
            if (!match.Success || node["prerelease"]?.GetValue<bool>() == true || node["draft"]?.GetValue<bool>() == true || !Version.TryParse(match.Groups[1].Value, out Version? version))
            {
                continue;
            }

            if (newest is null || version > newest.Value.Version)
            {
                newest = (node, tag, version);
            }
        }

        if (newest is null)
        {
            throw new InvalidOperationException($"{repository}: no stable release has a tag that matches {tagPattern}");
        }

        List<RecipeAsset> assets = [];
        foreach (string pattern in assetPatterns)
        {
            JsonNode asset = newest.Value.Release["assets"]!.AsArray().FirstOrDefault(node => Regex.IsMatch(node!["name"]!.GetValue<string>(), pattern))
                ?? throw new InvalidOperationException($"{repository} {newest.Value.Tag}: no asset matches {pattern}");
            assets.Add(new(asset["name"]!.GetValue<string>(), asset["browser_download_url"]!.GetValue<string>(), asset["digest"]?.GetValue<string>()));
        }

        return new(newest.Value.Tag, assets);
    }
}
