namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// The entry point an install script calls.
/// </summary>
public static class ScriptHost
{
    /// <summary>
    /// Runs an install script for the command line Bundler passed.
    /// </summary>
    /// <param name="arguments">The command line of the script.</param>
    /// <param name="script">The script.</param>
    /// <returns>The exit code.</returns>
    public static Task<int> Run(IReadOnlyList<string> arguments, IInstallScript script)
        => new ScriptSession(new ScriptOutput(Console.Out)).Run(arguments, script);
}
