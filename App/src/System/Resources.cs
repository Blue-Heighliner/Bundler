namespace BlueHeighliner.Bundler;

/// <summary>
/// Reads the files that are built into the executable: package lists, settings files, service files and the list of reviewed
/// licenses.
/// </summary>
internal interface IResources
{
    /// <summary>
    /// Reads an embedded binary file, such as an icon.
    /// </summary>
    /// <param name="name">The path below <c>Resources/</c>, such as <c>auto-remote/icon.png</c>.</param>
    /// <returns>The content.</returns>
    /// <exception cref="FileNotFoundException">There is no such file.</exception>
    ReadOnlyMemory<byte> Bytes(string name);

    /// <summary>
    /// Lists the embedded files below a folder.
    /// </summary>
    /// <param name="folder">The folder below <c>Resources/</c>, such as <c>kits</c>.</param>
    /// <returns>The paths below <c>Resources/</c>, in order; none when there is no such folder.</returns>
    IReadOnlyList<string> Names(string folder);
}

/// <inheritdoc />
internal sealed class Resources : IResources
{
    /// <inheritdoc />
    public IReadOnlyList<string> Names(string folder)
        => [.. typeof(Resources).Assembly.GetManifestResourceNames().Where(name => name.StartsWith($"Resources/{folder.TrimEnd('/')}/", StringComparison.Ordinal)).Select(name => name["Resources/".Length..]).Order(StringComparer.Ordinal)];

    /// <inheritdoc />
    public ReadOnlyMemory<byte> Bytes(string name)
    {
        using Stream stream = typeof(Resources).Assembly.GetManifestResourceStream("Resources/" + name)
            ?? throw new FileNotFoundException($"embedded file {name} not found");
        using MemoryStream memory = new();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
