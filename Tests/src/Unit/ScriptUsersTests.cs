namespace BlueHeighliner.Bundler.Tests;

public sealed class ScriptUsersTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly Mock<ICommandRunner> runner = new();
    private readonly Mock<IScriptJson> json = new();
    private readonly List<ScriptCommand> commands = [];
    private readonly ScriptUsers users;

    public ScriptUsersTests()
    {
        directory.Write("passwd", "root:x:0:0:root:/root:/bin/bash\nana:x:1000:1000:Ana:/home/ana:/bin/bash\n");
        runner.Setup(r => r.Run(It.IsAny<ScriptCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync((ScriptCommand command, CancellationToken _) =>
        {
            commands.Add(command);
            return new ScriptCommandResult(0, string.Empty, string.Empty);
        });
        users = new(runner.Object, json.Object, directory.Combine("passwd"));
    }

    public void Dispose()
        => directory.Dispose();

    [Fact]
    public void Home_IsTheFieldOfThePasswdFile_AndAnUnknownUserThrows()
    {
        Assert.Equal("/home/ana", users.Home("ana"));
        Assert.Throws<InvalidOperationException>(() => users.Home("bob"));
    }

    [Fact]
    public async Task MakeDirectory_CreatesEveryMissingFolderOwnedByTheUser()
    {
        string folder = directory.Combine("home", "a", "b");

        await users.MakeDirectory("ana", folder);

        Assert.True(Directory.Exists(folder));
        Assert.Equal(3, commands.Count(command => command.FileName == "chown"));
        Assert.Contains(commands, command => command.Arguments.SequenceEqual(["-h", "ana:", folder]));
    }

    [Fact]
    public async Task Own_OnlyTakesPathsThatExist()
    {
        string file = directory.Write("f", "x");

        await users.Own("ana", [file, directory.Combine("missing")]);

        Assert.Equal(["-h", "ana:", file], Assert.Single(commands).Arguments);
    }

    [Fact]
    public async Task Write_CreatesTheFoldersAndTheFileForTheUser()
    {
        string file = directory.Combine("home", "x", "f.txt");

        await users.Write("ana", file, "text");

        Assert.Equal("text", File.ReadAllText(file));
        Assert.Contains(commands, command => command.Arguments.SequenceEqual(["-h", "ana:", file]));
    }

    [Fact]
    public async Task SetJson_ChangesTheFileThroughTheJsonHelper_AndHandsItOver()
    {
        string file = directory.Combine("home", "s.json");
        JsonObject updates = new() { ["a"] = 1 };

        await users.SetJson("ana", file, updates, "mine");

        json.Verify(j => j.Set(file, updates, "mine"), Times.Once);
    }

    [Fact]
    public async Task UnsetJson_HandsTheFileOverOnlyWhenItChanged()
    {
        string file = directory.Write("s.json", "{}");
        JsonObject expected = new() { ["a"] = 1 };
        json.Setup(j => j.Unset(file, expected)).Returns(false);
        await users.UnsetJson("ana", file, expected);
        Assert.Empty(commands);

        json.Setup(j => j.Unset(file, expected)).Returns(true);
        await users.UnsetJson("ana", file, expected);

        Assert.Single(commands, command => command.FileName == "chown");
    }

    [Fact]
    public async Task RunAs_RunsTheProgramAsTheUserInTheirHome()
    {
        await users.RunAs("ana", "dotnet", ["--info"]);

        ScriptCommand command = Assert.Single(commands);
        Assert.Equal("runuser", command.FileName);
        Assert.Equal(["-u", "ana", "--", "env", "HOME=/home/ana", "DOTNET_CLI_TELEMETRY_OPTOUT=1", "DOTNET_NOLOGO=1", "dotnet", "--info"], command.Arguments);
        Assert.Equal("/", command.WorkingDirectory);
    }
}
