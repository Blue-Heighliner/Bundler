namespace BlueHeighliner.Bundler.Tests;

public sealed class RecipeWebTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly Mock<ICommandRunner> runner = new();
    private readonly Mock<IScriptOutput> output = new();
    private readonly Dictionary<string, string> pages = [];
    private readonly List<string> requests = [];
    private readonly RecipeWeb web;

    public RecipeWebTests()
    {
        runner.Setup(r => r.Run(It.IsAny<ScriptCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ScriptCommandResult(1, string.Empty, string.Empty));
        web = new(new(new FakeHandler(this)), directory.Combine("cache"), runner.Object, output.Object);
    }

    public void Dispose()
        => directory.Dispose();

    private static string Sha256(string text)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private string Cached(string url, string name)
        => directory.Combine("cache", $"{Sha256(url)[..16]}-{name}");

    [Fact]
    public async Task GetString_ReturnsThePage()
    {
        pages["https://x/index"] = "hello";

        Assert.Equal("hello", await web.GetString("https://x/index"));
    }

    [Fact]
    public async Task GetString_ANotFound_Throws()
        => await Assert.ThrowsAsync<HttpRequestException>(() => web.GetString("https://x/missing"));

    [Fact]
    public async Task GetJson_ParsesThePage()
    {
        pages["https://x/a.json"] = "{\"version\": \"1.2.3\"}";

        Assert.Equal("1.2.3", (await web.GetJson("https://x/a.json"))["version"]!.GetValue<string>());
    }

    [Fact]
    public async Task Download_PutsTheFileInPlace_AndKeepsItInTheCache()
    {
        pages["https://x/a.bin"] = "payload";
        string target = directory.Combine("out", "a.bin");

        await web.Download("https://x/a.bin", target, $"sha256:{Sha256("payload")}");

        Assert.Equal("payload", File.ReadAllText(target));
        Assert.Equal("payload", File.ReadAllText(Cached("https://x/a.bin", "a.bin")));
    }

    [Fact]
    public async Task Download_AFileThatIsInTheCacheAndMatches_IsNotFetchedAgain()
    {
        pages["https://x/a.bin"] = "payload";
        string hash = $"sha256:{Sha256("payload")}";
        await web.Download("https://x/a.bin", directory.Combine("one", "a.bin"), hash);
        requests.Clear();

        await web.Download("https://x/a.bin", directory.Combine("two", "a.bin"), hash);

        Assert.Empty(requests);
        Assert.Equal("payload", File.ReadAllText(directory.Combine("two", "a.bin")));
    }

    [Fact]
    public async Task Download_AWrongChecksum_FailsAndLeavesNothingInTheCache()
    {
        pages["https://x/a.bin"] = "payload";

        await Assert.ThrowsAsync<InvalidOperationException>(() => web.Download("https://x/a.bin", directory.Combine("out", "a.bin"), $"sha256:{Sha256("other")}"));

        Assert.False(File.Exists(Cached("https://x/a.bin", "a.bin")));
        Assert.False(File.Exists(Cached("https://x/a.bin", "a.bin") + ".partial"));
    }

    [Fact]
    public async Task Download_ACachedFileWithAWrongChecksum_IsFetchedAgain()
    {
        directory.Write(Path.GetRelativePath(directory.Path, Cached("https://x/a.bin", "a.bin")), "stale");
        pages["https://x/a.bin"] = "payload";

        await web.Download("https://x/a.bin", directory.Combine("out", "a.bin"), $"sha256:{Sha256("payload")}");

        Assert.Equal("payload", File.ReadAllText(directory.Combine("out", "a.bin")));
    }

    [Fact]
    public async Task Download_TwoFilesOfOneNameFromDifferentAddresses_AreNotMixedUp()
    {
        pages["https://one/LICENSE"] = "terms of one";
        pages["https://two/LICENSE"] = "terms of two";

        await web.Download("https://one/LICENSE", directory.Combine("first", "LICENSE"));
        await web.Download("https://two/LICENSE", directory.Combine("second", "LICENSE"));

        Assert.Equal("terms of one", File.ReadAllText(directory.Combine("first", "LICENSE")));
        Assert.Equal("terms of two", File.ReadAllText(directory.Combine("second", "LICENSE")));
    }

    [Fact]
    public async Task Download_AnUnknownHashKind_Fails()
    {
        pages["https://x/a.bin"] = "payload";

        await Assert.ThrowsAsync<FormatException>(() => web.Download("https://x/a.bin", directory.Combine("out", "a.bin"), "md5:00"));
    }

    private sealed class FakeHandler(RecipeWebTests test) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string url = request.RequestUri!.ToString();
            test.requests.Add(url);
            return Task.FromResult(test.pages.TryGetValue(url, out string? text) ? new HttpResponseMessage { Content = new StringContent(text) } : new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
        }
    }
}
