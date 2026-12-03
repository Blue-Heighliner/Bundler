namespace BlueHeighliner.Bundler;

/// <summary>
/// A bundle that is not part of Bundler: it comes from a recipe, a bundle file or the records of an install.
/// </summary>
internal interface IScriptedBundle : IBundle
{
    /// <summary>Gets the name without what it needs, such as <c>gimp</c>, which all variants of a bundle share.</summary>
    string BaseName { get; }

    /// <summary>Gets what the bundle needs of a computer.</summary>
    ScriptSystem Needs { get; }

    /// <summary>Gets how particular the bundle is: the more it needs of the computer, the higher.</summary>
    int Specificity { get; }

    /// <summary>Gets a value indicating whether there is a recipe to build it from.</summary>
    bool CanBuild { get; }

    /// <summary>Gets the services table.</summary>
    IReadOnlyList<ScriptService> Services { get; }

    /// <summary>Gets the license texts the bundle carries; empty when only its recipe is known.</summary>
    IReadOnlyDictionary<string, string> Licenses { get; }

    /// <summary>Tells why this computer is not what the bundle needs.</summary>
    /// <returns><see langword="null" /> when this computer fits.</returns>
    string? Mismatch();

    /// <summary>
    /// Builds the bundle from its recipe into a folder.
    /// </summary>
    /// <param name="directory">The empty folder whose content becomes the bundle file.</param>
    /// <param name="cancellation">Stops the build when cancelled.</param>
    /// <returns>What the build made.</returns>
    /// <exception cref="InvalidOperationException">The bundle has no recipe on this computer.</exception>
    Task<BuildResult> Build(string directory, CancellationToken cancellation = default);

    /// <summary>
    /// Installs the bundle from an unpacked bundle file: saves its script with the records, then runs it.
    /// </summary>
    /// <param name="directory">The unpacked bundle.</param>
    /// <param name="state">The records of the bundle.</param>
    /// <param name="users">The normal users of the computer.</param>
    /// <param name="cancellation">Stops the install when cancelled.</param>
    /// <returns>A task that completes when the bundle is installed.</returns>
    /// <exception cref="InvalidOperationException">The bundle does not fit this computer or its script does not speak the protocol it names.</exception>
    Task Install(string directory, IBundleState state, IReadOnlyList<string> users, CancellationToken cancellation = default);

    /// <summary>
    /// Checks that its bundle file can be installed here, before anything is unpacked.
    /// </summary>
    /// <exception cref="InvalidOperationException">It cannot, with the reason.</exception>
    void RequireCompatible();
}

/// <inheritdoc cref="IScriptedBundle" />
internal sealed class ScriptedBundle(ScriptedBundleSources sources, IRecipeBuilder builder, IScriptRunner runner, IInstalledScripts installed, IScriptDocuments documents, ICompatibility compatibility, IScriptSystems systems) : IScriptedBundle
{
    private ScriptManifest? Described => sources.File ?? sources.Installed;

    /// <inheritdoc />
    public string Name => sources.Id;

    /// <inheritdoc />
    public string Description => Described?.Description ?? sources.Recipe!.Description;

    /// <inheritdoc />
    public string Target => systems.Describe(Needs);

    /// <inheritdoc />
    public string BaseName => Described?.Name ?? sources.Recipe!.Name;

    /// <inheritdoc />
    public ScriptSystem Needs => (sources.File ?? sources.Installed)?.System ?? sources.Recipe!.System;

    /// <inheritdoc />
    public int Specificity => compatibility.Specificity(Needs);

    /// <inheritdoc />
    public int Order => Described?.Order ?? sources.Recipe!.Order;

    /// <inheritdoc />
    public IReadOnlyList<string> Requires => (sources.Installed ?? sources.File)?.Requires ?? sources.Recipe!.Requires;

    /// <inheritdoc />
    /// <inheritdoc />
    public bool CanBuild => sources.Recipe is not null;

    /// <inheritdoc />
    public IReadOnlyList<ScriptService> Services => Described?.Services ?? sources.Recipe!.Services;

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> Licenses => Described?.Licenses ?? Services.SelectMany(service => service.Licenses).Distinct()
        .Select(license => (Id: license, Path: sources.Recipe!.LicenseFile(sources.RecipeDirectory!, license)))
        .Where(text => System.IO.File.Exists(text.Path))
        .ToDictionary(text => text.Id, text => System.IO.File.ReadAllText(text.Path!));

    /// <inheritdoc />
    public Task<BuildResult> Build(string directory, CancellationToken cancellation = default)
        => sources.Recipe is null
            ? throw new InvalidOperationException($"{Name} has no recipe on this computer, so it cannot be built")
            : builder.Build(sources.RecipeDirectory!, sources.Recipe, directory, cancellation);

    /// <inheritdoc />
    /// <inheritdoc />
    public string? Mismatch()
        => compatibility.Mismatch(Needs);

    /// <inheritdoc />
    public void RequireCompatible()
        => Check(sources.File ?? throw new InvalidDataException($"the bundle file of {Name} has no readable manifest"));

    /// <inheritdoc />
    public async Task Install(string directory, IBundleState state, IReadOnlyList<string> users, CancellationToken cancellation = default)
    {
        ScriptManifest manifest = documents.Parse<ScriptManifest>(await System.IO.File.ReadAllTextAsync(Path.Combine(directory, "manifest.json"), cancellation));
        Check(manifest);
        ScriptOutcome info = await runner.RunScript(Path.Combine(directory, "script", "install.dll"), ["info"], cancellation);
        if (info.Protocol != manifest.Protocol)
        {
            throw new InvalidOperationException($"the install script of {Name} does not speak the protocol its manifest names");
        }

        installed.Save(directory, state);
        await installed.Run(state, "install", Path.Combine(directory, "payload"), users, cancellation);
    }

    private void Check(ScriptManifest manifest)
    {
        if (manifest.Id != Name)
        {
            throw new InvalidDataException($"the bundle file named {Name} holds the bundle {manifest.Id}");
        }

        compatibility.Require(manifest);
    }
}
