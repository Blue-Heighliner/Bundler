namespace BlueHeighliner.Bundler;

/// <summary>
/// Decides whether this Bundler on this computer can install a recipe bundle. Unlike the built-in bundles, which only warn, a recipe
/// bundle that needs something this computer is not is refused.
/// </summary>
internal interface ICompatibility
{
    /// <summary>Gets the newest version of the script protocol this Bundler speaks.</summary>
    int Protocol { get; }

    /// <summary>
    /// Checks what a bundle needs against this computer.
    /// </summary>
    /// <param name="system">What the bundle needs.</param>
    /// <returns><see langword="null" /> when this computer fits, otherwise the first thing that does not.</returns>
    string? Mismatch(ScriptSystem system);

    /// <summary>
    /// Tells how particular a bundle is on this computer: the nearer its distribution is to the computer's own, and the more it says of
    /// release and kernel, the higher.
    /// </summary>
    /// <param name="system">What the bundle needs.</param>
    /// <returns>The score.</returns>
    int Specificity(ScriptSystem system);

    /// <summary>
    /// Checks a bundle before anything of it is run.
    /// </summary>
    /// <param name="manifest">The manifest of the bundle.</param>
    /// <exception cref="InvalidOperationException">It cannot be installed, with the reason.</exception>
    void Require(ScriptManifest manifest);
}

/// <inheritdoc />
internal sealed class Compatibility(IMachine machine, IScriptSystems systems) : ICompatibility
{
    private readonly int format = 1;

    /// <inheritdoc />
    public int Protocol => 1;

    /// <inheritdoc />
    public string? Mismatch(ScriptSystem system)
        => systems.Mismatch(system, machine.Facts);

    /// <inheritdoc />
    public int Specificity(ScriptSystem system)
        => systems.Specificity(system, machine.Facts);

    /// <inheritdoc />
    public void Require(ScriptManifest manifest)
    {
        if (manifest.Format != format || manifest.Protocol < 1 || manifest.Protocol > Protocol)
        {
            throw new InvalidOperationException($"{manifest.Id} uses bundle format {manifest.Format} and script protocol {manifest.Protocol}, which this Bundler does not support. Use a newer Bundler.");
        }

        if (manifest.Runtime > Environment.Version.Major)
        {
            throw new InvalidOperationException($"{manifest.Id} needs .NET {manifest.Runtime} but this Bundler carries .NET {Environment.Version.Major}. Use a newer Bundler.");
        }

        if (Mismatch(manifest.System) is string reason)
        {
            throw new InvalidOperationException($"{manifest.Id} cannot be installed on this computer: {reason}.");
        }
    }
}
