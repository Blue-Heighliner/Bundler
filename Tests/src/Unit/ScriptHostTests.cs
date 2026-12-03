namespace BlueHeighliner.Bundler.Tests;

public sealed class ScriptHostTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly Mock<IProcessRunner> runner = new();
    private readonly Mock<IMachine> machine = new();
    private readonly Mock<ILog> log = new();
    private readonly ScriptRunner scripts;
    private string[] lines = [];
    private int exitCode;
    private ProcessCommand? command;

    public ScriptHostTests()
    {
        machine.SetupGet(m => m.SelfCommand).Returns(["/app/Bundler"]);
        runner.Setup(r => r.Run(It.IsAny<ProcessCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync((ProcessCommand given, CancellationToken _) =>
        {
            command = given;
            foreach (string line in lines)
            {
                given.OnLine!(line);
            }

            return new ProcessResult(exitCode, string.Empty, string.Empty);
        });
        scripts = new(runner.Object, machine.Object, log.Object);
    }

    public void Dispose()
        => directory.Dispose();

    [Fact]
    public async Task RunScript_StartsBundlerInScriptModeAndPassesItsMessagesOn()
    {
        lines =
        [
            "{\"type\":\"log\",\"level\":\"step\",\"message\":\"Working\"}",
            "{\"type\":\"log\",\"level\":\"warning\",\"message\":\"Careful\"}",
            "plain output",
            "{not json",
            "{\"type\":\"component\",\"name\":\"tool\",\"version\":\"1.0\"}",
            "{\"type\":\"info\",\"protocol\":1}",
            "{\"type\":\"result\",\"success\":true,\"message\":null}",
        ];

        ScriptOutcome outcome = await scripts.RunScript("/b/install.dll", ["info"]);

        Assert.Equal("/app/Bundler", command!.FileName);
        Assert.Equal(["run-script", "/b/install.dll", "info"], command.Arguments);
        Assert.Equal("1.0", outcome.Components["tool"]);
        Assert.Equal(1, outcome.Protocol);
        log.Verify(l => l.Write(LogLevel.Step, "Working"), Times.Once);
        log.Verify(l => l.Write(LogLevel.Warning, "Careful"), Times.Once);
        log.Verify(l => l.Write(LogLevel.Info, "plain output"), Times.Once);
        log.Verify(l => l.Write(LogLevel.Info, "{not json"), Times.Once);
    }

    [Theory]
    [InlineData("{\"type\":\"result\",\"success\":false,\"message\":\"apt said no\"}", 1, "apt said no")]
    [InlineData("{\"type\":\"log\",\"message\":\"half way\"}", 0, "without a result")]
    [InlineData("{\"type\":\"result\",\"success\":true}", 3, "with an error")]
    public async Task Run_AnythingButASuccessfulResultAndExit_Fails(string line, int exit, string reason)
    {
        lines = [line];
        exitCode = exit;

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => scripts.Run(new() { FileName = "x" }));

        Assert.Contains(reason, error.Message);
    }

    [Fact]
    public void ScriptMode_AFileThatIsNotAScript_AnswersWithAFailedResult()
    {
        StringWriter output = new();

        Assert.Equal(1, new ScriptMode(output).Run([directory.Write("install.dll", "not a dll")]));

        Assert.Contains("\"success\":false", output.ToString());
    }

    [Fact]
    public void ScriptMode_WithoutAScript_AnswersWithAFailedResult()
    {
        StringWriter output = new();

        Assert.Equal(1, new ScriptMode(output).Run([]));

        Assert.Contains("run-script needs the script", output.ToString());
    }
}
