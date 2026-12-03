namespace BlueHeighliner.Bundler.Tests;

public sealed class BundleCatalogTests
{
    private static IScriptedBundle Bundle(string name, int order, params string[] requires)
    {
        Mock<IScriptedBundle> bundle = new();
        bundle.SetupGet(b => b.Name).Returns(name);
        bundle.SetupGet(b => b.Order).Returns(order);
        bundle.SetupGet(b => b.Requires).Returns(requires);
        return bundle.Object;
    }

    [Fact]
    public void All_IsOrderedByOrder()
        => Assert.Equal(["a", "b", "c"], CatalogOf([Bundle("c", 30), Bundle("a", 10), Bundle("b", 20)]).All.Select(bundle => bundle.Name));

    [Fact]
    public void Get_UnknownName_Throws()
        => Assert.Throws<ArgumentException>(() => CatalogOf([Bundle("a", 1)]).Get("zzz"));

    private static string RepositoryRecipes()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Bundler.slnx")))
        {
            folder = folder.Parent;
        }

        return Path.Combine(folder?.FullName ?? throw new InvalidOperationException("the repository was not found above the test output"), "Recipes");
    }

    [Fact]
    public void RealBundles_AreAllRecipesWithUniqueNamesAndKnownRequirements()
    {
        using ServiceProvider services = new ServiceCollection()
            .AddBundler(_ => new ObservableLog(), null, RepositoryRecipes())
            .BuildServiceProvider();

        IBundleCatalog catalog = services.GetRequiredService<IBundleCatalog>();

        Assert.Equal(catalog.All.Count, catalog.All.Select(bundle => bundle.Name).Distinct().Count());
        Assert.NotEmpty(catalog.All);
        Assert.All(catalog.All, bundle => Assert.IsAssignableFrom<IScriptedBundle>(bundle));
        Assert.Contains(catalog.All, bundle => bundle.Name == "git@ubuntu-24.04-amd64");
        Assert.All(catalog.All, bundle => Assert.All(bundle.Requires, required => Assert.Contains(catalog.All, other => other.Name == required || (other is IScriptedBundle scripted && scripted.BaseName == required))));
        Assert.All(catalog.All, bundle => Assert.NotEmpty(bundle.Description));
    }

    [Theory]
    [InlineData("dotnet", new string[0])]
    [InlineData("ollama", new string[0])]
    [InlineData("python", new string[0])]
    [InlineData("node", new string[0])]
    [InlineData("chroma-db", new[] { "ollama" })]
    [InlineData("open-code", new[] { "git" })]
    [InlineData("vs-code", new[] { "git", "dotnet", "ollama" })]
    [InlineData("gemma", new[] { "ollama" })]
    [InlineData("xunit", new[] { "dotnet" })]
    [InlineData("godot", new[] { "dotnet" })]
    [InlineData("blender", new string[0])]
    [InlineData("auto-remote", new[] { "git", "dotnet", "ollama", "gemma", "open-code" })]
    public void RealBundles_NeedExactlyTheBundlesTheyUse(string name, string[] requires)
    {
        using ServiceProvider services = new ServiceCollection()
            .AddBundler(_ => new ObservableLog(), null, RepositoryRecipes())
            .BuildServiceProvider();

        Assert.Equal(requires, services.GetRequiredService<IBundleCatalog>().Get(name).Requires);
    }

    [Fact]
    public void Requirements_AreInstalledBeforeTheBundlesThatNeedThem()
    {
        using ServiceProvider services = new ServiceCollection()
            .AddBundler(_ => new ObservableLog(), null, RepositoryRecipes())
            .BuildServiceProvider();

        IBundleCatalog catalog = services.GetRequiredService<IBundleCatalog>();

        foreach (IBundle bundle in catalog.All)
        {
            Assert.All(bundle.Requires, required => Assert.True(catalog.Get(required).Order < bundle.Order));
        }
    }

    private static Mock<IScriptedBundle> Variant(string baseName, string id, int specificity, string? mismatch = null, bool canBuild = true)
    {
        Mock<IScriptedBundle> bundle = new();
        bundle.SetupGet(b => b.Name).Returns(id);
        bundle.SetupGet(b => b.BaseName).Returns(baseName);
        bundle.SetupGet(b => b.Order).Returns(50);
        bundle.SetupGet(b => b.Specificity).Returns(specificity);
        bundle.SetupGet(b => b.CanBuild).Returns(canBuild);
        bundle.Setup(b => b.Mismatch()).Returns(mismatch);
        return bundle;
    }

    private static BundleCatalog CatalogOf(IEnumerable<IScriptedBundle> variants, params string[] installed)
    {
        Mock<IScriptedBundles> scripted = new();
        scripted.Setup(s => s.Find()).Returns([.. variants]);
        Mock<IStateStore> states = new();
        states.Setup(s => s.Names()).Returns([]);
        foreach (IScriptedBundle variant in variants)
        {
            Mock<IBundleState> state = new();
            state.SetupGet(s => s.IsInstalled).Returns(installed.Contains(variant.Name));
            states.Setup(s => s.Get(variant.Name)).Returns(state.Object);
        }

        return new(scripted.Object, states.Object);
    }

    [Fact]
    public void Get_ABareNameChoosesTheVariantThatNeedsTheMostOfTheComputerAmongThoseThatFit()
    {
        IScriptedBundle broad = Variant("gimp", "gimp@ubuntu-x64", 12).Object;
        IScriptedBundle narrow = Variant("gimp", "gimp@ubuntu-24.04-x64", 14).Object;
        IScriptedBundle other = Variant("gimp", "gimp@ubuntu-26.04-x64", 14, "it needs ubuntu 26.04").Object;

        Assert.Same(narrow, CatalogOf([broad, narrow, other]).Get("gimp"));
    }

    [Fact]
    public void Get_AnExactNameAlwaysWinsOverTheVariantsOfThatName()
    {
        IScriptedBundle exact = Bundle("gimp", 1);
        IScriptedBundle variant = Variant("gimp", "gimp@ubuntu-x64", 12).Object;
        BundleCatalog catalog = CatalogOf([exact, variant]);

        Assert.Same(exact, catalog.Get("gimp"));
        Assert.Same(variant, catalog.Get("gimp@ubuntu-x64"));
    }

    [Fact]
    public void All_IncludesABundleAnOlderBuildInstalledAndNothingElseFromTheRecords()
    {
        using TempDirectory directory = new();
        directory.Write("state/old/uninstall.sh", "#!/bin/bash\n");
        directory.Write("state/gimp@ubuntu-24.04-amd64/script/install.dll", "x");
        directory.Write("state/empty/notes.txt", "x");
        Mock<IScriptedBundles> scripted = new();
        scripted.Setup(s => s.Find()).Returns([]);
        Mock<IStateStore> states = new();
        states.Setup(s => s.Names()).Returns(["empty", "gimp@ubuntu-24.04-amd64", "old", "older"]);
        foreach (string name in new[] { "empty", "gimp@ubuntu-24.04-amd64", "old", "older" })
        {
            Mock<IBundleState> state = new();
            state.SetupGet(s => s.IsInstalled).Returns(name == "older");
            state.Setup(s => s.PathOf("uninstall.sh")).Returns(directory.Combine("state", name, "uninstall.sh"));
            states.Setup(s => s.Get(name)).Returns(state.Object);
        }

        IReadOnlyList<IBundle> found = new BundleCatalog(scripted.Object, states.Object).All;

        Assert.All(found, bundle => Assert.IsType<LegacyBundle>(bundle));
        Assert.Equal(["old", "older"], found.Select(bundle => bundle.Name));
    }

    [Fact]
    public void Get_ABareNameTakesTheInstalledVariantEvenWhenAnotherFitsBetter()
    {
        IScriptedBundle installed = Variant("gimp", "gimp@ubuntu-x64", 12).Object;
        IScriptedBundle better = Variant("gimp", "gimp@ubuntu-24.04-x64", 14).Object;

        Assert.Same(installed, CatalogOf([installed, better], "gimp@ubuntu-x64").Get("gimp"));
    }

    [Fact]
    public void Get_ABareNameThatNoVariantFits_ExplainsWhyForEach()
    {
        BundleCatalog catalog = CatalogOf([Variant("gimp", "gimp@ubuntu-26.04-x64", 14, "it needs ubuntu 26.04").Object, Variant("gimp", "gimp@debian-x64", 12, "it needs debian").Object]);

        ArgumentException error = Assert.Throws<ArgumentException>(() => catalog.Get("gimp"));

        Assert.Contains("no variant of gimp fits this computer", error.Message);
        Assert.Contains("gimp@ubuntu-26.04-x64 (it needs ubuntu 26.04)", error.Message);
        Assert.Contains("gimp@debian-x64 (it needs debian)", error.Message);
    }

    [Fact]
    public void Get_ABareNameWithTwoEquallyGoodVariants_AsksForAnId()
    {
        BundleCatalog catalog = CatalogOf([Variant("tool", "tool@ubuntu-x64-a", 12).Object, Variant("tool", "tool@ubuntu-x64-b", 12).Object]);

        ArgumentException error = Assert.Throws<ArgumentException>(() => catalog.Get("tool"));

        Assert.Contains("equally well", error.Message);
    }

    [Fact]
    public void Variants_ListsEveryVariantOfAName()
        => Assert.Equal(["a@x", "a@y"], CatalogOf([Variant("a", "a@x", 1).Object, Variant("a", "a@y", 1, "no").Object, Variant("b", "b@x", 1).Object]).Variants("a").Select(variant => variant.Name).Order(StringComparer.Ordinal));
}
