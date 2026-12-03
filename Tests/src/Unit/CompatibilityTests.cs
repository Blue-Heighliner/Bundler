namespace BlueHeighliner.Bundler.Tests;

public sealed class CompatibilityTests
{
    private readonly Mock<IMachine> machine = new();
    private readonly ScriptManifest manifest = new()
    {
        Format = 1,
        Name = "tool",
        Id = "tool@ubuntu-24.04-amd64",
        Description = "Tool",
        System = new() { Distribution = "ubuntu", Release = "24.04", Architecture = "amd64" },
        Protocol = 1,
        Runtime = 10,
        Services = [],
    };

    public CompatibilityTests()
        => Computer("ubuntu", ["ubuntu", "debian"], "24.04.5");

    private void Computer(string distribution, string[] lineage, string release, string architecture = "amd64")
        => machine.SetupGet(m => m.Facts).Returns(new SystemFacts { Architecture = architecture, Distribution = distribution, Lineage = lineage, Release = release, Kernel = "7.0.0-31-generic" });

    private Compatibility Compatibility()
        => new(machine.Object, new ScriptSystems());

    [Fact]
    public void Require_AMatchingBundle_Passes()
        => Compatibility().Require(manifest);

    [Theory]
    [InlineData(2, 1, 10, "does not support")]
    [InlineData(1, 2, 10, "does not support")]
    [InlineData(1, 0, 10, "does not support")]
    [InlineData(1, 1, 99, "needs .NET 99")]
    public void Require_ABundleThisBundlerCannotRun_IsRefused(int format, int protocol, int runtime, string reason)
    {
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Compatibility().Require(manifest with { Format = format, Protocol = protocol, Runtime = runtime }));

        Assert.Contains(reason, error.Message);
    }

    [Theory]
    [InlineData("ubuntu", "26.04", "amd64", "needs ubuntu 24.04 and this computer runs 26.04")]
    [InlineData("debian", "12", "amd64", "needs ubuntu and this computer runs debian")]
    [InlineData("ubuntu", "24.04", "arm64", "needs amd64")]
    public void Require_AnotherSystem_IsRefusedWithTheReason(string distribution, string release, string architecture, string reason)
    {
        Computer(distribution, distribution == "ubuntu" ? ["ubuntu", "debian"] : [distribution], release, architecture);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Compatibility().Require(manifest));

        Assert.Contains("cannot be installed on this computer", error.Message);
        Assert.Contains(reason, error.Message);
    }

    [Fact]
    public void Mismatch_ABundleForTheFamilyFitsEveryDebianBasedComputer()
    {
        Computer("linuxmint", ["linuxmint", "ubuntu", "debian"], "22");

        Assert.Null(Compatibility().Mismatch(new() { Distribution = "debian", Architecture = "amd64" }));
        Assert.Null(Compatibility().Mismatch(new() { Distribution = "ubuntu", Architecture = "amd64" }));
        Assert.NotNull(Compatibility().Mismatch(new() { Distribution = "fedora", Architecture = "amd64" }));
    }

    [Fact]
    public void Specificity_UsesWhereTheComputersLineageMeetsTheBundle()
    {
        Computer("ubuntu", ["ubuntu", "debian"], "24.04.5");

        Assert.True(Compatibility().Specificity(new() { Distribution = "ubuntu", Architecture = "amd64" }) > Compatibility().Specificity(new() { Distribution = "debian", Architecture = "amd64" }));
    }
}
