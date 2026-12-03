namespace BlueHeighliner.Bundler;

/// <summary>
/// A bundle that an older Bundler build installed before all bundles became recipes: it can only be uninstalled, with the script that
/// install recorded.
/// </summary>
/// <param name="name">The name the old build gave it, such as <c>gimp</c>.</param>
internal sealed class LegacyBundle(string name) : IBundle
{
    private readonly Dictionary<string, string[]> requirements = new()
    {
        ["auto-remote"] = ["git", "dotnet", "ollama", "gemma", "open-code"],
        ["chroma-db"] = ["ollama"],
        ["gemma"] = ["ollama"],
        ["godot"] = ["dotnet"],
        ["open-code"] = ["git"],
        ["vs-code"] = ["git", "dotnet", "ollama"],
        ["xunit"] = ["dotnet"],
        ["avalonia"] = ["dotnet"],
        ["protobuf"] = ["dotnet"],
        ["sqlite"] = ["dotnet"],
    };

    /// <inheritdoc />
    public string Name { get; } = name;

    /// <inheritdoc />
    public string Description => "Installed by an older build of Bundler; it can only be uninstalled.";

    /// <inheritdoc />
    public string Target => "an older Bundler";

    /// <inheritdoc />
    public int Order => 1000;

    /// <inheritdoc />
    public IReadOnlyList<string> Requires => requirements.GetValueOrDefault(Name, []);
}
