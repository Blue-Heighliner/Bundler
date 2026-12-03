namespace BlueHeighliner.Bundler.Tests;

public sealed class BundleEngineTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly Mock<IBundleCatalog> catalog = new();
    private readonly Mock<IBundleFiles> files = new();
    private readonly Mock<IBundleArchive> archive = new();
    private readonly Mock<IStateStore> states = new();
    private readonly Mock<IUsers> users = new();
    private readonly Mock<IPaths> paths = new();
    private readonly Mock<IMachine> machine = new();
    private readonly Mock<IProcessRunner> runner = new();
    private readonly Mock<IInstalledScripts> scripts = new();
    private readonly Mock<ILog> log = new();
    private readonly Mock<IScriptedBundle> git = new();
    private readonly Mock<IScriptedBundle> dev = new();
    private readonly Mock<IBundleState> gitState = new();
    private readonly Mock<IBundleState> devState = new();
    private readonly List<(string Name, long? Limit, byte[] Bytes)> written = [];
    private readonly BundleEngine engine;

    public BundleEngineTests()
    {
        Directory.CreateDirectory(directory.Combine("bundles"));
        git.SetupGet(b => b.Name).Returns("git");
        git.SetupGet(b => b.Description).Returns("Git");
        git.SetupGet(b => b.Target).Returns("Ubuntu 24.04");
        git.SetupGet(b => b.Requires).Returns([]);
        dev.SetupGet(b => b.Name).Returns("dev");
        dev.SetupGet(b => b.Description).Returns("Dev");
        dev.SetupGet(b => b.Target).Returns("Ubuntu 24.04");
        dev.SetupGet(b => b.Requires).Returns(["git"]);
        git.SetupGet(b => b.CanBuild).Returns(true);
        dev.SetupGet(b => b.CanBuild).Returns(true);
        catalog.SetupGet(c => c.All).Returns([git.Object, dev.Object]);
        catalog.Setup(c => c.Get("git")).Returns(git.Object);
        catalog.Setup(c => c.Get("dev")).Returns(dev.Object);
        catalog.Setup(c => c.Get("nope")).Throws(new InvalidOperationException("unknown bundle 'nope'"));
        catalog.Setup(c => c.Variants(It.IsAny<string>())).Returns([]);
        states.Setup(s => s.Get("git")).Returns(gitState.Object);
        states.Setup(s => s.Get("dev")).Returns(devState.Object);
        gitState.SetupGet(s => s.Directory).Returns(directory.Combine("state", "git"));
        devState.SetupGet(s => s.Directory).Returns(directory.Combine("state", "dev"));
        paths.SetupGet(p => p.Staging).Returns(directory.Combine("staging"));
        paths.SetupGet(p => p.Unpack).Returns(directory.Path);
        paths.SetupGet(p => p.Bundles).Returns(directory.Combine("bundles"));
        machine.SetupGet(m => m.IsPrivileged).Returns(true);
        users.Setup(u => u.Normal()).Returns(["alice"]);
        runner.Setup(r => r.Run(It.IsAny<ProcessCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ProcessResult(0, string.Empty, string.Empty));
        foreach ((Mock<IBundleState> state, string name) in new[] { (gitState, "git"), (devState, "dev") })
        {
            state.Setup(s => s.PathOf("uninstall.sh")).Returns(directory.Combine("state", name, "uninstall.sh"));
        }

        engine = new(catalog.Object, files.Object, archive.Object, states.Object, users.Object, paths.Object, machine.Object, runner.Object, scripts.Object, new ScriptDocuments(), new ByteSizes(), log.Object);
    }

    public void Dispose()
        => directory.Dispose();

    private bool RanLegacyUninstall(ProcessCommand command, string name)
        => command.FileName == "bash" && command.Arguments.SequenceEqual([directory.Combine("state", name, "uninstall.sh")]);

    private void OnUninstall(string name, Action action)
    {
        IBundleState state = (name == "git" ? gitState : devState).Object;
        scripts.Setup(s => s.IsRecorded(state)).Returns(true);
        scripts.Setup(s => s.Run(state, "uninstall", null, It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).Callback(action).Returns(Task.CompletedTask);
    }

    private void VerifyUninstalled(string name, Times times)
        => scripts.Verify(s => s.Run((name == "git" ? gitState : devState).Object, "uninstall", null, It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), times);

    private void VerifyLegacyUninstalled(string name, Times times)
        => runner.Verify(r => r.Run(It.Is<ProcessCommand>(command => RanLegacyUninstall(command, name)), It.IsAny<CancellationToken>()), times);

    private BundleFile Bundle(string name, params int[] sizes)
    {
        string[] paths = sizes.Length == 1
            ? [directory.Write($"bundles/{name}.bundle", new string('x', sizes[0]))]
            : [.. sizes.Select((size, index) => directory.Write($"bundles/{name}.bundle.{index + 1:D3}", new string('x', size)))];
        return new() { Name = name, Paths = paths, Length = sizes.Sum(), Modified = paths.Max(path => File.GetLastWriteTime(path)), IsSplit = sizes.Length > 1 };
    }

    private void SetupPack()
    {
        archive.Setup(a => a.Pack(It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<BundleInfo>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .Callback<string, Stream, BundleInfo, IReadOnlyDictionary<string, string>, CancellationToken>((_, output, _, _, _) => output.Write("packed"u8))
            .Returns(Task.CompletedTask);
        files.Setup(f => f.Write(It.IsAny<string>(), It.IsAny<long?>(), It.IsAny<Func<Stream, Task>>(), It.IsAny<CancellationToken>())).Returns(async (string name, long? limit, Func<Stream, Task> write, CancellationToken _) =>
        {
            using MemoryStream stream = new();
            await write(stream);
            written.Add((name, limit, stream.ToArray()));
            return Bundle(name, (int)stream.Length);
        });
    }

    private BundleFile HaveBuilt(string name, params int[] sizes)
    {
        BundleFile file = Bundle(name, sizes.Length == 0 ? [6] : sizes);
        files.Setup(f => f.Find(name)).Returns(file);
        archive.Setup(a => a.ReadInfo(file)).Returns(new BundleInfo { Name = name, Built = "2026-10-30T09:00:00" });
        archive.Setup(a => a.IsSignedHere(file)).Returns(true);
        return file;
    }

    [Fact]
    public void List_ReportsEachStandingAndWhenTheFileWasChanged()
    {
        BundleFile built = HaveBuilt("git");
        files.Setup(f => f.Find("git")).Returns(built with { Modified = new DateTime(2026, 10, 30, 9, 19, 0) });
        gitState.SetupGet(s => s.IsInstalled).Returns(true);
        devState.SetupGet(s => s.IsInstalled).Returns(false);
        files.Setup(f => f.Find("dev")).Returns((BundleFile?)null);

        IReadOnlyList<BundleStatus> list = engine.List();

        Assert.Equal("Ubuntu 24.04", list[0].Target);
        Assert.Equal(BundleStanding.Installed, list[0].State);
        Assert.Equal(new DateTime(2026, 10, 30, 9, 19, 0), list[0].FileModified);
        Assert.Equal(BundleStanding.NotBuilt, list[1].State);
        Assert.Null(list[1].FileModified);
    }

    [Theory]
    [InlineData(1, "Outdated")]
    [InlineData(0, "Installed")]
    [InlineData(-1, "Installed")]
    public void List_InstalledBundle_IsOutdatedOnlyWhenTheFileIsNewerThanTheInstall(int minutesAfterInstall, string standing)
    {
        DateTime installedAt = new(2026, 10, 30, 9, 0, 0);
        BundleFile built = HaveBuilt("git");
        files.Setup(f => f.Find("git")).Returns(built with { Modified = installedAt.AddMinutes(minutesAfterInstall) });
        files.Setup(f => f.Find("dev")).Returns((BundleFile?)null);
        gitState.SetupGet(s => s.IsInstalled).Returns(true);
        gitState.SetupGet(s => s.InstalledAt).Returns(installedAt);

        Assert.Equal(Enum.Parse<BundleStanding>(standing), engine.List()[0].State);
    }

    [Fact]
    public void List_InstalledBundleWithoutAnInstallTime_IsInstalled()
    {
        DateTime modified = new(2026, 10, 30, 9, 0, 0);
        BundleFile built = HaveBuilt("git");
        files.Setup(f => f.Find("git")).Returns(built with { Modified = modified });
        files.Setup(f => f.Find("dev")).Returns((BundleFile?)null);
        gitState.SetupGet(s => s.IsInstalled).Returns(true);
        gitState.SetupGet(s => s.InstalledAt).Returns((DateTime?)null);

        Assert.Equal(BundleStanding.Installed, engine.List()[0].State);
    }

    [Fact]
    public void List_InstalledBundleWhoseNewerFileIsIncomplete_IsInstalled()
    {
        DateTime installedAt = new(2026, 10, 30, 9, 0, 0);
        BundleFile built = HaveBuilt("git");
        files.Setup(f => f.Find("git")).Returns(built with { Modified = installedAt.AddHours(1), Problem = "part 2 is missing" });
        files.Setup(f => f.Find("dev")).Returns((BundleFile?)null);
        gitState.SetupGet(s => s.IsInstalled).Returns(true);
        gitState.SetupGet(s => s.InstalledAt).Returns(installedAt);

        Assert.Equal(BundleStanding.Installed, engine.List()[0].State);
    }

    [Fact]
    public void List_BuiltOnly_IsAvailable()
    {
        HaveBuilt("git");
        files.Setup(f => f.Find("dev")).Returns((BundleFile?)null);

        Assert.Equal(BundleStanding.Available, engine.List()[0].State);
    }

    [Fact]
    public async Task Build_FirstTime_PacksTheBundleFile()
    {
        git.Setup(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new BuildResult { Components = ["git"] });
        archive.Setup(a => a.ComputeChecksums(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, string> { ["a"] = "1" });
        SetupPack();

        await engine.Build(["git"]);

        archive.Verify(a => a.Pack(It.IsAny<string>(), It.IsAny<Stream>(), It.Is<BundleInfo>(info => info.Name == "git"), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()), Times.Once);
        (string name, long? limit, byte[] bytes) = Assert.Single(written);
        Assert.Equal("git", name);
        Assert.Null(limit);
        Assert.Equal("packed"u8.ToArray(), bytes);
    }

    [Fact]
    public async Task Build_ContentDiffers_ReplacesTheBundleFile()
    {
        HaveBuilt("git");
        archive.Setup(a => a.ReadChecksums(It.IsAny<BundleFile>())).Returns(new Dictionary<string, string> { ["a"] = "old" });
        git.Setup(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new BuildResult { Components = [] });
        archive.Setup(a => a.ComputeChecksums(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, string> { ["a"] = "new" });
        SetupPack();

        await engine.Build(["git"]);

        archive.Verify(a => a.Pack(It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<BundleInfo>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Build_SameContent_LeavesTheFileAlone()
    {
        HaveBuilt("git");
        Dictionary<string, string> same = new() { ["a"] = "same" };
        archive.Setup(a => a.ReadChecksums(It.IsAny<BundleFile>())).Returns(same);
        archive.Setup(a => a.ComputeChecksums(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(same);
        git.Setup(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new BuildResult { Components = [] });

        await engine.Build(["git"]);

        archive.Verify(a => a.Pack(It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<BundleInfo>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Build_All_BuildsEveryBundleOnce()
    {
        files.Setup(f => f.Find(It.IsAny<string>())).Returns((BundleFile?)null);
        archive.Setup(a => a.ComputeChecksums(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, string>());
        SetupPack();
        git.Setup(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new BuildResult { Components = [] });
        dev.Setup(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new BuildResult { Components = [] });

        await engine.Build(["all", "git"]);

        git.Verify(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        dev.Verify(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Build_UnknownName_FailsBeforeBuildingAnything()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.Build(["git", "nope"]));

        git.Verify(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Build_NotOnADebianBasedSystem_ThrowsAndSaysWhy()
    {
        machine.SetupGet(m => m.DebianProblem).Returns("this computer runs fedora, which is not Debian or based on it");

        PlatformNotSupportedException error = await Assert.ThrowsAsync<PlatformNotSupportedException>(() => engine.Build(["git"]));

        Assert.Contains("Debian-based Linux only: this computer runs fedora", error.Message);
    }

    [Fact]
    public async Task Install_NotOnADebianBasedSystem_Throws()
    {
        machine.SetupGet(m => m.DebianProblem).Returns("dpkg or apt-get was not found");

        await Assert.ThrowsAsync<PlatformNotSupportedException>(() => engine.Install(["git"], new()));
    }

    [Fact]
    public void InstallPlan_AddsMissingRequirementsFirst()
    {
        gitState.SetupGet(s => s.IsInstalled).Returns(false);

        Assert.Equal(["git", "dev"], engine.InstallPlan(["dev"]));
    }

    [Fact]
    public void InstallPlan_SkipsRequirementsThatAreInstalled()
    {
        gitState.SetupGet(s => s.IsInstalled).Returns(true);

        Assert.Equal(["dev"], engine.InstallPlan(["dev"]));
    }

    [Fact]
    public async Task Install_NotPrivileged_Throws()
    {
        machine.SetupGet(m => m.IsPrivileged).Returns(false);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => engine.Install(["git"], new()));
    }

    [Fact]
    public async Task Install_NotBuilt_Throws()
    {
        files.Setup(f => f.Find("git")).Returns((BundleFile?)null);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => engine.Install(["git"], new()));

        Assert.Contains("not built", error.Message);
    }

    [Fact]
    public async Task Install_NewBundle_UnpacksVerifiesInstallsAndRecords()
    {
        HaveBuilt("git");
        gitState.SetupGet(s => s.IsInstalled).Returns(false);
        archive.Setup(a => a.Extract(It.IsAny<BundleFile>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        archive.Setup(a => a.Verify(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        await engine.Install(["git"], new());

        git.Verify(b => b.Install(It.IsAny<string>(), gitState.Object, It.Is<IReadOnlyList<string>>(users => users.SequenceEqual(new[] { "alice" })), It.IsAny<CancellationToken>()), Times.Once);
        gitState.Verify(s => s.Begin(It.Is<IEnumerable<string>>(accounts => accounts.SequenceEqual(new[] { "alice" }))), Times.Once);
    }

    [Fact]
    public async Task Install_AlreadyInstalled_IsSkippedWithAHintToReinstall()
    {
        HaveBuilt("git");
        gitState.SetupGet(s => s.IsInstalled).Returns(true);

        await engine.Install(["git"], new());

        git.Verify(b => b.Install(It.IsAny<string>(), It.IsAny<IBundleState>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
        log.Verify(l => l.Write(LogLevel.Info, It.Is<string>(text => text.Contains("reinstall git"))), Times.Once);
    }

    [Fact]
    public async Task Reinstall_UninstallsWhatIsInstalledThenInstallsAll()
    {
        HaveBuilt("git");
        HaveBuilt("dev");
        gitState.SetupGet(s => s.IsInstalled).Returns(true);
        gitState.SetupGet(s => s.Users).Returns([]);
        devState.SetupGet(s => s.IsInstalled).Returns(false);
        devState.SetupGet(s => s.Directory).Returns(directory.Combine("state", "missing-dev"));
        git.SetupGet(b => b.Order).Returns(10);
        dev.SetupGet(b => b.Order).Returns(20);
        archive.Setup(a => a.Verify(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        List<string> order = [];
        OnUninstall("git", () =>
        {
            order.Add("uninstall git");
            gitState.SetupGet(s => s.IsInstalled).Returns(false);
        });
        git.Setup(b => b.Install(It.IsAny<string>(), It.IsAny<IBundleState>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).Callback(() => order.Add("install git")).Returns(Task.CompletedTask);
        dev.Setup(b => b.Install(It.IsAny<string>(), It.IsAny<IBundleState>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).Callback(() => order.Add("install dev")).Returns(Task.CompletedTask);

        await engine.Reinstall(["git", "dev"], new());

        Assert.Equal(["uninstall git", "install git", "install dev"], order);
        VerifyUninstalled("dev", Times.Never());
    }

    [Fact]
    public async Task Reinstall_AnotherInstalledBundleNeedsOne_ChangesNothing()
    {
        HaveBuilt("git");
        gitState.SetupGet(s => s.IsInstalled).Returns(true);
        devState.SetupGet(s => s.IsInstalled).Returns(true);

        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.Reinstall(["git"], new()));

        VerifyUninstalled("git", Times.Never());
        git.Verify(b => b.Install(It.IsAny<string>(), It.IsAny<IBundleState>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Reinstall_MissingFile_ChangesNothing()
    {
        gitState.SetupGet(s => s.IsInstalled).Returns(true);
        files.Setup(f => f.Find("git")).Returns((BundleFile?)null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.Reinstall(["git"], new()));

        VerifyUninstalled("git", Times.Never());
    }

    [Fact]
    public async Task Reinstall_Declined_ChangesNothing()
    {
        HaveBuilt("git");
        gitState.SetupGet(s => s.IsInstalled).Returns(true);

        await Assert.ThrowsAsync<OperationCanceledException>(() => engine.Reinstall(["git"], new() { Confirm = _ => Task.FromResult(false) }));

        VerifyUninstalled("git", Times.Never());
    }

    [Fact]
    public async Task Install_AfterTheOldOneWasUninstalled_InstallsTheFile()
    {
        HaveBuilt("git");
        gitState.SetupGet(s => s.IsInstalled).Returns(false);
        archive.Setup(a => a.Verify(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        await engine.Install(["git"], new());

        gitState.Verify(s => s.Begin(It.IsAny<IEnumerable<string>>()), Times.Once);
    }

    [Fact]
    public async Task Install_DamagedFile_ThrowsAndInstallsNothing()
    {
        HaveBuilt("git");
        gitState.SetupGet(s => s.IsInstalled).Returns(false);
        archive.Setup(a => a.Verify(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(["a.txt"]);

        await Assert.ThrowsAsync<InvalidDataException>(() => engine.Install(["git"], new()));

        git.Verify(b => b.Install(It.IsAny<string>(), It.IsAny<IBundleState>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Install_Declined_ThrowsCancelledAndInstallsNothing()
    {
        HaveBuilt("git");
        gitState.SetupGet(s => s.IsInstalled).Returns(false);

        await Assert.ThrowsAsync<OperationCanceledException>(() => engine.Install(["git"], new() { Confirm = _ => Task.FromResult(false) }));

        git.Verify(b => b.Install(It.IsAny<string>(), It.IsAny<IBundleState>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Install_PlansTheRequiredBundleToo()
    {
        HaveBuilt("git");
        HaveBuilt("dev");
        gitState.SetupGet(s => s.IsInstalled).Returns(false);
        devState.SetupGet(s => s.IsInstalled).Returns(false);
        archive.Setup(a => a.Verify(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        List<string> order = [];
        git.Setup(b => b.Install(It.IsAny<string>(), It.IsAny<IBundleState>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).Callback(() => order.Add("git")).Returns(Task.CompletedTask);
        dev.Setup(b => b.Install(It.IsAny<string>(), It.IsAny<IBundleState>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).Callback(() => order.Add("dev")).Returns(Task.CompletedTask);

        await engine.Install(["dev"], new());

        Assert.Equal(["git", "dev"], order);
    }

    [Fact]
    public async Task Uninstall_WhileADependentIsInstalled_Throws()
    {
        gitState.SetupGet(s => s.IsInstalled).Returns(true);
        devState.SetupGet(s => s.IsInstalled).Returns(true);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => engine.Uninstall(["git"], new()));

        Assert.Contains("dev", error.Message);
        VerifyUninstalled("git", Times.Never());
    }

    [Fact]
    public async Task Uninstall_BothTogether_WorksWhenTheCatalogHandsOutNewObjectsEachTime()
    {
        gitState.SetupGet(s => s.IsInstalled).Returns(true);
        devState.SetupGet(s => s.IsInstalled).Returns(true);
        gitState.SetupGet(s => s.Users).Returns([]);
        devState.SetupGet(s => s.Users).Returns([]);
        Mock<IBundle> freshDev = new();
        freshDev.SetupGet(b => b.Name).Returns("dev");
        freshDev.SetupGet(b => b.Requires).Returns(["git"]);
        Mock<IBundle> freshGit = new();
        freshGit.SetupGet(b => b.Name).Returns("git");
        freshGit.SetupGet(b => b.Requires).Returns([]);
        catalog.SetupGet(c => c.All).Returns([freshGit.Object, freshDev.Object]);
        List<string> order = [];
        OnUninstall("git", () => order.Add("git"));
        OnUninstall("dev", () => order.Add("dev"));

        await engine.Uninstall(["git", "dev"], new());

        Assert.Equal(2, order.Count);
    }

    [Theory]
    [InlineData(false, "dev@x needs git@x first, installing in this order: git@x, dev@x")]
    [InlineData(true, null)]
    public async Task Install_ABareName_SaysOnlyWhatElseHasToBeInstalledFirst(bool gitInstalled, string? expected)
    {
        git.SetupGet(b => b.Name).Returns("git@x");
        dev.SetupGet(b => b.Name).Returns("dev@x");
        catalog.Setup(c => c.Get("git@x")).Returns(git.Object);
        catalog.Setup(c => c.Get("dev@x")).Returns(dev.Object);
        states.Setup(s => s.Get("git@x")).Returns(gitState.Object);
        states.Setup(s => s.Get("dev@x")).Returns(devState.Object);
        gitState.SetupGet(s => s.IsInstalled).Returns(gitInstalled);
        HaveBuilt("git@x");
        HaveBuilt("dev@x");
        List<string> said = [];
        log.Setup(l => l.Write(LogLevel.Info, It.IsAny<string>())).Callback((LogLevel _, string text) => said.Add(text));

        await Assert.ThrowsAsync<OperationCanceledException>(() => engine.Install(["dev"], new() { Confirm = _ => Task.FromResult(false) }));

        Assert.Equal(expected is null ? [] : [expected], said);
    }

    [Fact]
    public async Task Uninstall_NotInstalled_Throws()
    {
        gitState.SetupGet(s => s.IsInstalled).Returns(false);

        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.Uninstall(["git"], new()));
    }

    [Fact]
    public async Task Uninstall_BothTogether_RemovesDependentFirst()
    {
        gitState.SetupGet(s => s.IsInstalled).Returns(true);
        devState.SetupGet(s => s.IsInstalled).Returns(true);
        gitState.SetupGet(s => s.Users).Returns([]);
        devState.SetupGet(s => s.Users).Returns([]);
        git.SetupGet(b => b.Order).Returns(10);
        dev.SetupGet(b => b.Order).Returns(20);
        List<string> order = [];
        OnUninstall("git", () => order.Add("git"));
        OnUninstall("dev", () => order.Add("dev"));

        await engine.Uninstall(["git", "dev"], new());

        Assert.Equal(["dev", "git"], order);
        gitState.Verify(s => s.End(), Times.Once);
        devState.Verify(s => s.End(), Times.Once);
    }

    [Fact]
    public async Task Build_WithALimit_PassesItToTheFileWriter()
    {
        git.Setup(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new BuildResult { Components = [] });
        archive.Setup(a => a.ComputeChecksums(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, string> { ["a"] = "1" });
        SetupPack();

        await engine.Build(["git"], 4_700_000_000);

        Assert.Equal(4_700_000_000, Assert.Single(written).Limit);
    }

    [Theory]
    [InlineData(999_999)]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task Build_LimitBelowOneMegabyte_Throws(long limit)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => engine.Build(["git"], limit));

        git.Verify(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Build_OneMegabyteLimit_IsAllowed()
    {
        git.Setup(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new BuildResult { Components = [] });
        archive.Setup(a => a.ComputeChecksums(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, string>());
        SetupPack();

        await engine.Build(["git"], 1_000_000);

        Assert.Equal(1_000_000, Assert.Single(written).Limit);
    }

    [Fact]
    public async Task Build_SameContentAndAlreadyLaidOutForTheLimit_IsLeftAlone()
    {
        HaveBuilt("git", 1_000_000, 1_000_000, 300_000);
        Dictionary<string, string> same = new() { ["a"] = "1" };
        archive.Setup(a => a.ReadChecksums(It.IsAny<BundleFile>())).Returns(same);
        archive.Setup(a => a.ComputeChecksums(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(same);
        git.Setup(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new BuildResult { Components = [] });

        await engine.Build(["git"], 1_000_000);

        files.Verify(f => f.Write(It.IsAny<string>(), It.IsAny<long?>(), It.IsAny<Func<Stream, Task>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Build_SameContentButNotLaidOutForTheLimit_CutsTheExistingFilesUp()
    {
        BundleFile existing = HaveBuilt("git", 2_500_000);
        Dictionary<string, string> same = new() { ["a"] = "1" };
        archive.Setup(a => a.ReadChecksums(It.IsAny<BundleFile>())).Returns(same);
        archive.Setup(a => a.ComputeChecksums(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(same);
        git.Setup(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new BuildResult { Components = [] });
        files.Setup(f => f.OpenRead(existing)).Returns(() => new MemoryStream("0123456789"u8.ToArray()));
        SetupPack();

        await engine.Build(["git"], 1_000_000);

        Assert.Single(written, item => item.Limit == 1_000_000 && item.Bytes.SequenceEqual("0123456789"u8.ToArray()));
    }

    [Fact]
    public async Task Build_SameContentSplitBundleAndNoLimit_IsJoinedIntoOneFile()
    {
        BundleFile existing = HaveBuilt("git", 100, 100, 30);
        Dictionary<string, string> same = new() { ["a"] = "1" };
        archive.Setup(a => a.ReadChecksums(It.IsAny<BundleFile>())).Returns(same);
        archive.Setup(a => a.ComputeChecksums(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(same);
        git.Setup(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new BuildResult { Components = [] });
        files.Setup(f => f.OpenRead(existing)).Returns(() => new MemoryStream(new byte[230]));
        SetupPack();

        await engine.Build(["git"]);

        (_, long? limit, byte[] bytes) = Assert.Single(written);
        Assert.Null(limit);
        Assert.Equal(230, bytes.Length);
    }

    [Fact]
    public async Task Build_ExistingFilesWithAProblem_AreBuiltAgainInsteadOfTrusted()
    {
        BundleFile broken = Bundle("git", 100, 100, 30) with { Problem = "part 2 is missing" };
        files.Setup(f => f.Find("git")).Returns(broken);
        git.Setup(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new BuildResult { Components = [] });
        archive.Setup(a => a.ComputeChecksums(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, string> { ["a"] = "1" });
        SetupPack();

        await engine.Build(["git"], 2_000_000);

        git.Verify(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        archive.Verify(a => a.ReadChecksums(It.IsAny<BundleFile>()), Times.Never);
        log.Verify(l => l.Write(LogLevel.Warning, It.Is<string>(text => text.Contains("part 2 is missing"))), Times.Once);
    }

    [Fact]
    public void List_ReportsHowManyFilesABundleIsInAndWhatIsWrongWithThem()
    {
        BundleFile built = Bundle("git", 100, 100, 30) with { Problem = "part 2 is missing" };
        files.Setup(f => f.Find("git")).Returns(built);
        files.Setup(f => f.Find("dev")).Returns((BundleFile?)null);

        IReadOnlyList<BundleStatus> list = engine.List();

        Assert.Equal(3, list[0].FileCount);
        Assert.Equal("part 2 is missing", list[0].FileProblem);
        Assert.Equal(0, list[1].FileCount);
        Assert.Null(list[1].FileProblem);
    }

    [Fact]
    public async Task Install_ABundleInParts_IsExtractedFromTheWholeBundleAndItsTotalSizeIsChecked()
    {
        BundleFile parts = HaveBuilt("git", 40, 40, 10);
        gitState.SetupGet(s => s.IsInstalled).Returns(false);
        archive.Setup(a => a.Extract(It.IsAny<BundleFile>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        archive.Setup(a => a.Verify(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        await engine.Install(["git"], new());

        archive.Verify(a => a.Extract(parts, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        git.Verify(b => b.Install(It.IsAny<string>(), It.IsAny<IBundleState>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Install_PartsWithAProblem_IsRefusedBeforeAnythingIsChanged()
    {
        files.Setup(f => f.Find("git")).Returns(Bundle("git", 40, 40, 10) with { Problem = "part 2 is missing" });

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => engine.Install(["git"], new()));

        Assert.Contains("part 2 is missing", error.Message);
        Assert.Contains("all of its parts", error.Message);
        git.Verify(b => b.Install(It.IsAny<string>(), It.IsAny<IBundleState>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Install_NotBuilt_MentionsThePartsToo()
    {
        files.Setup(f => f.Find("git")).Returns((BundleFile?)null);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => engine.Install(["git"], new()));

        Assert.Contains("git.bundle.001", error.Message);
    }

    private void HaveLegacy(string name)
    {
        Mock<IBundleState> state = name == "git" ? gitState : devState;
        LegacyBundle legacy = new(name);
        catalog.SetupGet(c => c.All).Returns([legacy]);
        catalog.Setup(c => c.Get(name)).Returns(legacy);
        state.SetupGet(s => s.IsInstalled).Returns(true);
        state.SetupGet(s => s.Users).Returns([]);
    }

    [Fact]
    public async Task Uninstall_ABundleAnOlderBuildInstalled_RunsTheScriptThatInstallRecorded()
    {
        HaveLegacy("git");
        gitState.Setup(s => s.Read("uninstall.sh")).Returns("#!/bin/bash\nrecorded\n");

        await engine.Uninstall(["git"], new());

        VerifyLegacyUninstalled("git", Times.Once());
        gitState.Verify(s => s.End(), Times.Once);
    }

    [Fact]
    public async Task Uninstall_ABundleAnOlderBuildInstalledWithoutAScript_SaysWhatToDo()
    {
        HaveLegacy("git");

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => engine.Uninstall(["git"], new()));

        Assert.Contains("recorded no uninstall script", error.Message);
        gitState.Verify(s => s.End(), Times.Never);
    }

    [Fact]
    public async Task Install_ABundleAnOlderBuildInstalled_CannotBeInstalledAgain()
    {
        HaveLegacy("git");
        HaveBuilt("git");
        gitState.SetupGet(s => s.IsInstalled).Returns(false);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => engine.Install(["git"], new()));

        Assert.Contains("older Bundler build", error.Message);
    }

    [Fact]
    public async Task Uninstall_ScriptThatFails_KeepsTheInstallRecords()
    {
        HaveLegacy("git");
        gitState.Setup(s => s.Read("uninstall.sh")).Returns("#!/bin/bash\nrecorded\n");
        runner.Setup(r => r.Run(It.Is<ProcessCommand>(command => RanLegacyUninstall(command, "git")), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("script failed"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.Uninstall(["git"], new()));

        gitState.Verify(s => s.End(), Times.Never);
    }

    private Mock<IScriptedBundle> HaveRecipeBundle(Mock<IBundleState> state, bool canBuild = true)
    {
        Mock<IScriptedBundle> bundle = new();
        bundle.SetupGet(b => b.Name).Returns("tool@target");
        bundle.SetupGet(b => b.Description).Returns("Tool");
        bundle.SetupGet(b => b.Target).Returns("Another System 1");
        bundle.SetupGet(b => b.Requires).Returns([]);
        bundle.SetupGet(b => b.CanBuild).Returns(canBuild);
        catalog.SetupGet(c => c.All).Returns([git.Object, bundle.Object]);
        catalog.Setup(c => c.Get("tool@target")).Returns(bundle.Object);
        states.Setup(s => s.Get("tool@target")).Returns(state.Object);
        state.SetupGet(s => s.Directory).Returns(directory.Combine("state", "tool@target"));
        state.SetupGet(s => s.Users).Returns([]);
        return bundle;
    }

    [Fact]
    public async Task Install_ARecipeBundle_IsCheckedForCompatibilityAndGetsNoBashScript()
    {
        Mock<IBundleState> state = new();
        Mock<IScriptedBundle> tool = HaveRecipeBundle(state);
        HaveBuilt("tool@target");
        archive.Setup(a => a.Verify(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        await engine.Install(["tool@target"], new());

        tool.Verify(b => b.RequireCompatible(), Times.Once);
        tool.Verify(b => b.Install(It.IsAny<string>(), It.IsAny<IBundleState>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Once);
        state.Verify(s => s.Write(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        state.Verify(s => s.Begin(It.IsAny<IEnumerable<string>>()), Times.Once);
        log.Verify(l => l.Write(LogLevel.Warning, It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Install_ARecipeBundleForAnotherSystem_ChangesNothing()
    {
        Mock<IBundleState> state = new();
        Mock<IScriptedBundle> tool = HaveRecipeBundle(state);
        HaveBuilt("tool@target");
        tool.Setup(b => b.RequireCompatible()).Throws(new InvalidOperationException("wrong system"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.Install(["tool@target"], new()));

        archive.Verify(a => a.Extract(It.IsAny<BundleFile>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        tool.Verify(b => b.Install(It.IsAny<string>(), It.IsAny<IBundleState>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Reinstall_ARecipeBundleWhoseNewFileIsForAnotherSystem_RemovesNothing()
    {
        Mock<IBundleState> state = new();
        Mock<IScriptedBundle> tool = HaveRecipeBundle(state);
        HaveBuilt("tool@target");
        state.SetupGet(s => s.IsInstalled).Returns(true);
        scripts.Setup(s => s.IsRecorded(state.Object)).Returns(true);
        tool.Setup(b => b.RequireCompatible()).Throws(new InvalidOperationException("wrong system"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.Reinstall(["tool@target"], new()));

        scripts.Verify(s => s.Run(It.IsAny<IBundleState>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
        state.Verify(s => s.End(), Times.Never);
    }

    [Fact]
    public async Task Uninstall_ARecipeBundle_RunsTheSavedInstallScriptAndForgetsTheRecords()
    {
        Mock<IBundleState> state = new();
        HaveRecipeBundle(state);
        state.SetupGet(s => s.IsInstalled).Returns(true);
        scripts.Setup(s => s.IsRecorded(state.Object)).Returns(true);

        await engine.Uninstall(["tool@target"], new());

        scripts.Verify(s => s.Run(state.Object, "uninstall", null, It.Is<IReadOnlyList<string>>(accounts => accounts.SequenceEqual(new[] { "alice" })), It.IsAny<CancellationToken>()), Times.Once);
        runner.Verify(r => r.Run(It.IsAny<ProcessCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        state.Verify(s => s.End(), Times.Once);
    }

    [Fact]
    public async Task Uninstall_ARecipeBundleWhoseScriptFails_KeepsTheRecords()
    {
        Mock<IBundleState> state = new();
        HaveRecipeBundle(state);
        state.SetupGet(s => s.IsInstalled).Returns(true);
        scripts.Setup(s => s.IsRecorded(state.Object)).Returns(true);
        scripts.Setup(s => s.Run(state.Object, "uninstall", null, It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("failed"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.Uninstall(["tool@target"], new()));

        state.Verify(s => s.End(), Times.Never);
    }

    [Fact]
    public async Task Uninstall_ARecipeBundleThatNeverSavedAScript_OnlyForgetsTheRecords()
    {
        Mock<IBundleState> state = new();
        Mock<IScriptedBundle> tool = HaveRecipeBundle(state);
        state.SetupGet(s => s.IsInstalled).Returns(true);

        await engine.Uninstall(["tool@target"], new());

        runner.Verify(r => r.Run(It.IsAny<ProcessCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        state.Verify(s => s.End(), Times.Once);
    }

    [Fact]
    public async Task BuildAll_LeavesOutRecipeBundlesThatHaveNoRecipeHere()
    {
        Mock<IScriptedBundle> tool = HaveRecipeBundle(new(), canBuild: false);
        files.Setup(f => f.Find("git")).Returns((BundleFile?)null);
        git.Setup(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("stop here"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.Build(["all"]));

        tool.Verify(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Build_ABareNameBuildsEveryVariantThatHasARecipe()
    {
        Mock<IScriptedBundle> first = new();
        Mock<IScriptedBundle> second = new();
        Mock<IScriptedBundle> withoutRecipe = new();
        foreach ((Mock<IScriptedBundle> variant, string id, bool canBuild) in new[] { (first, "tool@linux-x64", true), (second, "tool@windows-x64", true), (withoutRecipe, "tool@linux-arm64", false) })
        {
            variant.SetupGet(b => b.Name).Returns(id);
            variant.SetupGet(b => b.BaseName).Returns("tool");
            variant.SetupGet(b => b.CanBuild).Returns(canBuild);
            variant.SetupGet(b => b.Requires).Returns([]);
            variant.Setup(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("built " + id));
            catalog.Setup(c => c.Get(id)).Returns(variant.Object);
            files.Setup(f => f.Find(id)).Returns((BundleFile?)null);
        }

        catalog.SetupGet(c => c.All).Returns([git.Object, first.Object, second.Object, withoutRecipe.Object]);
        catalog.Setup(c => c.Variants("tool")).Returns([first.Object, second.Object, withoutRecipe.Object]);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => engine.Build(["tool"]));

        Assert.Equal("built tool@linux-x64", error.Message);
        first.Verify(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        catalog.Verify(c => c.Get("tool@windows-x64"), Times.Once);
        catalog.Verify(c => c.Get("tool@linux-arm64"), Times.Never);
    }

    [Fact]
    public async Task Build_SameContentNotSignedByThisComputer_WritesTheFileAgain()
    {
        BundleFile file = HaveBuilt("git");
        archive.Setup(a => a.IsSignedHere(file)).Returns(false);
        Dictionary<string, string> same = new() { ["a"] = "same" };
        archive.Setup(a => a.ReadChecksums(It.IsAny<BundleFile>())).Returns(same);
        archive.Setup(a => a.ComputeChecksums(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(same);
        git.Setup(b => b.Build(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new BuildResult { Components = [] });
        SetupPack();

        await engine.Build(["git"]);

        Assert.Single(written);
    }

    [Fact]
    public async Task Install_AnUnverifiedBundle_WarnsAndInstallsWhenAccepted()
    {
        HaveUnverified("it is not signed");
        string? question = null;

        await engine.Install(["git"], new() { ConfirmUnverified = asked => Task.FromResult((question = asked) is not null) });

        Assert.Contains("WARNING", question);
        Assert.Contains("git: it is not signed.", question);
        log.Verify(l => l.Write(LogLevel.Warning, It.Is<string>(text => text.Contains("git has no verified signature: it is not signed"))), Times.Once);
        git.Verify(b => b.Install(It.IsAny<string>(), gitState.Object, It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Install_AnUnverifiedBundleThatIsDeclined_ChangesNothing()
    {
        HaveUnverified("it is not signed");

        await Assert.ThrowsAsync<OperationCanceledException>(() => engine.Install(["git"], new() { ConfirmUnverified = _ => Task.FromResult(false) }));

        archive.Verify(a => a.Extract(It.IsAny<BundleFile>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Install_AnUnverifiedBundleWithNobodyToAsk_IsRefused()
    {
        HaveUnverified("it is not signed");

        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => engine.Install(["git"], new()));

        Assert.Contains("--allow-unverified", error.Message);
        archive.Verify(a => a.Extract(It.IsAny<BundleFile>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Install_AnAcceptedUnverifiedBundleWhoseFilesDoNotMatch_IsStillRefused()
    {
        HaveUnverified("it is not signed");
        archive.Setup(a => a.Verify(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(["payload/a"]);

        await Assert.ThrowsAsync<InvalidDataException>(() => engine.Install(["git"], new() { ConfirmUnverified = _ => Task.FromResult(true) }));

        git.Verify(b => b.Install(It.IsAny<string>(), It.IsAny<IBundleState>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Install_AProblemThatOnlyShowsAfterUnpacking_IsNotCoveredByWhatWasAccepted()
    {
        HaveUnverified("it is not signed");
        archive.Setup(a => a.SignatureProblem(It.IsAny<string>())).Returns("its signature does not match its content");

        await Assert.ThrowsAsync<InvalidDataException>(() => engine.Install(["git"], new() { ConfirmUnverified = _ => Task.FromResult(true) }));

        git.Verify(b => b.Install(It.IsAny<string>(), It.IsAny<IBundleState>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Install_AnInstalledBundleWhoseFileIsNotSigned_IsSkippedWithoutAsking()
    {
        HaveUnverified("it is not signed");
        gitState.SetupGet(s => s.IsInstalled).Returns(true);

        await engine.Install(["git"], new());

        git.Verify(b => b.Install(It.IsAny<string>(), It.IsAny<IBundleState>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Reinstall_AnUnverifiedNewFileThatIsDeclined_RemovesNothing()
    {
        HaveUnverified("it is signed by a key this computer does not trust");
        gitState.SetupGet(s => s.IsInstalled).Returns(true);
        gitState.SetupGet(s => s.Users).Returns([]);
        OnUninstall("git", () => { });

        await Assert.ThrowsAsync<OperationCanceledException>(() => engine.Reinstall(["git"], new() { ConfirmUnverified = _ => Task.FromResult(false) }));

        VerifyUninstalled("git", Times.Never());
        gitState.Verify(s => s.End(), Times.Never);
    }

    [Fact]
    public void List_TellsWhyASignatureDoesNotVerify()
    {
        HaveUnverified("it is not signed");
        files.Setup(f => f.Find("dev")).Returns((BundleFile?)null);

        IReadOnlyList<BundleStatus> list = engine.List();

        Assert.Equal("it is not signed", list[0].SignatureWarning);
        Assert.Null(list[1].SignatureWarning);
    }

    private void HaveUnverified(string problem)
    {
        BundleFile file = HaveBuilt("git");
        archive.Setup(a => a.SignatureProblem(file)).Returns(problem);
        archive.Setup(a => a.SignatureProblem(It.IsAny<string>())).Returns(problem);
        archive.Setup(a => a.Verify(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
    }

    [Fact]
    public async Task Install_AnUnpackedBundleWhoseSignatureDoesNotMatch_RunsNothing()
    {
        HaveBuilt("git");
        string? unpacked = null;
        UnixFileMode mode = UnixFileMode.None;
        archive.Setup(a => a.Extract(It.IsAny<BundleFile>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<BundleFile, string, CancellationToken>((_, folder, _) => (unpacked, mode) = (folder, File.GetUnixFileMode(folder)))
            .Returns(Task.CompletedTask);
        archive.Setup(a => a.SignatureProblem(It.IsAny<string>())).Returns("its signature does not match its content");

        await Assert.ThrowsAsync<InvalidDataException>(() => engine.Install(["git"], new()));

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, mode);
        Assert.False(Directory.Exists(unpacked));
        git.Verify(b => b.Install(It.IsAny<string>(), It.IsAny<IBundleState>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Unusable_SaysWhyEachFileCannotBeInstalled()
    {
        BundleFile Named(string name)
        {
            BundleFile file = new() { Name = name, Paths = [name], Length = 1, Modified = DateTime.Now };
            files.Setup(f => f.Find(name)).Returns(file);
            return file;
        }

        Named("junk");
        BundleFile old = Named("old");
        BundleFile renamed = Named("renamed");
        BundleFile unsigned = Named("tool@debian-amd64");
        BundleFile fine = Named("fine@debian-amd64");
        files.Setup(f => f.Find("parts")).Returns(fine with { Name = "parts", Problem = "part 2 is missing" });
        files.Setup(f => f.Names()).Returns(["junk", "old", "renamed", "tool@debian-amd64", "fine@debian-amd64", "parts"]);
        foreach (BundleFile file in new[] { old, renamed, unsigned, fine })
        {
            archive.Setup(a => a.ReadInfo(file)).Returns(new BundleInfo { Name = file.Name });
        }

        foreach (BundleFile file in new[] { renamed, unsigned, fine })
        {
            archive.Setup(a => a.ReadEntry(file, "manifest.json")).Returns("{}");
        }

        archive.Setup(a => a.SignatureProblem(unsigned)).Returns("it is not signed");
        IReadOnlyList<UnusableFile> unusable = engine.Unusable();

        Assert.Equal(["junk.bundle", "old.bundle", "renamed.bundle"], unusable.Select(file => file.File));
        Assert.Contains("not a bundle file", unusable[0].Reason);
        Assert.Contains("older Bundler build", unusable[1].Reason);
        Assert.Contains("not a bundle id", unusable[2].Reason);
    }
}
