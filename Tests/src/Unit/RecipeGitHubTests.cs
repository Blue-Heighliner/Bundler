namespace BlueHeighliner.Bundler.Tests;

public sealed class RecipeGitHubTests
{
    private readonly Mock<IRecipeWeb> web = new();
    private readonly RecipeGitHub github;

    public RecipeGitHubTests()
        => github = new(web.Object);

    private void Releases(string json)
        => web.Setup(w => w.GetJson("https://api.github.com/repos/o/r/releases?per_page=100", It.IsAny<CancellationToken>())).ReturnsAsync(JsonNode.Parse(json)!);

    [Fact]
    public async Task Newest_TakesTheHighestStableVersionWhoseTagMatches()
    {
        Releases("""
            [
              {"tag_name": "v1.9.0", "assets": [{"name": "a.tgz", "browser_download_url": "https://d/1.9", "digest": "sha256:aa"}]},
              {"tag_name": "v2.10.0", "assets": [{"name": "a.tgz", "browser_download_url": "https://d/2.10", "digest": "sha256:bb"}]},
              {"tag_name": "v2.9.0", "assets": [{"name": "a.tgz", "browser_download_url": "https://d/2.9"}]},
              {"tag_name": "v3.0.0", "prerelease": true, "assets": [{"name": "a.tgz", "browser_download_url": "https://d/3"}]},
              {"tag_name": "nightly", "assets": []}
            ]
            """);

        RecipeRelease release = await github.Newest("o/r", @"^v(\d+\.\d+\.\d+)$", [@"^a\.tgz$"]);

        Assert.Equal("v2.10.0", release.Tag);
        Assert.Equal(new RecipeAsset("a.tgz", "https://d/2.10", "sha256:bb"), Assert.Single(release.Assets));
    }

    [Fact]
    public async Task Newest_OnlyReleasesOfTheWantedLineCount()
    {
        Releases("""[{"tag_name": "v1.9.0", "assets": []}, {"tag_name": "v2.1.0", "assets": []}]""");

        Assert.Equal("v2.1.0", (await github.Newest("o/r", @"^v(2\.\d+\.\d+)$", [])).Tag);
    }

    [Fact]
    public async Task Newest_AssetsComeInTheOrderOfThePatterns_WithoutAChecksumWhenNoneIsStated()
    {
        Releases("""[{"tag_name": "v1.0.0", "assets": [{"name": "b.zip", "browser_download_url": "https://d/b"}, {"name": "a.zip", "browser_download_url": "https://d/a"}]}]""");

        RecipeRelease release = await github.Newest("o/r", @"^v(\d+\.\d+\.\d+)$", [@"^a\.zip$", @"^b\.zip$"]);

        Assert.Equal(["a.zip", "b.zip"], release.Assets.Select(asset => asset.FileName));
        Assert.All(release.Assets, asset => Assert.Null(asset.Hash));
    }

    [Fact]
    public async Task Newest_WithoutAMatchingTag_Fails()
    {
        Releases("""[{"tag_name": "nightly", "assets": []}]""");

        await Assert.ThrowsAsync<InvalidOperationException>(() => github.Newest("o/r", @"^v(\d+\.\d+\.\d+)$", []));
    }

    [Fact]
    public async Task Newest_AMissingAsset_Fails()
    {
        Releases("""[{"tag_name": "v1.0.0", "assets": []}]""");

        await Assert.ThrowsAsync<InvalidOperationException>(() => github.Newest("o/r", @"^v(\d+\.\d+\.\d+)$", [@"^a\.zip$"]));
    }
}
