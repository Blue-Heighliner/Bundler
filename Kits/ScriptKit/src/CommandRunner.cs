namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// Runs programs.
/// </summary>
public interface ICommandRunner
{
    /// <summary>
    /// Runs a program and waits for it to end. Its output never reaches the script's standard output directly, which carries only
    /// protocol messages.
    /// </summary>
    /// <param name="command">The program.</param>
    /// <param name="cancellation">Kills the program and everything it started when cancelled.</param>
    /// <returns>How it ended.</returns>
    /// <exception cref="InvalidOperationException">It could not start, or it failed and the command asks for a check.</exception>
    Task<ScriptCommandResult> Run(ScriptCommand command, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class CommandRunner(IScriptOutput output) : ICommandRunner
{
    /// <inheritdoc />
    public async Task<ScriptCommandResult> Run(ScriptCommand command, CancellationToken cancellation = default)
    {
        ProcessStartInfo info = new(command.FileName)
        {
            UseShellExecute = false,
            WorkingDirectory = command.WorkingDirectory ?? string.Empty,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in command.Arguments)
        {
            info.ArgumentList.Add(argument);
        }

        foreach ((string name, string value) in command.Environment)
        {
            info.Environment[name] = value;
        }

        using Process process = new() { StartInfo = info };
        try
        {
            process.Start();
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return command.Check ? throw new InvalidOperationException($"could not start {command.FileName}: {exception.Message}", exception) : new(127, string.Empty, exception.Message);
        }

        if (command.Input is not null)
        {
            await process.StandardInput.WriteAsync(command.Input);
        }

        process.StandardInput.Close();
        await using CancellationTokenRegistration registration = cancellation.Register(() => process.Kill(entireProcessTree: true));
        StringBuilder written = new();
        StringBuilder errors = new();
        await Task.WhenAll(Pump(process.StandardOutput, written, command.Stream), Pump(process.StandardError, errors, command.Stream));
        await process.WaitForExitAsync(CancellationToken.None);
        cancellation.ThrowIfCancellationRequested();

        ScriptCommandResult result = new(process.ExitCode, written.ToString(), errors.ToString());
        return command.Check && !result.Success
            ? throw new InvalidOperationException($"{command.FileName} {string.Join(' ', command.Arguments)} failed with exit code {result.ExitCode}: {(string.IsNullOrWhiteSpace(result.Error) ? result.Output : result.Error).Trim()}")
            : result;
    }

    private async Task Pump(StreamReader reader, StringBuilder target, bool stream)
    {
        while (await reader.ReadLineAsync() is string line)
        {
            target.Append(line).Append('\n');
            if (stream && line.Length > 0)
            {
                output.Info(line);
            }
        }
    }
}
