namespace BlueHeighliner.Bundler.Tests;

public sealed class ScriptedBundlesTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly Mock<IPaths> paths = new();
    private readonly Mock<ILog> log = new();
    private readonly Mock<IRecipeBuilder> builder = new();
    private readonly Mock<IScriptRunner> runner = new();
    private readonly Mock<IInstalledScripts> installed = new();
    private readonly Mock<ICompatibility> compatibility = new();
    private readonly ScriptDocuments documents = new();
    private readonly BundleFiles files;
    private readonly BundleArchive archive;
    private readonly ScriptedBundles bundles;

    public ScriptedBundlesTests()
    {
        paths.SetupGet(p => p.Recipes).Returns(directory.Combine("recipes"));
        paths.SetupGet(p => p.Bundles).Returns(directory.Combine("bundles"));
        paths.SetupGet(p => p.State).Returns(directory.Combine("state"));
        paths.SetupGet(p => p.Keys).Returns(directory.Combine("keys"));
        files = new(paths.Object);
        archive = new(new Hashing(), files, new BundleSigning(paths.Object));
        bundles = new(paths.Object, files, archive, builder.Object, runner.Object, installed.Object, documents, compatibility.Object, new ScriptSystems(), log.Object);
    }

    public void Dispose()
        => directory.Dispose();

    private ScriptManifest Manifest(string id, string description, params string[] requires)
        => new()
        {
            Format = 1,
            Name = id.Split('@')[0],
            Id = id,
            Description = description,
            Order = 5,
            Requires = requires,
            System = new() { Distribution = "ubuntu", Architecture = "amd64" },
            Protocol = 1,
            Runtime = 10,
            Services = [new() { Service = "Tool", Version = description, Description = "d", Licenses = ["Own"], Usage = "Free use." }],
            Licenses = new Dictionary<string, string> { ["Own"] = "own license text" },
        };

    private void HaveRecipe(string id, params string[] requires)
        => directory.Write($"recipes/{id}/recipe.json", documents.Format(new Recipe { Name = id.Split('@')[0], Description = "from the recipe", System = new() { Distribution = "ubuntu", Architecture = "amd64" }, Requires = requires, Licenses = new Dictionary<string, string>(), Services = [] }));

    private async Task HaveFile(ScriptManifest manifest)
    {
        string staging = directory.Combine("staging", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(staging, "a-first-by-name"));
        File.WriteAllText(Path.Combine(staging, "a-first-by-name", "one"), "1");
        File.WriteAllText(Path.Combine(staging, "a-first-by-name", "two"), "2");
        File.WriteAllText(Path.Combine(staging, "a-first-by-name", "three"), "3");
        File.WriteAllText(Path.Combine(staging, "manifest.json"), documents.Format(manifest));
        IReadOnlyDictionary<string, string> sums = await archive.ComputeChecksums(staging);
        await files.Write(manifest.Id, null, output => archive.Pack(staging, output, new() { Name = manifest.Id }, sums));
    }

    [Fact]
    public void Find_Nothing_IsEmpty()
        => Assert.Empty(bundles.Find());

    [Fact]
    public void Find_ARecipe_CanBeBuiltAndDescribesItself()
    {
        HaveRecipe("tool@ubuntu-amd64", "git");

        IScriptedBundle found = Assert.Single(bundles.Find());

        Assert.Equal(("tool@ubuntu-amd64", "tool", "from the recipe", "ubuntu amd64", true), (found.Name, found.BaseName, found.Description, found.Target, found.CanBuild));
        Assert.Equal(["git"], found.Requires);
    }

    [Fact]
    public async Task Find_ABundleFileAlone_IsListedFromTheManifestAtItsFront()
    {
        await HaveFile(Manifest("tool@ubuntu-amd64", "from the file"));

        IScriptedBundle found = Assert.Single(bundles.Find());

        Assert.Equal(("from the file", false, 5), (found.Description, found.CanBuild, found.Order));
        Assert.Equal("own license text", found.Licenses["Own"]);
    }

    [Fact]
    public void Find_InstallRecordsAlone_KeepTheBundleKnown()
    {
        directory.Write("state/tool@ubuntu-amd64/manifest.json", documents.Format(Manifest("tool@ubuntu-amd64", "installed one", "git")));

        IScriptedBundle found = Assert.Single(bundles.Find());

        Assert.Equal("installed one", found.Description);
        Assert.Equal(["git"], found.Requires);
    }

    [Fact]
    public async Task Find_AllThree_ShowTheFileButKeepTheRequirementsOfWhatIsInstalled()
    {
        HaveRecipe("tool@ubuntu-amd64");
        await HaveFile(Manifest("tool@ubuntu-amd64", "newer file", "new-need"));
        directory.Write("state/tool@ubuntu-amd64/manifest.json", documents.Format(Manifest("tool@ubuntu-amd64", "installed one", "old-need")));

        IScriptedBundle found = Assert.Single(bundles.Find());

        Assert.Equal("newer file", found.Description);
        Assert.Equal(["old-need"], found.Requires);
        Assert.True(found.CanBuild);
    }

    [Fact]
    public async Task BundleServicesAndTheirLicenseTexts_ComeFromTheBundle()
    {
        await HaveFile(Manifest("tool@ubuntu-amd64", "2.0"));

        ServiceRow row = Assert.Single(new BundleServices(bundles).For("tool@ubuntu-amd64"));

        Assert.Equal("2.0", row.Version);
        Assert.Equal("own license text", row.Texts["Own"]);
    }

    [Fact]
    public void Find_WhatCannotBeReadOrClaimsAnotherId_IsLeftOutWithOneWarningEach()
    {
        directory.Write("recipes/broken@ubuntu-amd64/recipe.json", "{ nope");
        directory.Write("state/wrong@ubuntu-amd64/manifest.json", documents.Format(Manifest("other@ubuntu-amd64", "x")));
        directory.Write("bundles/junk@ubuntu-amd64.bundle", "not a tar");
        directory.Write("bundles/git.bundle", "a built-in bundle is not looked into");
        directory.Write("recipes/Not-An-Id/recipe.json", "{}");

        Assert.Empty(bundles.Find());
        Assert.Empty(bundles.Find());

        log.Verify(l => l.Write(LogLevel.Warning, It.IsAny<string>()), Times.Exactly(3));
    }

    [Theory]
    [InlineData("gimp@ubuntu-24.04-amd64", true)]
    [InlineData("gimp", false)]
    [InlineData("../x@y", false)]
    [InlineData("a@../b", false)]
    [InlineData("A@b", false)]
    [InlineData("a@b\n", false)]
    public void IsId_AllowsOnlySafeNamesWithATarget(string name, bool expected)
        => Assert.Equal(expected, documents.IsId(name));

    [Fact]
    public void Parse_ADocumentWithoutARequiredField_Throws()
        => Assert.Throws<InvalidDataException>(() => documents.Parse<ScriptManifest>("{ \"id\": \"a@b\" }"));

    [Fact]
    public async Task Install_ChecksTheScriptBeforeSavingItAndRunsTheSavedOne()
    {
        await HaveFile(Manifest("tool@ubuntu-amd64", "x"));
        IScriptedBundle found = Assert.Single(bundles.Find());
        directory.Write("work/manifest.json", documents.Format(Manifest("tool@ubuntu-amd64", "x")));
        BundleState state = new(directory.Combine("state", "tool@ubuntu-amd64"));
        List<string> order = [];
        runner.Setup(r => r.RunScript(directory.Combine("work", "script", "install.dll"), It.Is<IReadOnlyList<string>>(arguments => arguments.SequenceEqual(new[] { "info" })), It.IsAny<CancellationToken>())).Callback(() => order.Add("info")).ReturnsAsync(new ScriptOutcome { Protocol = 1 });
        installed.Setup(i => i.Save(directory.Combine("work"), state)).Callback(() => order.Add("save"));
        installed.Setup(i => i.Run(state, "install", directory.Combine("work", "payload"), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).Callback(() => order.Add("install")).Returns(Task.CompletedTask);

        await found.Install(directory.Combine("work"), state, ["alice"]);

        Assert.Equal(["info", "save", "install"], order);
        compatibility.Verify(c => c.Require(It.IsAny<ScriptManifest>()), Times.Once);
    }

    [Fact]
    public async Task Install_AFileHoldingAnotherBundle_SavesAndRunsNothing()
    {
        await HaveFile(Manifest("tool@ubuntu-amd64", "x"));
        IScriptedBundle found = Assert.Single(bundles.Find());
        directory.Write("work/manifest.json", documents.Format(Manifest("other@ubuntu-amd64", "x")));

        await Assert.ThrowsAsync<InvalidDataException>(() => found.Install(directory.Combine("work"), new BundleState(directory.Combine("state", "tool@ubuntu-amd64")), []));

        installed.VerifyNoOtherCalls();
        runner.VerifyNoOtherCalls();
    }

    [Fact]
    public void RequireCompatible_AndBuild_NeedAFileAndARecipe()
    {
        directory.Write("state/tool@ubuntu-amd64/manifest.json", documents.Format(Manifest("tool@ubuntu-amd64", "x")));
        IScriptedBundle found = Assert.Single(bundles.Find());

        Assert.Throws<InvalidDataException>(found.RequireCompatible);
        Assert.Throws<InvalidOperationException>(() => { _ = found.Build(directory.Combine("staging")); });
    }

    [Fact]
    public async Task InstalledScripts_KeepsTheScriptAndManifestAndRunsTheCopy()
    {
        directory.Write("work/script/install.dll", "dll");
        directory.Write("work/script/source/install.cs", "source");
        directory.Write("work/manifest.json", "{}");
        BundleState state = new(directory.Combine("state", "tool@ubuntu-amd64"));
        InstalledScripts scripts = new(runner.Object);
        Assert.False(scripts.IsRecorded(state));

        scripts.Save(directory.Combine("work"), state);
        Directory.Delete(directory.Combine("work"), recursive: true);
        await scripts.Run(state, "uninstall", null, ["alice"]);

        Assert.True(scripts.IsRecorded(state));
        Assert.True(File.Exists(Path.Combine(state.Directory, "manifest.json")));
        Assert.True(File.Exists(Path.Combine(state.Directory, "script", "source", "install.cs")));
        runner.Verify(r => r.RunScript(Path.Combine(state.Directory, "script", "install.dll"), It.Is<IReadOnlyList<string>>(arguments => arguments.SequenceEqual(new[] { "uninstall", "--records", state.Directory, "--user", "alice" })), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Find_VariantsOfOneName_AreSeparateBundlesWithTheirOwnRequirements()
    {
        HaveRecipe("tool@ubuntu-amd64");
        directory.Write("recipes/tool@debian-amd64/recipe.json", documents.Format(new Recipe { Name = "tool", Description = "for debian", System = new() { Distribution = "debian", Architecture = "amd64" }, Licenses = new Dictionary<string, string>(), Services = [] }));
        compatibility.Setup(c => c.Mismatch(It.Is<ScriptSystem>(system => system.Distribution == "debian"))).Returns("it needs debian");
        compatibility.Setup(c => c.Specificity(It.IsAny<ScriptSystem>())).Returns(7);

        IReadOnlyList<IScriptedBundle> found = bundles.Find();

        Assert.Equal(["tool@debian-amd64", "tool@ubuntu-amd64"], found.Select(bundle => bundle.Name));
        Assert.All(found, bundle => Assert.Equal("tool", bundle.BaseName));
        Assert.Equal(["debian amd64", "ubuntu amd64"], found.Select(bundle => bundle.Target));
        Assert.Equal(["it needs debian", null], found.Select(bundle => bundle.Mismatch()));
        Assert.Equal(new ScriptSystem { Distribution = "debian", Architecture = "amd64" }, found[0].Needs);
        Assert.All(found, bundle => Assert.Equal(7, bundle.Specificity));
    }

    [Fact]
    public async Task Find_AFileWhoseIdDisagreesWithItsNameAndRequirements_IsLeftOutWithAWarning()
    {
        ScriptManifest honest = Manifest("tool@ubuntu-amd64", "x");
        await HaveFile(honest with { System = new() { Distribution = "ubuntu", Release = "24.04", Architecture = "amd64" } });

        Assert.Empty(bundles.Find());

        log.Verify(l => l.Write(LogLevel.Warning, It.Is<string>(text => text.Contains("but its name and requirements make tool@ubuntu-24.04-amd64"))), Times.Once);
    }

    [Fact]
    public void Licenses_OfABundleThatIsNotBuilt_AreReadFromTheFilesItsRecipeNames()
    {
        directory.Write("recipes/tool@ubuntu-amd64/assets/terms.txt", "the terms");
        directory.Write("recipes/tool@ubuntu-amd64/recipe.json", documents.Format(new Recipe
        {
            Name = "tool",
            Description = "x",
            System = new() { Distribution = "ubuntu", Architecture = "amd64" },
            Licenses = new Dictionary<string, string> { ["Own"] = "assets/terms.txt", ["Gone"] = "assets/gone.txt" },
            Services = [new() { Service = "Tool", Description = "d", Licenses = ["Own", "Gone", "Unlisted"], Usage = "Free use." }],
        }));

        IReadOnlyDictionary<string, string> texts = Assert.Single(bundles.Find()).Licenses;

        Assert.Equal(("Own", "the terms"), Assert.Single(texts.Select(text => (text.Key, text.Value))));
    }

    [Fact]
    public void Find_ARecipeWithRequirementsThatMakeNoSense_IsLeftOutWithAWarning()
    {
        directory.Write("recipes/tool@ubuntu-amd64/recipe.json", documents.Format(new Recipe { Name = "tool", Description = "x", System = new() { Distribution = "ubuntu", Architecture = "sparc" }, Licenses = new Dictionary<string, string>(), Services = [] }));

        Assert.Empty(bundles.Find());

        log.Verify(l => l.Write(LogLevel.Warning, It.Is<string>(text => text.Contains("is not an architecture a bundle can be for"))), Times.Once);
    }
}
