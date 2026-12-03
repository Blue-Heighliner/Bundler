namespace BlueHeighliner.Bundler;

/// <summary>
/// What a script reported by the time it ended successfully.
/// </summary>
internal sealed record ScriptOutcome
{
    /// <summary>Gets the components a build reported, by name.</summary>
    public IReadOnlyDictionary<string, string> Components { get; init; } = new Dictionary<string, string>();

    /// <summary>Gets the protocol version an <c>info</c> run answered.</summary>
    public int? Protocol { get; init; }
}
