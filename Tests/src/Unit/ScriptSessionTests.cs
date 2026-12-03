namespace BlueHeighliner.Bundler.Tests;

public sealed class ScriptSessionTests
{
    private readonly StringWriter written = new();
    private readonly Mock<IInstallScript> script = new();
    private readonly ScriptSession session;

    public ScriptSessionTests()
        => session = new(new ScriptOutput(written));

    private List<JsonNode> Messages
        => [.. written.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonNode.Parse(line)!)];

    [Fact]
    public async Task Info_AnswersTheProtocolAndRunsNothing()
    {
        Assert.Equal(0, await session.Run(["info"], script.Object));

        Assert.Equal(1, Messages[0]["protocol"]!.GetValue<int>());
        Assert.True(Messages[^1]["success"]!.GetValue<bool>());
        script.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Install_PassesThePayloadRecordsAndUsers()
    {
        ScriptContext? context = null;
        script.Setup(s => s.Install(It.IsAny<ScriptContext>(), It.IsAny<CancellationToken>())).Callback<ScriptContext, CancellationToken>((given, _) => context = given).Returns(Task.CompletedTask);

        Assert.Equal(0, await session.Run(["install", "--records", "/r/tool@t", "--payload", "/p", "--user", "alice", "--user", "bob"], script.Object));

        Assert.Equal("/p", context!.Payload);
        Assert.Equal("/r/tool@t", context.Records.Directory);
        Assert.Equal(["alice", "bob"], context.Users);
    }

    [Fact]
    public async Task Uninstall_HasNoPayload()
    {
        ScriptContext? context = null;
        script.Setup(s => s.Uninstall(It.IsAny<ScriptContext>(), It.IsAny<CancellationToken>())).Callback<ScriptContext, CancellationToken>((given, _) => context = given).Returns(Task.CompletedTask);

        Assert.Equal(0, await session.Run(["uninstall", "--records", "/r"], script.Object));

        Assert.Null(context!.Payload);
    }

    [Theory]
    [InlineData("dance --records /r", "does not know the action")]
    [InlineData("install", "--records is missing")]
    [InlineData("install --records", "needs a value")]
    [InlineData("install --records /r --colour red", "does not know the option")]
    public async Task BadCommandLine_EndsWithAFailedResult(string line, string reason)
    {
        Assert.Equal(1, await session.Run(line.Split(' '), script.Object));

        Assert.False(Messages[^1]["success"]!.GetValue<bool>());
        Assert.Contains(reason, Messages[^1]["message"]!.GetValue<string>());
    }

    [Fact]
    public async Task AFailingScript_EndsWithItsReason()
    {
        script.Setup(s => s.Install(It.IsAny<ScriptContext>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("apt said no"));

        Assert.Equal(1, await session.Run(["install", "--records", "/r"], script.Object));

        Assert.Equal("apt said no", Messages[^1]["message"]!.GetValue<string>());
    }

    [Fact]
    public async Task AptProgramScript_InstallsReportsAndRemovesThroughApt()
    {
        Mock<IAptPackages> apt = new();
        apt.Setup(a => a.InstalledVersion("gimp", It.IsAny<CancellationToken>())).ReturnsAsync("2.10");
        ScriptContext context = new() { Payload = "/p", Records = Mock.Of<IScriptRecords>(), Users = [], Output = Mock.Of<IScriptOutput>(), Commands = Mock.Of<ICommandRunner>(), Apt = apt.Object, Decisions = Mock.Of<IInstallDecisions>(), Tools = Mock.Of<IToolSetup>(), Systemd = Mock.Of<BlueHeighliner.Bundler.ScriptKit.ISystemd>(), Accounts = Mock.Of<ISystemAccounts>(), Files = Mock.Of<IScriptFiles>(), Home = Mock.Of<IScriptUsers>(), Json = Mock.Of<IScriptJson>(), Models = Mock.Of<IOllamaModels>(), Feed = Mock.Of<BlueHeighliner.Bundler.ScriptKit.INuGetFeed>() };
        AptProgramScript program = new(["gimp"]);

        await program.Install(context);
        await program.Uninstall(context);

        apt.Verify(a => a.InstallRecorded(Path.Combine("/p", "debs"), context.Records, It.IsAny<CancellationToken>()), Times.Once);
        apt.Verify(a => a.RemoveAdded(context.Records, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AptProgramScript_AProgramMissingAfterTheInstall_Fails()
    {
        ScriptContext context = new() { Payload = "/p", Records = Mock.Of<IScriptRecords>(), Users = [], Output = Mock.Of<IScriptOutput>(), Commands = Mock.Of<ICommandRunner>(), Apt = Mock.Of<IAptPackages>(), Decisions = Mock.Of<IInstallDecisions>(), Tools = Mock.Of<IToolSetup>(), Systemd = Mock.Of<BlueHeighliner.Bundler.ScriptKit.ISystemd>(), Accounts = Mock.Of<ISystemAccounts>(), Files = Mock.Of<IScriptFiles>(), Home = Mock.Of<IScriptUsers>(), Json = Mock.Of<IScriptJson>(), Models = Mock.Of<IOllamaModels>(), Feed = Mock.Of<BlueHeighliner.Bundler.ScriptKit.INuGetFeed>() };

        await Assert.ThrowsAsync<InvalidOperationException>(() => new AptProgramScript(["gimp"]).Install(context));
    }
}
