namespace BlueHeighliner.Bundler.Tests;

public sealed class ToolVersionsTests
{
    private readonly ToolVersions versions = new();

    [Theory]
    [InlineData("1.0.0", "1.0.0", 0)]
    [InlineData("1.0.0", "1.0.1", -1)]
    [InlineData("10.0.0", "9.9.9", 1)]
    [InlineData("3.15.2", "3.9.18", 1)]
    [InlineData("1.2", "1.2.1", -1)]
    [InlineData("007.1", "7.1", 0)]
    public void Compare_GoesNumberByNumber(string left, string right, int expected)
        => Assert.Equal(expected, Math.Sign(versions.Compare(left, right)));

    [Theory]
    [InlineData("node-v26.13.1-linux-x64.tar.xz", "26.13.1")]
    [InlineData("cpython-3.15.2+20261110-x86_64-unknown-linux-gnu-install_only.tar.gz", "3.15.2")]
    [InlineData("Python 3.12.3", "3.12.3")]
    [InlineData("no version", "")]
    public void Find_TakesTheFirstDottedVersion(string text, string expected)
        => Assert.Equal(expected, versions.Find(text));
}
