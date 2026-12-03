namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// What an install script works with.
/// </summary>
public sealed record ScriptContext
{
    /// <summary>Gets the folder with the bundle's payload, or <see langword="null" /> on an uninstall, which has no bundle file.</summary>
    public string? Payload { get; init; }

    /// <summary>Gets the records of this bundle's install.</summary>
    public required IScriptRecords Records { get; init; }

    /// <summary>Gets the accounts of this computer the bundle is installed for.</summary>
    public required IReadOnlyList<string> Users { get; init; }

    /// <summary>Gets the log back to Bundler.</summary>
    public required IScriptOutput Output { get; init; }

    /// <summary>Gets the way to run programs.</summary>
    public required ICommandRunner Commands { get; init; }

    /// <summary>Gets the apt operations.</summary>
    public required IAptPackages Apt { get; init; }

    /// <summary>Gets what to do with a component the computer may have already.</summary>
    public required IInstallDecisions Decisions { get; init; }

    /// <summary>Gets the setup of programs that come as one archive.</summary>
    public required IToolSetup Tools { get; init; }

    /// <summary>Gets systemd.</summary>
    public required ISystemd Systemd { get; init; }

    /// <summary>Gets the creation and removal of system users.</summary>
    public required ISystemAccounts Accounts { get; init; }

    /// <summary>Gets the writing and removal of configuration files.</summary>
    public required IScriptFiles Files { get; init; }

    /// <summary>Gets the work in the home folders of users.</summary>
    public required IScriptUsers Home { get; init; }

    /// <summary>Gets the changes of JSON settings files.</summary>
    public required IScriptJson Json { get; init; }

    /// <summary>Gets the comparison of the versions of programs.</summary>
    public IToolVersions Versions { get; init; } = new ToolVersions();

    /// <summary>Gets the offline NuGet feed.</summary>
    public required INuGetFeed Feed { get; init; }

    /// <summary>Gets the installation of Ollama models.</summary>
    public required IOllamaModels Models { get; init; }
}
