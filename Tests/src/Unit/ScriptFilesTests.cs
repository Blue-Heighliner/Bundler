namespace BlueHeighliner.Bundler.Tests;

public sealed class ScriptFilesTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly ScriptFiles files = new();

    public void Dispose()
        => directory.Dispose();

    [Fact]
    public void WriteIfChanged_WritesAMissingFile_AndSkipsTheSameText()
    {
        string path = directory.Combine("a", "b.txt");

        Assert.True(files.WriteIfChanged(path, "x"));
        Assert.False(files.WriteIfChanged(path, "x"));
        Assert.True(files.WriteIfChanged(path, "y"));
        Assert.Equal("y", File.ReadAllText(path));
    }

    [Fact]
    public void Remove_DeletesAFileOrALink_AndIgnoresAMissingOne()
    {
        string file = directory.Write("f.txt", "x");
        string link = directory.Combine("l");
        File.CreateSymbolicLink(link, "/nowhere");

        files.Remove(file);
        files.Remove(link);
        files.Remove(directory.Combine("missing"));

        Assert.False(File.Exists(file));
        Assert.Null(new FileInfo(link).LinkTarget);
    }

    [Fact]
    public void RemoveTree_AndRemoveEmpty_OnlyTakeWhatTheyAreMeantTo()
    {
        directory.Write("full/a.txt", "x");
        Directory.CreateDirectory(directory.Combine("empty"));

        files.RemoveEmpty(directory.Combine("full"));
        files.RemoveEmpty(directory.Combine("empty"));
        files.RemoveTree(directory.Combine("full"));
        files.RemoveTree(directory.Combine("never"));

        Assert.False(Directory.Exists(directory.Combine("empty")));
        Assert.False(Directory.Exists(directory.Combine("full")));
    }

    [Fact]
    public void HasFiles_LooksInEveryLevel()
    {
        directory.Write("a/b/c.txt", "x");
        Directory.CreateDirectory(directory.Combine("empty", "inner"));

        Assert.True(files.HasFiles(directory.Combine("a")));
        Assert.False(files.HasFiles(directory.Combine("empty")));
        Assert.False(files.HasFiles(directory.Combine("missing")));
    }

    [Fact]
    public void FindExecutable_SearchesThePath()
    {
        Assert.NotNull(files.FindExecutable("sh"));
        Assert.Null(files.FindExecutable("no-such-program-anywhere"));
    }

    [Fact]
    public void SetBlock_ReplacesTheBlockOfTheSameTag_AndRemoveBlockLeavesTheRest()
    {
        string path = directory.Write("env", "A=1\n");

        files.SetBlock(path, "dotnet", ["X=1"]);
        files.SetBlock(path, "other", ["Y=2"]);
        files.SetBlock(path, "dotnet", ["X=2"]);

        Assert.Equal(["A=1", "# bundler other begin", "Y=2", "# bundler other end", "# bundler dotnet begin", "X=2", "# bundler dotnet end"], File.ReadAllLines(path));

        files.RemoveBlock(path, "dotnet");

        Assert.Equal(["A=1", "# bundler other begin", "Y=2", "# bundler other end"], File.ReadAllLines(path));
    }

    [Fact]
    public void RemoveBlock_WithoutAFile_DoesNothing()
        => files.RemoveBlock(directory.Combine("missing"), "x");

    [Fact]
    public void RemovePath_TakesAFileALinkOrAWholeFolder()
    {
        string file = directory.Write("a.txt", "x");
        directory.Write("tree/b/c.txt", "x");
        string link = directory.Combine("l");
        File.CreateSymbolicLink(link, directory.Combine("tree"));

        files.RemovePath(file);
        files.RemovePath(link);
        files.RemovePath(directory.Combine("tree"));
        files.RemovePath(directory.Combine("missing"));

        Assert.False(File.Exists(file));
        Assert.Null(new FileInfo(link).LinkTarget);
        Assert.False(Directory.Exists(directory.Combine("tree")));
    }

    [Fact]
    public void RemoveEmptyParents_StopsAtTheFolderGivenAndAtTheFirstOneThatIsNotEmpty()
    {
        Directory.CreateDirectory(directory.Combine("root", "a", "b"));
        directory.Write("root/a/keep.txt", "x");

        files.RemoveEmptyParents(directory.Combine("root", "a", "b", "c"), directory.Combine("root"));

        Assert.False(Directory.Exists(directory.Combine("root", "a", "b")));
        Assert.True(Directory.Exists(directory.Combine("root", "a")));

        File.Delete(directory.Combine("root", "a", "keep.txt"));
        files.RemoveEmptyParents(directory.Combine("root", "a", "b"), directory.Combine("root"));

        Assert.False(Directory.Exists(directory.Combine("root", "a")));
        Assert.True(Directory.Exists(directory.Combine("root")));
    }

    [Fact]
    public void RemoveLink_OnlyTakesALinkToTheTargetOrIntoIt()
    {
        File.CreateSymbolicLink(directory.Combine("exact"), "/opt/x/dotnet");
        File.CreateSymbolicLink(directory.Combine("inside"), "/opt/x/bin/tool");
        File.CreateSymbolicLink(directory.Combine("other"), "/opt/xy/tool");
        directory.Write("plain", "x");

        foreach (string name in new[] { "exact", "inside", "other", "plain" })
        {
            files.RemoveLink(directory.Combine(name), name == "exact" ? "/opt/x/dotnet" : "/opt/x");
        }

        Assert.Null(new FileInfo(directory.Combine("exact")).LinkTarget);
        Assert.Null(new FileInfo(directory.Combine("inside")).LinkTarget);
        Assert.NotNull(new FileInfo(directory.Combine("other")).LinkTarget);
        Assert.True(File.Exists(directory.Combine("plain")));
    }

    [Fact]
    public void RestoreBackup_PutsTheBackupBackOnlyWhenTheFileIsTheOneTheInstallWrote()
    {
        string path = directory.Write("NuGet.Config", "<!-- bundler -->");
        directory.Write("NuGet.Config.bundler.bak", "mine");
        string other = directory.Write("Other.Config", "theirs");
        directory.Write("Other.Config.bundler.bak", "old");

        files.RestoreBackup(path, "bundler");
        files.RestoreBackup(other, "bundler");

        Assert.Equal("mine", File.ReadAllText(path));
        Assert.Equal("theirs", File.ReadAllText(other));
    }
}
