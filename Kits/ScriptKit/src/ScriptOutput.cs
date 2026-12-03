namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// Sends messages to Bundler: one JSON object per line on standard output. This is the whole protocol a script speaks, so Bundler and
/// a script share no code.
/// </summary>
public interface IScriptOutput
{
    /// <summary>Sends a headline for the next stretch of work.</summary>
    /// <param name="message">The headline.</param>
    void Step(string message);

    /// <summary>Sends an ordinary log line.</summary>
    /// <param name="message">The line.</param>
    void Info(string message);

    /// <summary>Sends a warning.</summary>
    /// <param name="message">The warning.</param>
    void Warn(string message);

    /// <summary>Reports a component a build put into the bundle.</summary>
    /// <param name="name">The component.</param>
    /// <param name="version">Its version.</param>
    void Component(string name, string version);

    /// <summary>Answers which protocol version the script speaks.</summary>
    /// <param name="protocol">The version.</param>
    void Protocol(int protocol);

    /// <summary>Sends the last message: whether the work succeeded.</summary>
    /// <param name="success">Whether it succeeded.</param>
    /// <param name="message">Why it failed.</param>
    void Result(bool success, string? message = null);
}

/// <inheritdoc />
internal sealed class ScriptOutput(TextWriter writer) : IScriptOutput
{
    private readonly Lock gate = new();

    /// <inheritdoc />
    public void Step(string message)
        => Log("step", message);

    /// <inheritdoc />
    public void Info(string message)
        => Log("info", message);

    /// <inheritdoc />
    public void Warn(string message)
        => Log("warning", message);

    /// <inheritdoc />
    public void Component(string name, string version)
        => Send(new() { ["type"] = "component", ["name"] = name, ["version"] = version });

    /// <inheritdoc />
    public void Protocol(int protocol)
        => Send(new() { ["type"] = "info", ["protocol"] = protocol });

    /// <inheritdoc />
    public void Result(bool success, string? message = null)
        => Send(new() { ["type"] = "result", ["success"] = success, ["message"] = message });

    private void Log(string level, string message)
        => Send(new() { ["type"] = "log", ["level"] = level, ["message"] = message });

    private void Send(JsonObject message)
    {
        lock (gate)
        {
            writer.WriteLine(message.ToJsonString());
            writer.Flush();
        }
    }
}
