namespace BlueHeighliner.Bundler.Tests;

public sealed class DebianVersionsTests
{
    [Theory]
    [InlineData("1.0", "1.0", 0)]
    [InlineData("1:0.4", "2.0", 1)]
    [InlineData("2.10.36-3ubuntu0.24.04.1", "2.10.36-3", 1)]
    [InlineData("1.0", "1.0~rc1", 1)]
    [InlineData("1.10", "1.9", 1)]
    [InlineData("1.0a", "1.0", 1)]
    [InlineData("1.0+dfsg", "1.0", 1)]
    public void Compare_OrdersLikeDpkg(string left, string right, int expected)
    {
        Assert.Equal(expected, Math.Sign(new DebianVersions().Compare(left, right)));
        Assert.Equal(-expected, Math.Sign(new DebianVersions().Compare(right, left)));
    }
}
