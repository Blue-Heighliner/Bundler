namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// What a script remembers about its install, as files in the bundle's records folder, so its uninstall knows what to remove.
/// </summary>
public interface IScriptRecords
{
    /// <summary>Gets the records folder of this bundle. The records folders of all bundles sit next to each other.</summary>
    string Directory { get; }

    /// <summary>Reads the lines of a record file.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The lines that are not empty; none when there is no such file.</returns>
    IReadOnlyList<string> Lines(string name);

    /// <summary>Adds a line to a record file.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="line">The line.</param>
    void Add(string name, string line);

    /// <summary>Replaces the content of a record file.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="text">The text.</param>
    void Write(string name, string text);

    /// <summary>Reads a record file as text.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The text, or <see langword="null" /> when the file does not exist.</returns>
    string? Read(string name);

    /// <summary>Records that the install put something there, which is the condition for removing it later.</summary>
    /// <param name="key">What it put there.</param>
    void MarkOwned(string key);

    /// <summary>Tells whether the install put something there.</summary>
    /// <param name="key">What it put there.</param>
    /// <returns>Whether it did.</returns>
    bool IsOwned(string key);
}

/// <inheritdoc />
internal sealed class ScriptRecords(string directory) : IScriptRecords
{
    /// <inheritdoc />
    public string Directory { get; } = Path.GetFullPath(directory);

    /// <inheritdoc />
    public IReadOnlyList<string> Lines(string name)
        => File.Exists(Path.Combine(Directory, name)) ? File.ReadAllLines(Path.Combine(Directory, name)).Where(line => line.Length > 0).ToList() : [];

    /// <inheritdoc />
    public void Add(string name, string line)
    {
        System.IO.Directory.CreateDirectory(Directory);
        File.AppendAllText(Path.Combine(Directory, name), line + "\n");
    }

    /// <inheritdoc />
    public void Write(string name, string text)
    {
        System.IO.Directory.CreateDirectory(Directory);
        File.WriteAllText(Path.Combine(Directory, name), text);
    }

    /// <inheritdoc />
    public string? Read(string name)
        => File.Exists(Path.Combine(Directory, name)) ? File.ReadAllText(Path.Combine(Directory, name)) : null;

    /// <inheritdoc />
    public void MarkOwned(string key)
        => Write($"owned-{key}", string.Empty);

    /// <inheritdoc />
    public bool IsOwned(string key)
        => File.Exists(Path.Combine(Directory, $"owned-{key}"));
}
