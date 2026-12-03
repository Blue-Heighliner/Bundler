namespace BlueHeighliner.Bundler.Tests;

public sealed class NuGetBundleScriptTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly Mock<BlueHeighliner.Bundler.ScriptKit.INuGetFeed> feed = new();
    private readonly Mock<IInstallDecisions> decisions = new();
    private readonly Mock<IAptPackages> apt = new();
    private readonly Mock<IScriptUsers> home = new();
    private readonly Mock<IScriptOutput> output = new();
    private readonly ScriptRecords records;

    public NuGetBundleScriptTests()
    {
        records = new(directory.Combine("records"));
        feed.SetupGet(f => f.Exists).Returns(true);
        feed.SetupGet(f => f.Directory).Returns(directory.Combine("feed"));
        feed.Setup(f => f.Add(It.IsAny<string>(), It.IsAny<IScriptRecords>())).Returns((2, 3));
        decisions.Setup(d => d.Install(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>())).Returns(true);
        directory.Write("payload/nuget-licenses.tsv", "a\t1\tOK\tMIT\nb\t1\tOK\tMIT\n");
        directory.Write("payload/templates/x.v3.templates.3.0.1.nupkg", "pack");
        Directory.CreateDirectory(directory.Combine("feed"));
    }

    public void Dispose()
        => directory.Dispose();

    private ScriptContext Context(params string[] users)
        => new()
        {
            Payload = directory.Combine("payload"),
            Records = records,
            Users = users,
            Output = output.Object,
            Commands = Mock.Of<ICommandRunner>(),
            Apt = apt.Object,
            Decisions = decisions.Object,
            Tools = Mock.Of<IToolSetup>(),
            Systemd = Mock.Of<BlueHeighliner.Bundler.ScriptKit.ISystemd>(),
            Accounts = Mock.Of<ISystemAccounts>(),
            Files = Mock.Of<IScriptFiles>(),
            Home = home.Object,
            Json = Mock.Of<IScriptJson>(),
            Models = Mock.Of<IOllamaModels>(),
            Feed = feed.Object,
        };

    [Fact]
    public async Task Install_WithoutTheFeedOfTheDotnetBundle_Fails()
    {
        feed.SetupGet(f => f.Exists).Returns(false);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => new NuGetBundleScript([]).Install(Context()));

        Assert.Contains("install the dotnet bundle first", error.Message);
    }

    [Fact]
    public async Task Install_AddsThePackages_AndMergesTheLicensesWithoutRepeatingLines()
    {
        directory.Write("feed/LICENSES.tsv", "a\t1\tOK\tMIT\n");

        await new NuGetBundleScript([]).Install(Context());

        feed.Verify(f => f.Add(directory.Combine("payload", "nuget"), records), Times.Once);
        Assert.Equal(["a\t1\tOK\tMIT", "b\t1\tOK\tMIT"], File.ReadAllLines(directory.Combine("feed", "LICENSES.tsv")));
        output.Verify(o => o.Info("2 new package versions added, 1 were already in the feed (older versions are kept)"), Times.Once);
    }

    [Fact]
    public async Task Install_InstallsThePacksForEveryUserAndRecordsWhatItInstalled()
    {
        feed.Setup(f => f.InstallTemplate("ana", It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        feed.Setup(f => f.InstallTemplate("bob", It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        await new NuGetBundleScript(["x.v3.templates"]).Install(Context("ana", "bob"));

        decisions.Verify(d => d.Install("dotnet templates x.v3.templates for ana", null, "3.0.1"), Times.Once);
        Assert.Equal(["ana x.v3.templates"], records.Lines("templates-owned"));
        output.Verify(o => o.Warn(It.Is<string>(text => text.Contains("bob"))), Times.Once);
    }

    [Fact]
    public async Task Install_APackAUserHasInTheSameVersion_IsNotInstalledAgain()
    {
        feed.Setup(f => f.TemplateVersion("ana", "x.v3.templates", It.IsAny<CancellationToken>())).ReturnsAsync("3.0.1");
        decisions.Setup(d => d.Install(It.IsAny<string>(), "3.0.1", "3.0.1")).Returns(false);

        await new NuGetBundleScript(["x.v3.templates"]).Install(Context("ana"));

        feed.Verify(f => f.InstallTemplate(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Install_WithDebs_InstallsThemToo()
    {
        Directory.CreateDirectory(directory.Combine("payload", "debs"));

        await new NuGetBundleScript([]).Install(Context());

        apt.Verify(a => a.InstallRecorded(directory.Combine("payload", "debs"), records, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Uninstall_UninstallsTheOwnedPacksAndRemovesWhatItAdded()
    {
        records.Add("templates-owned", "ana x.v3.templates");

        await new NuGetBundleScript(["x.v3.templates"]).Uninstall(Context("ana"));

        home.Verify(h => h.RunAs("ana", "dotnet", It.Is<IReadOnlyList<string>>(arguments => arguments.SequenceEqual(new[] { "new", "uninstall", "x.v3.templates" })), false, It.IsAny<CancellationToken>()), Times.Once);
        feed.Verify(f => f.Remove(records), Times.Once);
        apt.Verify(a => a.RemoveAdded(records, It.IsAny<CancellationToken>()), Times.Once);
    }
}
