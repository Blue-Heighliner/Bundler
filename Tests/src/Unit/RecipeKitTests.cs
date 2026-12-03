namespace BlueHeighliner.Bundler.Tests;

public sealed class RecipeKitTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly StringWriter written = new();
    private readonly Mock<ICommandRunner> runner = new();
    private readonly List<ScriptCommand> commands = [];
    private string simulation = "Inst libnew (1.0 Ubuntu:24.04 [amd64])\n";

    public RecipeKitTests()
    {
        directory.Write("recipe.json", "{ \"system\": { \"architecture\": \"amd64\" }, \"baseline\": { \"id\": \"base\", \"sources\": [ { \"uri\": \"http://mirror/debian\", \"suites\": [ \"bookworm\", \"bookworm-updates\" ], \"components\": [ \"main\", \"contrib\" ] } ] } }");
        directory.Write("repository-keys.gpg", "key");
        directory.Write("installed-packages.txt", "Package: libpresent\n");
        runner.Setup(r => r.Run(It.IsAny<ScriptCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync((ScriptCommand command, CancellationToken _) =>
        {
            commands.Add(command);
            if (command.FileName == "dpkg-deb")
            {
                string name = Path.GetFileName(command.Arguments[^1]).Split('_')[0];
                return new ScriptCommandResult(0, $"Package: {name}\nVersion: 1.0\n", string.Empty);
            }

            if (command.Arguments.Contains("download"))
            {
                File.WriteAllText(Path.Combine(command.WorkingDirectory!, command.Arguments[^1].Split('=')[0] + "_1%3a1.0_amd64.deb"), "deb");
            }

            return new ScriptCommandResult(0, command.Arguments.Contains("-s") ? simulation : string.Empty, string.Empty);
        });
    }

    public void Dispose()
        => directory.Dispose();

    private AptDownloader Downloader()
        => new(
            new()
            {
                Id = "base",
                Architecture = "amd64",
                Sources = [new("http://mirror/debian", ["bookworm", "bookworm-updates"], ["main", "contrib"])],
                RepositoryKeys = directory.Combine("repository-keys.gpg"),
                InstalledPackages = directory.Combine("installed-packages.txt"),
            },
            directory.Combine("cache"),
            runner.Object,
            Mock.Of<IScriptOutput>());

    [Fact]
    public async Task Download_FetchesTheServiceAndOnlyTheSupportTheTargetLacks_AndIndexesThem()
    {
        IReadOnlyList<DownloadedPackage> packages = await Downloader().Download(directory.Combine("debs"), ["tool"], ["libpresent", "libmissing"]);

        ScriptCommand plan = Assert.Single(commands, command => command.Arguments.Contains("-s"));
        Assert.Contains("libmissing", plan.Arguments);
        Assert.DoesNotContain("libpresent", plan.Arguments);
        Assert.Equal(["libnew", "tool"], packages.Select(package => package.Name).Order(StringComparer.Ordinal));
        Assert.Equal(["tool"], File.ReadAllLines(directory.Combine("debs", "top-level.txt")));
        Assert.Equal(["libmissing"], File.ReadAllLines(directory.Combine("debs", "support.txt")));
        Assert.Contains("SHA256:", File.ReadAllText(directory.Combine("debs", "Packages")));
        Assert.DoesNotContain(Directory.EnumerateFiles(directory.Combine("debs")), file => file.Contains("%3a"));
        Assert.Equal(
            [
                $"deb [arch=amd64 signed-by={directory.Combine("repository-keys.gpg")}] http://mirror/debian bookworm main contrib",
                $"deb [arch=amd64 signed-by={directory.Combine("repository-keys.gpg")}] http://mirror/debian bookworm-updates main contrib",
            ],
            File.ReadAllLines(directory.Combine("cache", "apt-base", "sources.list")));
        Assert.Contains("Architectures: amd64", File.ReadAllText(directory.Combine("debs", "Release")));
    }

    [Fact]
    public async Task Download_ListsLeftByABaselineWithOtherSources_AreClearedBeforeTheRefresh()
    {
        directory.Write("cache/apt-base/sources.list", "deb http://ppa/other jammy main\n");
        directory.Write("cache/apt-base/state/lists/ppa_Packages", "stale");

        await Downloader().Download(directory.Combine("debs"), ["tool"], []);

        Assert.False(File.Exists(directory.Combine("cache", "apt-base", "state", "lists", "ppa_Packages")));
        Assert.DoesNotContain("ppa", File.ReadAllText(directory.Combine("cache", "apt-base", "sources.list")));
    }

    [Fact]
    public async Task Pin_PrefersAVersionForTheFollowingPlans_AndIsGoneWithoutOne()
    {
        AptDownloader downloader = Downloader();
        string preferences = directory.Combine("cache", "apt-base", "none", "prefs");

        await downloader.Pin("*nvidia*", "580.178.04");
        Assert.Equal("Package: *nvidia*\nPin: version 580.178.04*\nPin-Priority: 1001\n", File.ReadAllText(preferences));

        await downloader.Pin("*nvidia*", null);
        Assert.False(File.Exists(preferences));
    }

    [Theory]
    [InlineData("a b", "1.0")]
    [InlineData("x\nPackage: y", "1.0")]
    [InlineData("*", "1.0\nPin-Priority: 1")]
    public async Task Pin_TextThatCouldAddLinesToThePreferences_IsRefused(string packages, string version)
        => await Assert.ThrowsAsync<InvalidOperationException>(() => Downloader().Pin(packages, version));

    [Fact]
    public async Task Download_APlanThatRemovesATargetPackage_IsRefused()
    {
        simulation = "Remv libpresent [1.0]\n";

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => Downloader().Download(directory.Combine("debs"), ["tool"], []));

        Assert.Contains("would remove libpresent", error.Message);
    }

    [Fact]
    public async Task Session_RunsTheRecipeWithTheTargetAndReportsItsComponents()
    {
        RecipeSession session = new(new ScriptOutput(written));
        IRecipeBuild? given = null;

        int code = await session.Run(
            ["--payload", directory.Combine("payload"), "--cache", directory.Combine("cache"), "--recipe", directory.Combine("recipe.json")],
            (build, _) =>
            {
                given = build;
                build.Component("tool", "1.0");
                return Task.CompletedTask;
            });

        Assert.Equal(0, code);
        Assert.Equal(directory.Combine("installed-packages.txt"), given!.Baseline!.InstalledPackages);
        Assert.True(Directory.Exists(directory.Combine("payload")));
        Assert.Contains("\"type\":\"component\",\"name\":\"tool\",\"version\":\"1.0\"", written.ToString());
        Assert.Contains("\"success\":true", written.ToString());
    }

    [Fact]
    public async Task Session_GivesTheRecipeTheSystemItIsMadeFor()
    {
        directory.Write("recipe.json", "{ \"system\": { \"distribution\": \"ubuntu\", \"release\": \"24.04\", \"architecture\": \"amd64\", \"kernel\": \"7.0.0-31\" } }");
        RecipeSession session = new(new ScriptOutput(written));
        RecipeTarget? target = null;

        await session.Run(["--payload", directory.Combine("payload"), "--cache", directory.Combine("cache"), "--recipe", directory.Combine("recipe.json")], (build, _) =>
        {
            target = build.Target;
            return Task.CompletedTask;
        });

        Assert.Equal(new RecipeTarget { Distribution = "ubuntu", Release = "24.04", Architecture = "amd64", Kernel = "7.0.0-31" }, target);
    }

    [Fact]
    public async Task Session_AFailingRecipe_EndsWithItsReason()
    {
        RecipeSession session = new(new ScriptOutput(written));

        int code = await session.Run(["--payload", directory.Combine("payload"), "--cache", directory.Combine("cache"), "--recipe", directory.Combine("recipe.json")], (_, _) => throw new InvalidOperationException("no network"));

        Assert.Equal(1, code);
        Assert.Contains("no network", written.ToString());
    }

    [Fact]
    public async Task Session_ARecipeWithoutABaseline_RunsButCannotDownloadUbuntuPackages()
    {
        directory.Write("recipe.json", "{ \"system\": { \"architecture\": \"amd64\" } }");
        RecipeSession session = new(new ScriptOutput(written));
        IRecipeBuild? given = null;

        int code = await session.Run(["--payload", directory.Combine("payload"), "--cache", directory.Combine("cache"), "--recipe", directory.Combine("recipe.json")], (build, _) =>
        {
            given = build;
            return Task.CompletedTask;
        });

        Assert.Equal(0, code);
        Assert.Null(given!.Baseline);
        await Assert.ThrowsAsync<InvalidOperationException>(() => given.Apt.Download(directory.Combine("debs"), ["tool"], []));
    }

    [Fact]
    public async Task Download_ASourceThatCouldInjectAnotherSourcesLine_IsRefused()
    {
        AptDownloader downloader = new(
            new() { Id = "base", Architecture = "amd64", Sources = [new("http://mirror/debian\ndeb http://evil/ x y", ["bookworm"], ["main"])], RepositoryKeys = directory.Combine("repository-keys.gpg"), InstalledPackages = directory.Combine("installed-packages.txt") },
            directory.Combine("cache"),
            runner.Object,
            Mock.Of<IScriptOutput>());

        await Assert.ThrowsAsync<InvalidOperationException>(() => downloader.Download(directory.Combine("debs"), ["tool"], []));
    }

    [Fact]
    public async Task Download_RepositoryKeysThatAreNotThere_AreRefused()
    {
        File.Delete(directory.Combine("repository-keys.gpg"));

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => Downloader().Download(directory.Combine("debs"), ["tool"], []));

        Assert.Contains("repository keys", error.Message);
    }

    [Theory]
    [InlineData("{ \"sources\": [ { \"uri\": \"u\", \"suites\": [ \"s\" ], \"components\": [ \"c\" ] } ] }", "no id")]
    [InlineData("{ \"id\": \"b\", \"sources\": [] }", "no sources")]
    [InlineData("{ \"id\": \"b\", \"sources\": [ { \"uri\": \"u\", \"suites\": [], \"components\": [ \"c\" ] } ] }", "no suites")]
    public async Task Session_ABaselineMissingSomething_EndsWithAFailedResultSayingWhat(string baseline, string reason)
    {
        directory.Write("recipe.json", $"{{ \"system\": {{ \"architecture\": \"amd64\" }}, \"baseline\": {baseline} }}");
        RecipeSession session = new(new ScriptOutput(written));

        int code = await session.Run(["--payload", directory.Combine("payload"), "--cache", directory.Combine("cache"), "--recipe", directory.Combine("recipe.json")], (_, _) => Task.CompletedTask);

        Assert.Equal(1, code);
        Assert.Contains(reason, written.ToString());
    }

    [Fact]
    public async Task Session_ARecipeWhoseSystemNamesNoArchitecture_Fails()
    {
        directory.Write("recipe.json", "{ \"system\": {}, \"baseline\": { \"id\": \"b\", \"sources\": [ { \"uri\": \"u\", \"suites\": [ \"s\" ], \"components\": [ \"c\" ] } ] } }");
        RecipeSession session = new(new ScriptOutput(written));

        int code = await session.Run(["--payload", directory.Combine("payload"), "--cache", directory.Combine("cache"), "--recipe", directory.Combine("recipe.json")], (_, _) => Task.CompletedTask);

        Assert.Equal(1, code);
        Assert.Contains("no architecture", written.ToString());
    }
}
