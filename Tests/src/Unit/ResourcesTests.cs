namespace BlueHeighliner.Bundler.Tests;

public sealed class ResourcesTests
{
    private readonly Resources resources = new();

    [Fact]
    public void Bytes_ReadsAFileOfTheKits()
    {
        ReadOnlyMemory<byte> project = resources.Bytes("kits/ScriptKit/ScriptKit.csproj");

        Assert.Equal("<Project"u8.ToArray(), project.Span[..8].ToArray());
    }

    [Fact]
    public void Bytes_UnknownFile_Throws()
        => Assert.Throws<FileNotFoundException>(() => resources.Bytes("nothing/here.bin"));
}
