namespace BlueHeighliner.Bundler.Tests;

public sealed class InstallDecisionsTests
{
    private readonly Mock<IScriptOutput> output = new();
    private readonly InstallDecisions decisions;

    public InstallDecisionsTests()
        => decisions = new(new ToolVersions(), output.Object);

    [Theory]
    [InlineData(null, "2.0", true, "not on this computer")]
    [InlineData("", "2.0", true, "not on this computer")]
    [InlineData("1.0", "2.0", true, "replacing 1.0 with the newer 2.0")]
    [InlineData("2.0", "2.0", false, "already installed, skipped")]
    [InlineData("3.0", "2.0", false, "newer than the 2.0 in the bundle, kept")]
    public void Install_DecidesAndLogs(string? have, string bundle, bool installs, string logged)
    {
        Assert.Equal(installs, decisions.Install("git", have, bundle));

        output.Verify(o => o.Info(It.Is<string>(text => text.Contains(logged))), Times.Once);
    }

    [Theory]
    [InlineData("opencode 2.3.2", "2.3.2")]
    [InlineData("v26.13.1\n", "26.13.1")]
    [InlineData("nothing here", null)]
    public void VersionIn_FindsTheVersionInTheOutputOfAProgram(string text, string? expected)
        => Assert.Equal(expected, decisions.VersionIn(text));
}
