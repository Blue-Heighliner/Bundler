namespace BlueHeighliner.Bundler;

/// <summary>
/// Runs a program that speaks the script protocol, one JSON message per line, and passes what it says to the log.
/// </summary>
internal interface IScriptRunner
{
    /// <summary>
    /// Runs a program to its end. It has succeeded only when it sent a successful result message and exited with zero.
    /// </summary>
    /// <param name="command">The program; how its output is read is set here.</param>
    /// <param name="cancellation">Kills the program and everything it started when cancelled.</param>
    /// <returns>What it reported.</returns>
    /// <exception cref="InvalidOperationException">It failed, or ended without a result.</exception>
    Task<ScriptOutcome> Run(ProcessCommand command, CancellationToken cancellation = default);

    /// <summary>
    /// Runs a compiled install script in a second copy of Bundler, which loads it into the .NET runtime Bundler carries.
    /// </summary>
    /// <param name="script">The script's DLL, with the DLLs it needs next to it.</param>
    /// <param name="arguments">The verb and options.</param>
    /// <param name="cancellation">Stops the script when cancelled.</param>
    /// <returns>What it reported.</returns>
    /// <exception cref="InvalidOperationException">It failed, or ended without a result.</exception>
    Task<ScriptOutcome> RunScript(string script, IReadOnlyList<string> arguments, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class ScriptRunner(IProcessRunner runner, IMachine machine, ILog log) : IScriptRunner
{
    /// <inheritdoc />
    public Task<ScriptOutcome> RunScript(string script, IReadOnlyList<string> arguments, CancellationToken cancellation = default)
        => Run(new() { FileName = machine.SelfCommand[0], Arguments = [.. machine.SelfCommand.Skip(1), "run-script", script, .. arguments] }, cancellation);

    /// <inheritdoc />
    public async Task<ScriptOutcome> Run(ProcessCommand command, CancellationToken cancellation = default)
    {
        Dictionary<string, string> components = [];
        int? protocol = null;
        bool? success = null;
        string? failure = null;
        Lock gate = new();
        void Read(string line)
        {
            lock (gate)
            {
                if (Message(line) is not JsonObject message)
                {
                    if (line.Length > 0)
                    {
                        log.Info(line);
                    }

                    return;
                }

                switch (Text(message, "type"))
                {
                    case "log":
                        log.Write(Text(message, "level") switch { "step" => LogLevel.Step, "warning" => LogLevel.Warning, "error" => LogLevel.Error, _ => LogLevel.Info }, Text(message, "message") ?? string.Empty);
                        break;
                    case "component" when Text(message, "name") is string name && Text(message, "version") is string version:
                        components[name] = version;
                        break;
                    case "info" when message["protocol"] is JsonValue value && value.TryGetValue(out int number):
                        protocol = number;
                        break;
                    case "result" when message["success"] is JsonValue value && value.TryGetValue(out bool ok):
                        success = ok;
                        failure = Text(message, "message");
                        break;
                    default:
                        log.Info(line);
                        break;
                }
            }
        }

        ProcessResult result = await runner.Run(command with { OnLine = Read, Check = false }, cancellation);
        if (success is false)
        {
            throw new InvalidOperationException(failure ?? "the script failed without saying why");
        }

        if (success is null || !result.Success)
        {
            throw new InvalidOperationException($"the script ended {(success is null ? "without a result" : "with an error")} (exit code {result.ExitCode})");
        }

        return new() { Components = components, Protocol = protocol };
    }

    private JsonObject? Message(string line)
    {
        if (!line.StartsWith('{'))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(line) is JsonObject message && Text(message, "type") is not null ? message : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private string? Text(JsonObject message, string name)
        => message[name] is JsonValue value && value.TryGetValue(out string? text) ? text : null;
}
