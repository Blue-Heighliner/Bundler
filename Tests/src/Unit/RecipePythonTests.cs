namespace BlueHeighliner.Bundler.Tests;

public sealed class RecipePythonTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly Mock<ICommandRunner> runner = new();
    private readonly Mock<IScriptOutput> output = new();
    private readonly List<ScriptCommand> commands = [];
    private readonly Dictionary<string, string> wheels = [];
    private bool pipWorks = true;
    private readonly RecipePython python;

    public RecipePythonTests()
    {
        runner.Setup(r => r.Run(It.IsAny<ScriptCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync((ScriptCommand command, CancellationToken _) =>
        {
            commands.Add(command);
            if (command.Arguments.Contains("download"))
            {
                string target = command.Arguments[command.Arguments.ToList().IndexOf("-d") + 1];
                foreach ((string file, string metadata) in wheels)
                {
                    using ZipArchive zip = ZipFile.Open(Path.Combine(target, file), ZipArchiveMode.Create);
                    using StreamWriter writer = new(zip.CreateEntry($"{file.Split('-')[0]}-1.dist-info/METADATA").Open());
                    writer.Write(metadata);
                }
            }

            return new ScriptCommandResult(command.Arguments.Contains("--version") && !pipWorks ? 1 : 0, string.Empty, string.Empty);
        });
        python = new(runner.Object, output.Object, new RecipeLicenses());
    }

    public void Dispose()
        => directory.Dispose();

    private static string Metadata(string name, string version, string license)
        => $"Metadata-Version: 2.1\nName: {name}\nVersion: {version}\n{license}\n\nbody\n";

    [Fact]
    public async Task Download_AsksPipForWheelsOfTheTargetPython()
    {
        wheels["chromadb-1.5.9-py3-none-any.whl"] = Metadata("chromadb", "1.5.9", "License-Expression: Apache-2.0");

        IReadOnlyList<RecipeWheel> found = await python.Download(directory.Combine("wheels"), ["chromadb", "ollama"], "3.12");

        ScriptCommand download = Assert.Single(commands, command => command.Arguments.Contains("download"));
        Assert.Contains("--only-binary=:all:", download.Arguments);
        Assert.Equal("3.12", download.Arguments[download.Arguments.ToList().IndexOf("--python-version") + 1]);
        Assert.Contains("cp312", download.Arguments);
        Assert.Contains("manylinux_2_28_x86_64", download.Arguments);
        Assert.Equal(["chromadb", "ollama"], download.Arguments.TakeLast(2));
        Assert.Equal(new RecipeWheel("chromadb", "1.5.9", "chromadb-1.5.9-py3-none-any.whl", "Apache-2.0", false), Assert.Single(found));
    }

    [Theory]
    [InlineData("License: MIT License", "MIT", false)]
    [InlineData("License: Apache Software License", "Apache-2.0", false)]
    [InlineData("Classifier: License :: OSI Approved :: BSD License", "BSD-3-Clause", false)]
    [InlineData("License-Expression: MIT AND (Apache-2.0 OR BSD-2-Clause)", "MIT AND (Apache-2.0 OR BSD-2-Clause)", false)]
    [InlineData("License-Expression: GPL-3.0-only", "GPL-3.0-only", true)]
    [InlineData("Summary: nothing", "unknown", true)]
    public async Task Download_ReadsTheLicenseFromTheMetadata(string line, string license, bool needsReview)
    {
        wheels["thing-1.0-py3-none-any.whl"] = Metadata("thing", "1.0", line);

        RecipeWheel wheel = Assert.Single(await python.Download(directory.Combine("wheels"), ["thing"], "3.12"));

        Assert.Equal(license, wheel.License);
        Assert.Equal(needsReview, wheel.NeedsReview);
    }

    [Fact]
    public async Task Download_ALicenseAPersonAllowed_NeedsNoReview()
    {
        wheels["thing-1.0-py3-none-any.whl"] = Metadata("Thing", "1.0", "License-Expression: GPL-3.0-only");

        RecipeWheel wheel = Assert.Single(await python.Download(directory.Combine("wheels"), ["thing"], "3.12", new Dictionary<string, string> { ["thing"] = "LGPL-3.0" }));

        Assert.False(wheel.NeedsReview);
        Assert.Equal("LGPL-3.0 (reviewed)", wheel.License);
    }

    [Fact]
    public async Task Download_WithoutPip_Fails()
    {
        pipWorks = false;

        await Assert.ThrowsAsync<InvalidOperationException>(() => python.Download(directory.Combine("wheels"), ["thing"], "3.12"));
    }

    [Fact]
    public void Format_ListsEveryWheelWithItsStatus()
        => Assert.Equal("a\t1\tOK\tMIT\nb\t2\tREVIEW\tGPL\n", python.Format([new("a", "1", "a.whl", "MIT", false), new("b", "2", "b.whl", "GPL", true)]));
}
