namespace BlueHeighliner.Bundler.Tests;

public sealed class RecipeBuilderTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly Mock<IPaths> paths = new();
    private readonly Mock<IMachine> machine = new();
    private readonly Mock<IProcessRunner> processes = new();
    private readonly Mock<IScriptRunner> scripts = new();
    private readonly Mock<ICompatibility> compatibility = new();
    private readonly ScriptDocuments documents = new();
    private readonly RecipeBuilder builder;
    private readonly List<ProcessCommand> ran = [];
    private Dictionary<string, string> components = new() { ["tool"] = "1.2" };
    private int protocol = 1;

    public RecipeBuilderTests()
    {
        paths.SetupGet(p => p.Recipes).Returns(directory.Combine("recipes"));
        paths.SetupGet(p => p.Cache).Returns(directory.Combine("cache"));
        machine.Setup(m => m.FindExecutable("dotnet")).Returns("/usr/bin/dotnet");
        compatibility.SetupGet(c => c.Protocol).Returns(1);
        directory.Write("recipes/tool@ubuntu-amd64/installed-packages.txt", "Package: libc6\n");
        directory.Write("recipes/tool@ubuntu-amd64/build.cs", "build");
        directory.Write("recipes/tool@ubuntu-amd64/install.cs", "install");
        directory.Write("recipes/tool@ubuntu-amd64/info/review.md", "notes");
        directory.Write("recipes/tool@ubuntu-amd64/assets/licenses/Own.txt", "own text");
        directory.Write("recipes/tool@ubuntu-amd64/assets/texts/permissive.txt", "mit text");
        scripts.Setup(s => s.Run(It.IsAny<ProcessCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync((ProcessCommand command, CancellationToken _) =>
        {
            ran.Add(command);
            return new ScriptOutcome { Components = components };
        });
        scripts.Setup(s => s.RunScript(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => new ScriptOutcome { Protocol = protocol });
        processes.Setup(p => p.Run(It.IsAny<ProcessCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync((ProcessCommand command, CancellationToken _) =>
        {
            ran.Add(command);
            string output = command.Arguments[^1];
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "install.dll"), "dll");
            File.WriteAllText(Path.Combine(output, "ScriptKit.dll"), "kit");
            File.WriteAllText(Path.Combine(output, "install.pdb"), "symbols");
            return new ProcessResult(0, string.Empty, string.Empty);
        });
        builder = new(paths.Object, machine.Object, processes.Object, scripts.Object, documents, compatibility.Object, new ScriptSystems(), new Resources(), new Hashing(), Mock.Of<ILog>());
    }

    public void Dispose()
        => directory.Dispose();

    private Recipe Recipe(string name = "tool", params string[] licenses)
        => new()
        {
            Name = name,
            Description = "Tool",
            System = new() { Distribution = "ubuntu", Architecture = "amd64" },
            Baseline = new() { Id = "base" },
            Licenses = new Dictionary<string, string> { ["Own"] = "assets/licenses/Own.txt", ["MIT"] = "assets/texts/permissive.txt" },
            Services =
            [
                new() { Service = "Tool", Component = "tool", Description = "d", Licenses = licenses.Length > 0 ? licenses : ["Own", "MIT"], Usage = "Free use." },
                new() { Service = "Libraries", Description = "d", Licenses = ["MIT"], Usage = "Free use." },
            ],
        };

    private Task<BuildResult> Build(Recipe recipe)
        => builder.Build(directory.Combine("recipes", "tool@ubuntu-amd64"), recipe, directory.Combine("staging"));

    [Fact]
    public async Task Build_RunsTheRecipeCompilesTheScriptAndWritesTheManifest()
    {
        BuildResult result = await Build(Recipe());

        Assert.Equal(["tool 1.2"], result.Components);
        string tree = directory.Combine("cache", "recipes", "work", "tool@ubuntu-amd64", "tree");
        Assert.True(File.Exists(Path.Combine(tree, "Kits", "ScriptKit", "ScriptKit.csproj")));
        Assert.True(File.Exists(Path.Combine(tree, "Kits", "RecipeKit", "src", "RecipeHost.cs")));
        Assert.DoesNotContain(Directory.EnumerateFiles(Path.Combine(tree, "Kits"), "*", SearchOption.AllDirectories), file => file.Contains("/obj/") || file.Contains("/bin/"));
        Assert.Equal(Path.Combine(tree, "Recipes", "tool@ubuntu-amd64"), ran[0].WorkingDirectory);
        Assert.False(Directory.Exists(Path.Combine(tree, "Recipes", "tool@ubuntu-amd64", "info")));
        Assert.True(File.Exists(Path.Combine(tree, "Recipes", "Directory.Build.props")));
        Assert.Equal(["run", "--no-cache", "-p:PublishAot=false", "-p:UseAppHost=false", "build.cs", "--"], ran[0].Arguments.Take(6));
        Assert.Contains(directory.Combine("staging", "payload"), ran[0].Arguments);
        Assert.Equal(Path.Combine(tree, "Recipes", "tool@ubuntu-amd64", "recipe.json"), ran[0].Arguments[ran[0].Arguments.ToList().IndexOf("--recipe") + 1]);
        Assert.Equal(["build", "install.cs"], ran[1].Arguments.Take(2));
        Assert.Contains("-p:PublishAot=false", ran[1].Arguments);
        Assert.Contains("-p:UseAppHost=false", ran[1].Arguments);
        Assert.All(ran, command => Assert.StartsWith(directory.Combine("cache"), command.Environment!["HOME"]));
        Assert.Equal(["ScriptKit.dll", "install.dll"], Directory.EnumerateFiles(directory.Combine("staging", "script")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("install", File.ReadAllText(directory.Combine("staging", "script", "source", "install.cs")));

        ScriptManifest manifest = documents.Parse<ScriptManifest>(File.ReadAllText(directory.Combine("staging", "manifest.json")));
        Assert.Equal(["1.2", "-"], manifest.Services.Select(service => service.Version));
        Assert.Equal("own text", manifest.Licenses["Own"]);
        Assert.Equal("mit text", manifest.Licenses["MIT"]);
        Assert.Equal(("tool", "tool@ubuntu-amd64", 1, Environment.Version.Major), (manifest.Name, manifest.Id, manifest.Protocol, manifest.Runtime));
        Assert.Equal(new ScriptSystem { Distribution = "ubuntu", Architecture = "amd64" }, manifest.System);
    }

    [Fact]
    public async Task Build_WithoutTheSdk_SaysSo()
    {
        machine.Setup(m => m.FindExecutable("dotnet")).Returns((string?)null);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => Build(Recipe()));

        Assert.Contains(".NET SDK", error.Message);
    }

    [Fact]
    public async Task Build_AFolderNotNamedAfterTheBundleId_IsRefusedBeforeAnythingRuns()
    {
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => Build(Recipe("other")));

        Assert.Contains("has to be named other@ubuntu-amd64", error.Message);
        Assert.Empty(ran);
    }

    [Fact]
    public async Task Build_RecordsTheBaselineItWasBuiltAgainstInTheManifest()
    {
        await Build(Recipe());

        ScriptManifest manifest = documents.Parse<ScriptManifest>(File.ReadAllText(directory.Combine("staging", "manifest.json")));
        Assert.Equal(new ScriptBaseline { Id = "base", PackageListSha256 = Convert.ToHexStringLower(SHA256.HashData("Package: libc6\n"u8)) }, manifest.Baseline);
    }

    [Fact]
    public async Task Build_WithoutABaseline_RecordsNone()
    {
        await Build(Recipe() with { Baseline = null });

        Assert.Null(documents.Parse<ScriptManifest>(File.ReadAllText(directory.Combine("staging", "manifest.json"))).Baseline);
    }

    [Fact]
    public async Task Build_ABaselineWithoutItsPackageList_IsRefusedBeforeAnythingRuns()
    {
        File.Delete(directory.Combine("recipes", "tool@ubuntu-amd64", "installed-packages.txt"));

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => Build(Recipe()));

        Assert.Contains("the baseline of tool@ubuntu-amd64 cannot be read", error.Message);
        Assert.Contains("installed-packages.txt", error.Message);
        Assert.Empty(ran);
    }

    [Fact]
    public void ARecipeWhoseBaselineHasNoId_CannotBeRead()
    {
        string recipe = "{ \"name\": \"tool\", \"description\": \"d\", \"system\": { \"distribution\": \"ubuntu\", \"architecture\": \"amd64\" }, \"services\": [], \"baseline\": {} }";

        Assert.Throws<InvalidDataException>(() => documents.Parse<Recipe>(recipe));
    }

    [Fact]
    public async Task Build_ALicenseWithNoEntry_Fails()
    {
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => Build(Recipe(licenses: ["NoSuchLicense"])));

        Assert.Contains("NoSuchLicense needs an entry", error.Message);
    }

    [Theory]
    [InlineData("assets/licenses/missing.txt", "was not found in the recipe")]
    [InlineData("../tool.txt", "needs an entry")]
    [InlineData("/etc/hostname", "needs an entry")]
    public async Task Build_ALicenseWhoseFileIsMissingOrOutsideTheRecipe_Fails(string path, string reason)
    {
        Recipe recipe = Recipe(licenses: ["Own"]) with { Licenses = new Dictionary<string, string> { ["Own"] = path, ["MIT"] = "assets/texts/permissive.txt" } };

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => Build(recipe));

        Assert.Contains(reason, error.Message);
    }

    [Fact]
    public async Task Build_ComponentsThatDoNotMatchTheServices_Fail()
    {
        components = new() { ["something-else"] = "1" };

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => Build(Recipe()));

        Assert.Contains("did not report the component tool", error.Message);
    }

    [Fact]
    public async Task Build_AScriptSpeakingAnotherProtocol_Fails()
    {
        protocol = 2;

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => Build(Recipe()));

        Assert.Contains("speaks protocol 2", error.Message);
    }
}
