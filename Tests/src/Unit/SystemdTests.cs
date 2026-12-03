namespace BlueHeighliner.Bundler.Tests;

public sealed class SystemdTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly Mock<ICommandRunner> runner = new();
    private readonly List<ScriptCommand> commands = [];
    private readonly BlueHeighliner.Bundler.ScriptKit.Systemd systemd;

    public SystemdTests()
    {
        runner.Setup(r => r.Run(It.IsAny<ScriptCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync((ScriptCommand command, CancellationToken _) =>
        {
            commands.Add(command);
            return new ScriptCommandResult(0, string.Empty, string.Empty);
        });
        systemd = new(runner.Object, directory.Combine("run"));
    }

    public void Dispose()
        => directory.Dispose();

    [Fact]
    public async Task WithoutSystemd_NothingRuns()
    {
        Assert.False(systemd.IsRunning);

        await systemd.Reload();
        await systemd.Control("restart", "ollama");

        Assert.Empty(commands);
    }

    [Fact]
    public async Task WithSystemd_ReloadAndControlRunSystemctl()
    {
        Directory.CreateDirectory(directory.Combine("run"));

        await systemd.Reload();
        await systemd.Control("disable --now", "ollama");

        Assert.Equal(["daemon-reload"], commands[0].Arguments);
        Assert.Equal(["disable", "--now", "ollama"], commands[1].Arguments);
        Assert.All(commands, command => Assert.False(command.Check));
    }
}
