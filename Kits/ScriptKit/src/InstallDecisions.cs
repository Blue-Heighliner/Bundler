namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// Decides what an install does with a component the computer may have already, and says so in the log: missing is installed, older is
/// replaced, the same is skipped and newer is kept.
/// </summary>
public interface IInstallDecisions
{
    /// <summary>
    /// Decides whether to install a component.
    /// </summary>
    /// <param name="name">The component.</param>
    /// <param name="have">The version on the computer, or <see langword="null" /> when it is not there.</param>
    /// <param name="bundle">The version in the bundle.</param>
    /// <returns><see langword="true" /> to install or replace it, <see langword="false" /> to leave what is there.</returns>
    bool Install(string name, string? have, string bundle);

    /// <summary>Finds the version in the output of a program's <c>--version</c>.</summary>
    /// <param name="text">The output.</param>
    /// <returns>The version, or <see langword="null" /> when the text holds none.</returns>
    string? VersionIn(string text);
}

/// <inheritdoc />
internal sealed class InstallDecisions(IToolVersions versions, IScriptOutput output) : IInstallDecisions
{
    /// <inheritdoc />
    public bool Install(string name, string? have, string bundle)
    {
        if (string.IsNullOrEmpty(have))
        {
            output.Info($"{name} {bundle}: not on this computer, installing");
            return true;
        }

        if (have == bundle)
        {
            output.Info($"{name} {bundle}: already installed, skipped");
            return false;
        }

        if (versions.Compare(have, bundle) < 0)
        {
            output.Info($"{name}: replacing {have} with the newer {bundle}");
            return true;
        }

        output.Info($"{name}: {have} is installed and newer than the {bundle} in the bundle, kept");
        return false;
    }

    /// <inheritdoc />
    public string? VersionIn(string text)
        => versions.Find(text) is { Length: > 0 } found ? found : null;
}
