namespace BlueHeighliner.Bundler.Tests;

public sealed class ScriptSystemsTests
{
    private readonly ScriptSystems systems = new();

    private static ScriptSystem Needs(string distribution = "ubuntu", string? release = null, string? kernel = null, string architecture = "amd64")
        => new() { Distribution = distribution, Architecture = architecture, Release = release, Kernel = kernel };

    private static SystemFacts Computer(string distribution = "ubuntu", string? release = "24.04.5", string? kernel = "7.0.0-31-generic", string architecture = "amd64", params string[] basedOn)
        => new() { Architecture = architecture, Distribution = distribution, Lineage = [distribution, .. basedOn], Release = release, Kernel = kernel };

    [Fact]
    public void Id_NamesOnlyWhatTheBundleNeeds()
    {
        Assert.Equal("node@debian-amd64", systems.Id("node", Needs("debian")));
        Assert.Equal("gimp@ubuntu-24.04-amd64", systems.Id("gimp", Needs("ubuntu", "24.04")));
        Assert.Equal("a2000@ubuntu-24.04-amd64-kernel-7.0.0-31", systems.Id("a2000", Needs("ubuntu", "24.04", "7.0.0-31")));
        Assert.Equal("tool@debian-12-arm64", systems.Id("tool", Needs("debian", "12", architecture: "arm64")));
    }

    [Theory]
    [InlineData("Gimp")]
    [InlineData("a b")]
    [InlineData("../x")]
    [InlineData("")]
    [InlineData("a@b")]
    public void Id_ABadName_Throws(string name)
        => Assert.Throws<InvalidDataException>(() => systems.Id(name, Needs()));

    [Theory]
    [InlineData("x64", "ubuntu", null, null)]
    [InlineData("sparc", "ubuntu", null, null)]
    [InlineData("amd64", "Ubuntu", null, null)]
    [InlineData("amd64", "ubuntu", "24 04", null)]
    [InlineData("amd64", "ubuntu", null, "7 0")]
    [InlineData("amd64", "", null, null)]
    public void Id_RequirementsThatMakeNoSense_Throw(string architecture, string distribution, string? release, string? kernel)
        => Assert.Throws<InvalidDataException>(() => systems.Id("tool", Needs(distribution, release, kernel, architecture)));

    [Fact]
    public void Describe_SaysTheSameInWords()
    {
        Assert.Equal("debian amd64", systems.Describe(Needs("debian")));
        Assert.Equal("ubuntu 24.04 amd64", systems.Describe(Needs("ubuntu", "24.04")));
        Assert.Equal("ubuntu 24.04 amd64 kernel 7.0.0-31", systems.Describe(Needs("ubuntu", "24.04", "7.0.0-31")));
    }

    [Fact]
    public void Specificity_RisesWithTheNearnessOfTheDistributionAndEverythingElseTheBundleNeeds()
    {
        SystemFacts mint = Computer("linuxmint", "22", basedOn: ["ubuntu", "debian"]);

        int family = systems.Specificity(Needs("debian"), mint);
        int ubuntu = systems.Specificity(Needs("ubuntu"), mint);
        int own = systems.Specificity(Needs("linuxmint"), mint);
        int release = systems.Specificity(Needs("linuxmint", "22"), mint);
        int point = systems.Specificity(Needs("linuxmint", "22.1"), mint);
        int kernel = systems.Specificity(Needs("linuxmint", "22.1", "7.0.0-31"), mint);

        Assert.True(family < ubuntu && ubuntu < own && own < release && release < point && point < kernel);
    }

    [Theory]
    [InlineData("24.04", "24.04", true)]
    [InlineData("24.04", "24.04.5", true)]
    [InlineData("24.04.5", "24.04.5", true)]
    [InlineData("24.04.5", "24.04.6", false)]
    [InlineData("24.04.5", "24.04", false)]
    [InlineData("24.04", "24.041", false)]
    [InlineData("24.04", "26.04", false)]
    [InlineData("24.04", null, false)]
    public void Mismatch_AReleaseFitsItselfAndItsPointReleases(string required, string? actual, bool fits)
        => Assert.Equal(fits, systems.Mismatch(Needs("ubuntu", required), Computer(release: actual, basedOn: "debian")) is null);

