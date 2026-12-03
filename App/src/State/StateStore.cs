namespace BlueHeighliner.Bundler;

/// <summary>
/// Opens the records of installed bundles.
/// </summary>
internal interface IStateStore
{
    /// <summary>
    /// Opens the records of a bundle.
    /// </summary>
    /// <param name="bundle">The bundle name.</param>
    /// <returns>The records.</returns>
    IBundleState Get(string bundle);

    /// <summary>
    /// Finds the bundles that have records, by name.
    /// </summary>
    /// <returns>The names, in alphabetical order.</returns>
    IReadOnlyList<string> Names();
}

/// <inheritdoc />
internal sealed class StateStore(IPaths paths) : IStateStore
{
    /// <inheritdoc />
    public IBundleState Get(string bundle)
        => new BundleState(Path.Combine(paths.State, bundle));

    /// <inheritdoc />
    public IReadOnlyList<string> Names()
        => Directory.Exists(paths.State) ? [.. Directory.EnumerateDirectories(paths.State).Select(folder => Path.GetFileName(folder)).Order(StringComparer.Ordinal)] : [];
}
