namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// How a program ended and what it wrote.
/// </summary>
/// <param name="ExitCode">The exit code.</param>
/// <param name="Output">Its standard output.</param>
/// <param name="Error">Its standard error.</param>
public sealed record ScriptCommandResult(int ExitCode, string Output, string Error)
{
    /// <summary>Gets a value indicating whether the exit code is zero.</summary>
    public bool Success => ExitCode == 0;
}
