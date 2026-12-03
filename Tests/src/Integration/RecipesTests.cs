namespace BlueHeighliner.Bundler.Tests;

public sealed class RecipesTests
{
    private readonly ScriptDocuments documents = new();
    private readonly ScriptSystems systems = new();
    private readonly string recipes = Path.Combine(Repository(), "Recipes");

    private static string Repository()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Bundler.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("the repository was not found above the test output");
    }

    public static TheoryData<string> Folders()
    {
        TheoryData<string> data = [];
        foreach (string folder in Directory.EnumerateDirectories(Path.Combine(Repository(), "Recipes")).Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileName(folder));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Folders))]
    public void ARecipe_IsNamedAfterItsIdAndCompleteAndItsLicensesHaveTexts(string folder)
    {
        string directory = Path.Combine(recipes, folder);
        Recipe recipe = documents.Parse<Recipe>(File.ReadAllText(Path.Combine(directory, "recipe.json")));

        Assert.Equal(folder, systems.Id(recipe.Name, recipe.System));
        Assert.NotEmpty(recipe.Description);
        Assert.NotEmpty(recipe.Services);
        Assert.All(new[] { "build.cs", "install.cs", "info/review.md" }, file => Assert.True(File.Exists(Path.Combine(directory, file)), $"{folder} has no {file}"));
        string build = File.ReadAllText(Path.Combine(directory, "build.cs"));
        foreach (ScriptService service in recipe.Services)
        {
            Assert.NotEmpty(service.Licenses);
            Assert.All(service.Licenses, license => Assert.True(File.Exists(recipe.LicenseFile(directory, license)), $"{folder}: no text for the license {license}"));
            if (service.Component is not null)
            {
                Assert.Contains($"\"{service.Component}\"", build);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Folders))]
    public void ARecipeThatDownloadsDebianPackages_HasACompleteBaseline(string folder)
    {
        string directory = Path.Combine(recipes, folder);
        if (!File.ReadAllText(Path.Combine(directory, "build.cs")).Contains("build.Apt", StringComparison.Ordinal))
        {
            return;
        }

        JsonNode? baseline = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, "recipe.json")))!["baseline"];

        Assert.NotNull(baseline);
        Assert.NotEmpty(baseline["id"]!.GetValue<string>());
        Assert.NotEmpty(baseline["sources"]!.AsArray());
        Assert.True(File.Exists(Path.Combine(directory, "repository-keys.gpg")), $"{folder}: the repository keys are missing");
        Assert.Contains("Package: ", File.ReadAllText(Path.Combine(directory, "installed-packages.txt")));
    }

    [Fact]
    public void EveryRecipeInTheRepository_IsFoundAsABundleWithoutRunningAnything()
    {
        Mock<IPaths> paths = new();
        paths.SetupGet(p => p.Recipes).Returns(recipes);
        paths.SetupGet(p => p.Bundles).Returns(Path.Combine(Path.GetTempPath(), "bundler-no-bundles"));
        paths.SetupGet(p => p.State).Returns(Path.Combine(Path.GetTempPath(), "bundler-no-state"));
        Mock<ILog> log = new();
        BundleFiles files = new(paths.Object);
        ScriptedBundles bundles = new(paths.Object, files, new BundleArchive(new Hashing(), files, Mock.Of<IBundleSigning>()), Mock.Of<IRecipeBuilder>(), Mock.Of<IScriptRunner>(), Mock.Of<IInstalledScripts>(), documents, Mock.Of<ICompatibility>(), systems, log.Object);

        IReadOnlyList<IScriptedBundle> found = bundles.Find();

        Assert.Equal(Directory.EnumerateDirectories(recipes).Select(Path.GetFileName).Order(StringComparer.Ordinal), found.Select(bundle => bundle.Name).Order(StringComparer.Ordinal));
        Assert.All(found, bundle => Assert.True(bundle.CanBuild));
        log.Verify(l => l.Write(LogLevel.Warning, It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void TheOllamaUnitFiles_HaveNoBackslashEscapesThatSystemdWouldMangle_AndTheGpuWaitUsesAPatternGrepAccepts()
    {
        string install = File.ReadAllText(Path.Combine(recipes, "ollama@ubuntu-24.04-amd64", "install.cs"));
        string[] literals = [.. Regex.Matches(install, "\"\"\"\\r?\\n(.*?)\\r?\\n\"\"\"", RegexOptions.Singleline).Select(match => match.Groups[1].Value).Where(text => !text.StartsWith("[Desktop Entry]", StringComparison.Ordinal))];

        Assert.Equal(2, literals.Length);
        Assert.All(literals, text => Assert.DoesNotContain('\\', text));
        string line = literals.SelectMany(text => text.Split('\n')).Single(entry => entry.StartsWith("ExecStartPre=", StringComparison.Ordinal));
        Assert.Contains("grep -qi \"[[]10de:\"", line);
    }

    [Theory]
    [MemberData(nameof(Folders))]
    public void ARecipe_HasItsCheckForTheEndToEndVerification(string folder)
    {
        string checks = File.ReadAllText(Path.Combine(recipes, "..", "Scripts", "Verify", "checks.sh"));

        Assert.Contains($"\nc_{folder.Split('@')[0].Replace('-', '_')}() {{\n", checks);
    }

    [Theory]
    [MemberData(nameof(Folders))]
    public void ARecipesScripts_CarryNoDirectivesOrUsings_BecauseBundlerSuppliesThem(string folder)
    {
        foreach (string file in new[] { "build.cs", "install.cs" })
        {
            string[] lines = File.ReadAllLines(Path.Combine(recipes, folder, file));

            Assert.DoesNotContain(lines, line => line.StartsWith("#:", StringComparison.Ordinal) || line.StartsWith("using ", StringComparison.Ordinal));
        }
    }

    [Theory]
    [MemberData(nameof(Folders))]
    public void ARecipe_ListsAndCarriesExactlyTheLicensesItsServicesName_InItsAssets(string folder)
    {
        string directory = Path.Combine(recipes, folder);
        Recipe recipe = documents.Parse<Recipe>(File.ReadAllText(Path.Combine(directory, "recipe.json")));

        Assert.Equal(recipe.Services.SelectMany(service => service.Licenses).Distinct().Order(StringComparer.Ordinal), recipe.Licenses.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(
            recipe.Licenses.Values.Order(StringComparer.Ordinal),
            Directory.EnumerateFiles(Path.Combine(directory, "assets", "licenses")).Select(file => $"assets/licenses/{Path.GetFileName(file)}").Order(StringComparer.Ordinal));
    }
}
