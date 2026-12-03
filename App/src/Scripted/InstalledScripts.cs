namespace BlueHeighliner.Bundler;

/// <summary>
/// The compiled install scripts kept with the install records, so that an uninstall runs the installed version of a recipe bundle and
/// needs neither its bundle file nor its recipe.
/// </summary>
internal interface IInstalledScripts
{
    /// <summary>Tells whether a script is saved with these records.</summary>
    /// <param name="state">The records of a bundle.</param>
    /// <returns>Whether there is one.</returns>
    bool IsRecorded(IBundleState state);

    /// <summary>
    /// Copies the manifest and the script of an unpacked bundle into its records.
    /// </summary>
    /// <param name="unpacked">The folder the bundle is unpacked into.</param>
    /// <param name="state">The records of the bundle.</param>
    void Save(string unpacked, IBundleState state);

    /// <summary>
    /// Runs the saved script.
    /// </summary>
    /// <param name="state">The records of the bundle.</param>
    /// <param name="verb"><c>install</c> or <c>uninstall</c>.</param>
    /// <param name="payload">The payload folder for an install.</param>
    /// <param name="users">The accounts the bundle is installed for.</param>
    /// <param name="cancellation">Stops the script when cancelled.</param>
    /// <returns>A task that completes when the script has succeeded.</returns>
    /// <exception cref="InvalidOperationException">The script failed.</exception>
    Task Run(IBundleState state, string verb, string? payload, IReadOnlyList<string> users, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class InstalledScripts(IScriptRunner runner) : IInstalledScripts
{
    /// <inheritdoc />
    public bool IsRecorded(IBundleState state)
        => File.Exists(Dll(state));

    /// <inheritdoc />
    public void Save(string unpacked, IBundleState state)
    {
        string source = Path.Combine(unpacked, "script");
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(state.Directory, "script", Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }

        File.Copy(Path.Combine(unpacked, "manifest.json"), Path.Combine(state.Directory, "manifest.json"), overwrite: true);
    }

    /// <inheritdoc />
    public async Task Run(IBundleState state, string verb, string? payload, IReadOnlyList<string> users, CancellationToken cancellation = default)
    {
        List<string> arguments = [verb, "--records", state.Directory];
        if (payload is not null)
        {
            arguments.AddRange(["--payload", payload]);
        }

        foreach (string user in users)
        {
            arguments.AddRange(["--user", user]);
        }

        await runner.RunScript(Dll(state), arguments, cancellation);
    }

    private string Dll(IBundleState state)
        => Path.Combine(state.Directory, "script", "install.dll");
}
