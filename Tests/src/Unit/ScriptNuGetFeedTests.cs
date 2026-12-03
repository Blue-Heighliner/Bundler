namespace BlueHeighliner.Bundler.Tests;

public sealed class ScriptNuGetFeedTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly Mock<IScriptUsers> users = new();
    private readonly BlueHeighliner.Bundler.ScriptKit.NuGetFeed feed;

    public ScriptNuGetFeedTests()
    {
        feed = new(users.Object, directory.Combine("feed"));
    }

    public void Dispose()
        => directory.Dispose();

    private Task Remove(ScriptRecords state)
    {
        feed.Remove(state);
        return Task.CompletedTask;
    }

    private string Source(string name, params string[] packages)
    {
        foreach (string package in packages)
        {
            directory.Write($"{name}/{package}/{package.Split('/')[0]}.nupkg", "x");
        }

        return directory.Combine(name);
    }

    private ScriptRecords State(string bundle)
        => new(directory.Combine("state", bundle));

    [Fact]
    public void Add_RecordsNewVersionsAsAddedAndExistingOnesAsShared()
    {
        ScriptRecords first = State("xunit");
        ScriptRecords second = State("avalonia");

        feed.Add(Source("a", "moq/4.0", "common/1.0"), first);
        (int added, int total) = feed.Add(Source("b", "common/1.0", "avalonia/12.0"), second);

        Assert.Equal((1, 2), (added, total));
        Assert.Equal(["common/1.0", "moq/4.0"], first.Lines("nuget-added").Order());
        Assert.Equal(["avalonia/12.0"], second.Lines("nuget-added"));
        Assert.Equal(["common/1.0"], second.Lines("nuget-shared"));
    }

    [Fact]
    public async Task Remove_KeepsAVersionAnotherBundleSharesUntilThatBundleIsRemoved()
    {
        ScriptRecords first = State("xunit");
        ScriptRecords second = State("avalonia");
        feed.Add(Source("a", "moq/4.0", "common/1.0"), first);
        feed.Add(Source("b", "common/1.0", "avalonia/12.0"), second);

        await Remove(first);

        Assert.False(Directory.Exists(directory.Combine("feed", "moq")));
        Assert.True(Directory.Exists(directory.Combine("feed", "common", "1.0")));
        Assert.Equal(["avalonia/12.0", "common/1.0"], second.Lines("nuget-added").Order());
        Assert.Empty(second.Lines("nuget-shared"));

        await Remove(second);

        Assert.False(Directory.Exists(directory.Combine("feed", "common")));
        Assert.False(Directory.Exists(directory.Combine("feed", "avalonia")));
    }

    [Fact]
    public async Task Remove_VersionSharedByTwoOthers_PassesThroughBoth()
    {
        ScriptRecords a = State("a");
        ScriptRecords b = State("b");
        ScriptRecords c = State("c");
        feed.Add(Source("sa", "common/1.0"), a);
        feed.Add(Source("sb", "common/1.0"), b);
        feed.Add(Source("sc", "common/1.0"), c);

        await Remove(a);
        await Remove(b);
        Assert.True(Directory.Exists(directory.Combine("feed", "common", "1.0")));

        await Remove(c);
        Assert.False(Directory.Exists(directory.Combine("feed", "common")));
    }

    [Fact]
    public async Task InstallTemplate_InstallsFromACopyTheUserCanReadAndRemovesIt()
    {
        string nupkg = directory.Write("state/pack.1.0.nupkg", "pack");
        string? seen = null;
        bool readable = false;
        users.Setup(u => u.RunAs("alice", "dotnet", It.IsAny<IReadOnlyList<string>>(), false, It.IsAny<CancellationToken>())).ReturnsAsync(
            (string _, string _, IReadOnlyList<string> arguments, bool _, CancellationToken _) =>
            {
                seen = arguments[2];
                readable = File.Exists(seen) && File.GetUnixFileMode(seen).HasFlag(UnixFileMode.OtherRead) && File.GetUnixFileMode(Path.GetDirectoryName(seen)!).HasFlag(UnixFileMode.OtherExecute);
                return new ScriptCommandResult(0, string.Empty, string.Empty);
            });

        bool installed = await feed.InstallTemplate("alice", nupkg);

        Assert.True(installed);
        Assert.NotEqual(nupkg, seen);
        Assert.True(readable);
        Assert.EndsWith("pack.1.0.nupkg", seen);
        Assert.False(File.Exists(seen));
    }
}
