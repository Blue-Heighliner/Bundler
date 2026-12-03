namespace BlueHeighliner.Bundler.Tests;

public sealed class RecipeMarketplaceTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly Mock<IRecipeWeb> web = new();
    private readonly Dictionary<string, string> manifests = [];
    private readonly List<string> downloaded = [];
    private readonly RecipeMarketplace marketplace;

    public RecipeMarketplaceTests()
    {
        web.Setup(w => w.Download(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).Returns((string url, string path, string? _, CancellationToken _) =>
        {
            downloaded.Add(url);
            using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create);
            using StreamWriter writer = new(zip.CreateEntry("extension/package.json").Open());
            writer.Write(manifests.GetValueOrDefault(url, "{}"));
            return Task.CompletedTask;
        });
        marketplace = new(web.Object, Mock.Of<IScriptOutput>());
    }

    public void Dispose()
        => directory.Dispose();

    private void Offer(string id, params string[] versions)
        => web.Setup(w => w.PostJson("https://marketplace.visualstudio.com/_apis/public/gallery/extensionquery", It.Is<JsonNode>(body => body.ToJsonString().Contains($"\"{id}\"")), It.IsAny<CancellationToken>())).ReturnsAsync(JsonNode.Parse(
            $$"""
            { "results": [ { "extensions": [ { "versions": [ {{string.Join(',', versions.Select(version => $$"""{ "version": "{{version}}", "files": [ { "assetType": "Microsoft.VisualStudio.Services.VSIXPackage", "source": "https://example.test/{{id}}/{{version}}.vsix" } ] }"""))}} ] } ] } ] }
            """)!);

    [Fact]
    public async Task Fetch_TakesTheHighestRelease_AndWritesTheTable()
    {
        Offer("a.b", "1.5.0", "2.1.0", "2.0.5", "10.0.0");

        IReadOnlyList<RecipeExtension> packages = await marketplace.Fetch(directory.Combine("ext"), ["a.b"]);

        RecipeExtension found = Assert.Single(packages);
        Assert.Equal("10.0.0", found.Version);
        Assert.Equal(["https://example.test/a.b/10.0.0.vsix"], downloaded);
        Assert.Equal("a.b\t10.0.0\ta.b-10.0.0.vsix\n", File.ReadAllText(directory.Combine("ext", "extensions.tsv")));
    }

    [Fact]
    public async Task Fetch_DependenciesComeBeforeTheExtensionThatNeedsThem_AndAreFetchedOnce()
    {
        Offer("a.b", "1.0.0");
        Offer("c.d", "2.0.0");
        manifests["https://example.test/a.b/1.0.0.vsix"] = "{\"extensionDependencies\": [\"c.d\"], \"extensionPack\": [\"c.d\"]}";

        IReadOnlyList<RecipeExtension> packages = await marketplace.Fetch(directory.Combine("ext"), ["a.b", "c.d"]);

        Assert.Equal(["c.d", "a.b"], packages.Select(package => package.Id));
        Assert.Equal(2, downloaded.Count);
    }

    [Fact]
    public async Task Fetch_PreReleasesAndOtherPlatformsAreSkipped()
    {
        web.Setup(w => w.PostJson(It.IsAny<string>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>())).ReturnsAsync(JsonNode.Parse(
            """
            { "results": [ { "extensions": [ { "versions": [
              { "version": "3.0.0", "properties": [ { "key": "Microsoft.VisualStudio.Code.PreRelease", "value": "true" } ], "files": [ { "assetType": "Microsoft.VisualStudio.Services.VSIXPackage", "source": "https://example.test/pre.vsix" } ] },
              { "version": "2.9.0", "targetPlatform": "win32-x64", "files": [ { "assetType": "Microsoft.VisualStudio.Services.VSIXPackage", "source": "https://example.test/win.vsix" } ] },
              { "version": "2.0.0", "targetPlatform": "linux-x64", "files": [ { "assetType": "Microsoft.VisualStudio.Services.VSIXPackage", "source": "https://example.test/linux.vsix" } ] }
            ] } ] } ] }
            """)!);

        IReadOnlyList<RecipeExtension> packages = await marketplace.Fetch(directory.Combine("ext"), ["a.b"]);

        Assert.Equal("2.0.0", Assert.Single(packages).Version);
    }

    [Fact]
    public async Task Fetch_AnUnknownExtension_Throws()
    {
        web.Setup(w => w.PostJson(It.IsAny<string>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>())).ReturnsAsync(JsonNode.Parse("""{ "results": [ { "extensions": [] } ] }""")!);

        await Assert.ThrowsAsync<InvalidOperationException>(() => marketplace.Fetch(directory.Combine("ext"), ["a.b"]));
    }
}
