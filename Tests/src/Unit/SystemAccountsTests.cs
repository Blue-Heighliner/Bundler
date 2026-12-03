namespace BlueHeighliner.Bundler.Tests;

public sealed class SystemAccountsTests
{
    private readonly Mock<ICommandRunner> runner = new();
    private readonly List<string> commands = [];
    private readonly HashSet<string> present = [];
    private readonly SystemAccounts accounts;

    public SystemAccountsTests()
    {
        runner.Setup(r => r.Run(It.IsAny<ScriptCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync((ScriptCommand command, CancellationToken _) =>
        {
            commands.Add($"{command.FileName} {string.Join(' ', command.Arguments)}");
            bool exists = command.FileName is "getent" or "id" && present.Contains(command.Arguments[^1]);
            return new ScriptCommandResult(command.FileName is "getent" or "id" && !exists ? 2 : 0, string.Empty, string.Empty);
        });
        accounts = new(runner.Object);
    }

    [Fact]
    public async Task EnsureUser_CreatesTheGroupAndTheUserWhenMissing()
    {
        Assert.True(await accounts.EnsureUser("ollama", "/usr/share/ollama"));

        Assert.Contains("groupadd -r ollama", commands);
        Assert.Contains("useradd -r -g ollama -d /usr/share/ollama -m -s /usr/sbin/nologin ollama", commands);
    }

    [Fact]
    public async Task EnsureUser_ExistingAccounts_AreLeftAlone()
    {
        present.Add("ollama");

        Assert.False(await accounts.EnsureUser("ollama", "/usr/share/ollama"));

        Assert.DoesNotContain(commands, command => command.StartsWith("groupadd") || command.StartsWith("useradd"));
    }

    [Fact]
    public async Task Join_OnlyAddsToGroupsThatExist()
    {
        present.Add("video");

        await accounts.Join("ollama", ["render", "video"]);

        Assert.Contains("usermod -aG video ollama", commands);
        Assert.DoesNotContain("usermod -aG render ollama", commands);
    }

    [Fact]
    public async Task Remove_RemovesTheUserAndTheGroupThatIsLeft()
    {
        present.Add("ollama");

        await accounts.Remove("ollama");

        Assert.Contains("userdel ollama", commands);
        Assert.Contains("groupdel ollama", commands);
    }
}
