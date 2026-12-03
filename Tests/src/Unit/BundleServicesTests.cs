namespace BlueHeighliner.Bundler.Tests;

public sealed class BundleServicesTests
{
    private static Mock<IScriptedBundle> Recipe(string name, params ScriptService[] services)
    {
        Mock<IScriptedBundle> bundle = new();
        bundle.SetupGet(b => b.Name).Returns(name);
        bundle.SetupGet(b => b.Services).Returns(services);
        return bundle;
    }

    private static BundleServices Create(params IScriptedBundle[] bundles)
    {
        Mock<IScriptedBundles> scripted = new();
        scripted.Setup(s => s.Find()).Returns(bundles);
        return new(scripted.Object);
    }

    [Fact]
    public void For_IsTheServicesTableOfTheRecipe()
    {
        ScriptService service = new() { Service = "GIMP", Version = "2.10", Description = "Photo editor.", Licenses = ["GPL-3.0", "MIT"], Usage = "Free use." };

        ServiceRow row = Assert.Single(Create(Recipe("gimp@ubuntu-24.04-amd64", service).Object).For("gimp@ubuntu-24.04-amd64"));

        Assert.Equal(("GIMP", "2.10", "Photo editor.", "Free use."), (row.Service, row.Version, row.Description, row.Usage));
        Assert.Equal(["GPL-3.0", "MIT"], row.Licenses);
        Assert.Equal(["GPL-3.0", "MIT"], row.Links.Select(link => link.Id));
    }

    [Fact]
    public void For_ABundleThatIsNotOfARecipe_HasNoRows()
        => Assert.Empty(Create(Recipe("gimp@ubuntu-24.04-amd64").Object).For("old"));
}
