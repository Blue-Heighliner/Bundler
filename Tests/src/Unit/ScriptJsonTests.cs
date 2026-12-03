namespace BlueHeighliner.Bundler.Tests;

public sealed class ScriptJsonTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly ScriptJson json = new();

    public void Dispose()
        => directory.Dispose();

    private string Settings => directory.Combine("a", "settings.json");

    [Fact]
    public void Set_CreatesTheFileWithTheKeys()
    {
        Assert.True(json.Set(Settings, new() { ["a"] = 1 }));

        Assert.Equal(1, JsonNode.Parse(File.ReadAllText(Settings))!["a"]!.GetValue<int>());
    }

    [Fact]
    public void Set_KeepsTheOtherKeys_AndTheSameKeysAgainChangeNothing()
    {
        directory.Write("a/settings.json", "{ \"keep\": true }");

        Assert.True(json.Set(Settings, new() { ["a"] = 1 }));
        Assert.False(json.Set(Settings, new() { ["a"] = 1 }));

        JsonNode saved = JsonNode.Parse(File.ReadAllText(Settings))!;
        Assert.True(saved["keep"]!.GetValue<bool>());
        Assert.Equal(1, saved["a"]!.GetValue<int>());
    }

    [Fact]
    public void Set_AFileWithCommentsAndTrailingCommas_IsReadAndSavedWithABackup()
    {
        directory.Write("a/settings.json", "{ // mine\n \"keep\": 1, }");

        json.Set(Settings, new() { ["a"] = 1 });

        Assert.Contains("// mine", File.ReadAllText(Settings + ".bundler.bak"));
        Assert.DoesNotContain("//", File.ReadAllText(Settings));
    }

    [Fact]
    public void Set_WhenTheKeyToSkipIsThere_ChangesNothing()
    {
        directory.Write("a/settings.json", "{ \"mine\": 1 }");

        Assert.False(json.Set(Settings, new() { ["a"] = 1 }, skipWhenPresent: "mine"));

        Assert.DoesNotContain("\"a\"", File.ReadAllText(Settings));
    }

    [Fact]
    public void Set_AFileThatIsNotAnObject_Throws()
    {
        directory.Write("a/settings.json", "[1]");

        Assert.Throws<InvalidOperationException>(() => json.Set(Settings, new() { ["a"] = 1 }));
    }

    [Fact]
    public void Unset_RemovesOnlyKeysThatStillHaveTheValueThatWasSet()
    {
        directory.Write("a/settings.json", "{ \"a\": 1, \"b\": 5, \"c\": 3 }");

        Assert.True(json.Unset(Settings, new() { ["a"] = 1, ["b"] = 2 }));

        JsonNode saved = JsonNode.Parse(File.ReadAllText(Settings))!;
        Assert.Null(saved["a"]);
        Assert.Equal(5, saved["b"]!.GetValue<int>());
        Assert.Equal(3, saved["c"]!.GetValue<int>());
    }

    [Fact]
    public void Unset_RemovesTheFileWhenNothingIsLeft()
    {
        directory.Write("a/settings.json", "{ \"a\": 1 }");

        json.Unset(Settings, new() { ["a"] = 1 });

        Assert.False(File.Exists(Settings));
    }

    [Fact]
    public void Unset_MissingOrUnparsableFiles_AreLeftAlone()
    {
        Assert.False(json.Unset(Settings, new() { ["a"] = 1 }));
        directory.Write("a/settings.json", "{ nope");

        Assert.False(json.Unset(Settings, new() { ["a"] = 1 }));
        Assert.Equal("{ nope", File.ReadAllText(Settings));
    }
}
