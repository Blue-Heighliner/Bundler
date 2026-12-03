namespace BlueHeighliner.Bundler.Tests;

public sealed class ArchiveToolScriptTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly Mock<IToolSetup> tools = new();
    private readonly Mock<IInstallDecisions> decisions = new();
    private readonly Mock<ICommandRunner> commands = new();
    private readonly Mock<IScriptOutput> output = new();
    private readonly ScriptRecords records;

    public ArchiveToolScriptTests()
    {
        records = new(directory.Combine("records"));
        decisions.Setup(d => d.Install(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>())).Returns(true);
        commands.Setup(c => c.Run(It.IsAny<ScriptCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ScriptCommandResult(0, "v1\n", string.Empty));
        directory.Write("payload/node-v26.13.1-linux-x64.tar.xz", "archive");
    }

    public void Dispose()
        => directory.Dispose();

    private ScriptContext Context()
        => new()
        {
            Payload = directory.Combine("payload"),
            Records = records,
            Users = [],
            Output = output.Object,
            Commands = commands.Object,
            Apt = new Mock<IAptPackages>().Object,
            Decisions = decisions.Object,
            Tools = tools.Object,
            Systemd = Mock.Of<BlueHeighliner.Bundler.ScriptKit.ISystemd>(),
            Accounts = Mock.Of<ISystemAccounts>(),
            Files = Mock.Of<IScriptFiles>(),
            Home = Mock.Of<IScriptUsers>(),
            Json = Mock.Of<IScriptJson>(),
            Models = Mock.Of<IOllamaModels>(),
            Feed = Mock.Of<BlueHeighliner.Bundler.ScriptKit.INuGetFeed>(),
        };

    private ArchiveToolScript Script(IReadOnlyList<string>? probe = null)
        => new("Node.js", "node", "node-v*-linux-x64.tar.xz", version => new Dictionary<string, string> { ["node"] = "bin/node" }, [["node", "--version"]], probe: probe);

    [Fact]
    public async Task Install_TakesTheVersionFromTheArchiveName_AndSetsItUp()
    {
        tools.Setup(t => t.InstalledVersion("/opt/node")).Returns("25.0.0");

        await Script().Install(Context());

        decisions.Verify(d => d.Install("Node.js", "25.0.0", "26.13.1"), Times.Once);
        tools.Verify(t => t.Install(records, directory.Combine("payload", "node-v26.13.1-linux-x64.tar.xz"), "/opt/node", "26.13.1", It.Is<IReadOnlyDictionary<string, string>>(links => links["node"] == "bin/node"), 1, It.IsAny<CancellationToken>()), Times.Once);
        output.Verify(o => o.Info("v1"), Times.Once);
    }

    [Fact]
    public async Task Install_WhenTheDecisionIsToKeepWhatIsThere_SetsNothingUp()
    {
        decisions.Setup(d => d.Install(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>())).Returns(false);

        await Script().Install(Context());

        tools.Verify(t => t.Install(It.IsAny<IScriptRecords>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Install_WithAProbe_GoesByTheVersionTheProgramReports()
    {
        decisions.Setup(d => d.VersionIn("v1\n")).Returns("1.0.0");

        await Script(["node", "--version"]).Install(Context());

        decisions.Verify(d => d.Install("Node.js", "1.0.0", "26.13.1"), Times.Once);
        tools.Verify(t => t.InstalledVersion(It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Install_CopiesTheLicenseOfThePayloadIntoTheVersionFolder()
    {
        directory.Write("payload/LICENSE", "terms");
        string home = directory.Combine("opt");
        ArchiveToolScript script = new("Node.js", "node", "node-v*-linux-x64.tar.xz", _ => new Dictionary<string, string>(), [], home: home);
        tools.Setup(t => t.Install(It.IsAny<IScriptRecords>(), It.IsAny<string>(), Path.Combine(home, "node"), "26.13.1", It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Callback(() => Directory.CreateDirectory(Path.Combine(home, "node", "26.13.1"))).Returns(Task.CompletedTask);

        await script.Install(Context());

        Assert.Equal("terms", File.ReadAllText(Path.Combine(home, "node", "26.13.1", "LICENSE")));
    }

    [Fact]
    public async Task Install_WithoutAnArchive_Fails()
    {
        File.Delete(directory.Combine("payload", "node-v26.13.1-linux-x64.tar.xz"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Script().Install(Context()));
    }

    [Fact]
    public async Task Uninstall_OfAProgramThatWasThereBefore_SaysSo_AndStillLetsTheSetupClean()
    {
        await Script().Uninstall(Context());

        output.Verify(o => o.Info(It.Is<string>(text => text.Contains("was not installed by this bundle"))), Times.Once);
        tools.Verify(t => t.Uninstall(records), Times.Once);
    }

    [Fact]
    public async Task Uninstall_OfAnInstalledProgram_JustLetsTheSetupClean()
    {
        records.MarkOwned("tool");

        await Script().Uninstall(Context());

        output.Verify(o => o.Info(It.IsAny<string>()), Times.Never);
        tools.Verify(t => t.Uninstall(records), Times.Once);
    }
}