    [Theory]
    [InlineData("7.0.0-31", "7.0.0-31-generic", true)]
    [InlineData("7.0.0-31", "7.0.0-31", true)]
    [InlineData("7.0.0-31", "7.0.0-310-generic", false)]
    [InlineData("7.0.0-31", "7.0.0-43-generic", false)]
    [InlineData("7.0.0-31", null, false)]
    public void Mismatch_AKernelFitsWithAnySuffix(string required, string? actual, bool fits)
        => Assert.Equal(fits, systems.Mismatch(Needs("ubuntu", kernel: required), Computer(kernel: actual, basedOn: "debian")) is null);

    [Fact]
    public void Mismatch_ADistributionFitsItselfAndWhatItIsBasedOn()
    {
        SystemFacts mint = Computer("linuxmint", "22", basedOn: ["ubuntu", "debian"]);

        Assert.Null(systems.Mismatch(Needs("linuxmint"), mint));
        Assert.Null(systems.Mismatch(Needs("ubuntu"), mint));
        Assert.Null(systems.Mismatch(Needs("debian"), mint));
        Assert.Contains("needs debian and this computer runs ubuntu", systems.Mismatch(Needs("debian"), Computer("ubuntu", basedOn: [])));
        Assert.Contains("needs fedora", systems.Mismatch(Needs("fedora"), mint));
        Assert.Contains("an unknown distribution", systems.Mismatch(Needs("ubuntu"), new SystemFacts { Architecture = "amd64" }));
    }

    [Fact]
    public void Mismatch_ADerivativeNeverFitsAReleaseOfWhatItIsBasedOn()
    {
        SystemFacts mint = Computer("linuxmint", "22", basedOn: ["ubuntu", "debian"]);

        string? reason = systems.Mismatch(Needs("ubuntu", "24.04"), mint);

        Assert.Contains("linuxmint, which is based on ubuntu but numbers its releases differently", reason);
        Assert.Null(systems.Mismatch(Needs("linuxmint", "22"), mint));
    }

    [Fact]
    public void Mismatch_TheArchitectureAlwaysHasToFit()
        => Assert.Contains("needs arm64 and this computer is amd64", systems.Mismatch(Needs(architecture: "arm64"), Computer(basedOn: "debian")));

    [Theory]
    [InlineData("NAME=\"Ubuntu\"\nVERSION_ID=\"24.04\"\nVERSION=\"24.04.5 LTS (Noble Numbat)\"\nID=ubuntu\nID_LIKE=debian\n", "ubuntu", "ubuntu,debian", "24.04.5")]
    [InlineData("ID=debian\nVERSION_ID=\"12\"\nVERSION=\"12 (bookworm)\"\n", "debian", "debian", "12")]
    [InlineData("ID=linuxmint\nID_LIKE=\"ubuntu debian\"\nVERSION_ID=\"22\"\nVERSION=\"22 (Wilma)\"\n", "linuxmint", "linuxmint,ubuntu,debian", "22")]
    [InlineData("ID=arch\n", "arch", "arch", null)]
    [InlineData("ID=custom\nID_LIKE=custom\nVERSION_ID=\"1.2\"\nVERSION=\"Rolling\"\n", "custom", "custom", "1.2")]
    [InlineData("", null, "", null)]
    public void Machine_SystemOf_ReadsTheDistributionItsLineageAndTheMostSpecificRelease(string osRelease, string? distribution, string lineage, string? release)
    {
        SystemFacts facts = new Machine().SystemOf(osRelease, "7.0.0-43-generic");

        Assert.Equal((distribution, lineage, release, "7.0.0-43-generic"), (facts.Distribution, string.Join(',', facts.Lineage), facts.Release, facts.Kernel));
    }
}
