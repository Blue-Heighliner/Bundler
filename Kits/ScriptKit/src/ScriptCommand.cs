namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// A program a script runs.
/// </summary>
public sealed record ScriptCommand
{
    /// <summary>Gets the program.</summary>
    public required string FileName { get; init; }

    /// <summary>Gets the arguments, one per entry.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>Gets the folder to run in, or <see langword="null" /> for the current one.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>Gets environment variables to add.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();

    /// <summary>Gets a value indicating whether each line the program writes is passed on to the log as it comes.</summary>
    public bool Stream { get; init; }

    /// <summary>Gets a value indicating whether an exit code other than zero is an error.</summary>
    public bool Check { get; init; } = true;

    /// <summary>Gets the text written to the standard input of the program, or <see langword="null" /> for none.</summary>
    public string? Input { get; init; }
}
