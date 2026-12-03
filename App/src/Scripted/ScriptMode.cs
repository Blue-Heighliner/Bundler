namespace BlueHeighliner.Bundler;

/// <summary>
/// What Bundler does when it is started as <c>run-script SCRIPT.dll ...</c>: it is only the host of one compiled install script, with
/// none of the app set up and no elevation of its own (it has the rights of whoever started it).
/// </summary>
internal interface IScriptMode
{
    /// <summary>
    /// Loads a script and calls its entry point.
    /// </summary>
    /// <param name="arguments">The script's DLL and then the script's own command line.</param>
    /// <returns>The exit code of the script.</returns>
    int Run(IReadOnlyList<string> arguments);
}

/// <inheritdoc />
internal sealed class ScriptMode(TextWriter output) : IScriptMode
{
    /// <inheritdoc />
    public int Run(IReadOnlyList<string> arguments)
    {
        try
        {
            if (arguments.Count == 0)
            {
                throw new ArgumentException("run-script needs the script to run");
            }

            System.Reflection.Assembly script = System.Reflection.Assembly.LoadFrom(Path.GetFullPath(arguments[0]));
            System.Reflection.MethodInfo entry = script.EntryPoint ?? throw new InvalidOperationException($"{arguments[0]} has no entry point");
            object? result = entry.Invoke(null, entry.GetParameters().Length == 0 ? null : [arguments.Skip(1).ToArray()]);
            return result is int code ? code : Environment.ExitCode;
        }
        catch (Exception exception)
        {
            Exception cause = (exception as System.Reflection.TargetInvocationException)?.InnerException ?? exception;
            output.WriteLine(new JsonObject { ["type"] = "result", ["success"] = false, ["message"] = $"the script could not run: {cause.Message}" }.ToJsonString());
            output.Flush();
            return 1;
        }
    }
}
