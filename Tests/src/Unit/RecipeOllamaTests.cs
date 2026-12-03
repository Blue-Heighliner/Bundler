namespace BlueHeighliner.Bundler.Tests;

public sealed class RecipeOllamaTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly Mock<ICommandRunner> runner = new();
    private readonly Mock<IScriptOutput> output = new();
    private readonly Dictionary<string, byte[]> blobs = [];
    private readonly List<string> requests = [];
    private readonly string manifest;
    private readonly string configHex;
    private readonly string weightsHex;
    private readonly RecipeOllama ollama;

    public RecipeOllamaTests()
    {
        runner.Setup(r => r.Run(It.IsAny<ScriptCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ScriptCommandResult(1, string.Empty, string.Empty));
        byte[] config = Encoding.UTF8.GetBytes("{\"model_type\":\"25.2B\",\"file_type\":\"Q4_K_M\",\"requires\":\"0.20.0\"}");
        byte[] weights = new byte[(70 << 20) + 5];
        new Random(1).NextBytes(weights);
        byte[] license = Encoding.UTF8.GetBytes("Apache License");
        configHex = Convert.ToHexStringLower(SHA256.HashData(config));
        weightsHex = Convert.ToHexStringLower(SHA256.HashData(weights));
        string licenseHex = Convert.ToHexStringLower(SHA256.HashData(license));
        blobs[configHex] = config;
        blobs[weightsHex] = weights;
        blobs[licenseHex] = license;
        manifest = $$"""
            {"config": {"digest": "sha256:{{configHex}}", "size": {{config.Length}}},
             "layers": [
               {"mediaType": "application/vnd.ollama.image.model", "digest": "sha256:{{weightsHex}}", "size": {{weights.Length}}},
               {"mediaType": "application/vnd.ollama.image.license", "digest": "sha256:{{licenseHex}}", "size": {{license.Length}}}
             ]}
            """;
        ollama = new(new(new FakeHandler(this)), directory.Combine("cache"), runner.Object, output.Object);
    }

    public void Dispose()
        => directory.Dispose();

    [Fact]
    public async Task Fetch_DownloadsTheFilesInPieces_AndWritesTheManifestAndTheLicense()
    {
        RecipeModel model = await ollama.Fetch("m", "t", directory.Combine("out"));

        Assert.Equal(new RecipeModel("25.2B", "Q4_K_M", "0.20.0", blobs.Values.Sum(blob => (long)blob.Length)), model);
        Assert.Equal(blobs[weightsHex], File.ReadAllBytes(directory.Combine("out", "blobs", $"sha256-{weightsHex}")));
        Assert.Equal(manifest, File.ReadAllText(directory.Combine("out", "manifests", "registry.ollama.ai", "library", "m", "t")));
        Assert.Equal("Apache License", File.ReadAllText(directory.Combine("out", "LICENSE.txt")));
        Assert.Contains(requests, request => request.Contains("range 33554432-67108863"));
    }

    [Fact]
    public async Task Fetch_FilesAlreadyInTheCache_AreNotDownloadedAgain()
    {
        await ollama.Fetch("m", "t", directory.Combine("one"));
        requests.Clear();

        await ollama.Fetch("m", "t", directory.Combine("two"));

        Assert.DoesNotContain(requests, request => request.Contains("/blobs/"));
        Assert.Equal(blobs[weightsHex], File.ReadAllBytes(directory.Combine("two", "blobs", $"sha256-{weightsHex}")));
    }

    [Fact]
    public async Task Fetch_ADamagedFile_Fails_AndLeavesNothingInTheCache()
    {
        blobs[weightsHex][10] ^= 0xFF;

        await Assert.ThrowsAsync<InvalidOperationException>(() => ollama.Fetch("m", "t", directory.Combine("out")));

        Assert.False(File.Exists(directory.Combine("cache", "blobs", $"sha256-{weightsHex}")));
    }

    private sealed class FakeHandler(RecipeOllamaTests test) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            if (path.Contains("/manifests/"))
            {
                return Task.FromResult(new HttpResponseMessage { Content = new StringContent(test.manifest), RequestMessage = request });
            }

            byte[] blob = test.blobs[path[(path.LastIndexOf("sha256:", StringComparison.Ordinal) + 7)..]];
            RangeHeaderValue? range = request.Headers.Range;
            test.requests.Add(range is null ? path : $"{path} range {range.Ranges.First().From}-{range.Ranges.First().To}");
            if (range is null)
            {
                return Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent(blob), RequestMessage = request });
            }

            long from = range.Ranges.First().From!.Value;
            long to = Math.Min(range.Ranges.First().To!.Value, blob.Length - 1);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.PartialContent) { Content = new ByteArrayContent(blob[(int)from..(int)(to + 1)]), RequestMessage = request });
        }
    }
}
