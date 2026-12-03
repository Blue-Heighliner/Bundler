namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// The install and uninstall of a bundle.
/// </summary>
public interface IInstallScript
{
    /// <summary>Installs the bundle and records what that changed.</summary>
    /// <param name="context">What the script works with.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>A task that completes when the bundle is installed.</returns>
    Task Install(ScriptContext context, CancellationToken cancellation = default);

    /// <summary>
    /// Removes what the install changed, going by its records. It also has to cope with an install that stopped part way.
    /// </summary>
    /// <param name="context">What the script works with.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>A task that completes when the bundle is removed.</returns>
    Task Uninstall(ScriptContext context, CancellationToken cancellation = default);
}
