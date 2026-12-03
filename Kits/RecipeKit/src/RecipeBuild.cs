namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// What a build recipe works with.
/// </summary>
public interface IRecipeBuild
{
    /// <summary>Gets the empty folder whose content becomes the payload of the bundle.</summary>
    string Payload { get; }

    /// <summary>Gets the system the bundle is made for, or <see langword="null" /> when the script runs without a <c>recipe.json</c>.</summary>
    RecipeTarget? Target { get; }

    /// <summary>Gets what packages are resolved against, or <see langword="null" /> when the recipe has no baseline.</summary>
    RecipeBaseline? Baseline { get; }

    /// <summary>Gets the log back to Bundler.</summary>
    IScriptOutput Output { get; }

    /// <summary>Gets web pages and file downloads.</summary>
    IRecipeWeb Web { get; }

    /// <summary>Gets GitHub release lookups.</summary>
    IRecipeGitHub GitHub { get; }

    /// <summary>Gets the downloads of Ollama models.</summary>
    IRecipeOllama Ollama { get; }

    /// <summary>Gets the downloads of Python wheels.</summary>
    IRecipePython Python { get; }

    /// <summary>Gets the VS Code extensions of the Marketplace.</summary>
    IRecipeMarketplace Marketplace { get; }

    /// <summary>Gets the .NET SDK releases.</summary>
    IRecipeDotNet DotNet { get; }

    /// <summary>Gets the mirroring of NuGet packages.</summary>
    IRecipeNuGet NuGet { get; }

    /// <summary>Gets the apt downloads against the baseline.</summary>
    /// <exception cref="InvalidOperationException">The recipe has no baseline.</exception>
    IAptDownloader Apt { get; }

    /// <summary>Reports a component the bundle holds. Bundler puts its version into the bundle's services table.</summary>
    /// <param name="name">The name <c>recipe.json</c> uses for it.</param>
    /// <param name="version">Its version.</param>
    void Component(string name, string version);
}

/// <inheritdoc />
internal sealed class RecipeBuild(string payload, RecipeTarget? target, RecipeBaseline? baseline, IScriptOutput output, IRecipeWeb web, IRecipeOllama ollama, IRecipePython python, IRecipeDotNet dotnet, IRecipeNuGet nuget, IRecipeMarketplace marketplace, IAptDownloader? apt) : IRecipeBuild
{
    /// <inheritdoc />
    public string Payload { get; } = payload;

    /// <inheritdoc />
    public RecipeTarget? Target { get; } = target;

    /// <inheritdoc />
    public RecipeBaseline? Baseline { get; } = baseline;

    /// <inheritdoc />
    public IScriptOutput Output { get; } = output;

    /// <inheritdoc />
    public IRecipeWeb Web { get; } = web;

    /// <inheritdoc />
    public IRecipeGitHub GitHub { get; } = new RecipeGitHub(web);

    /// <inheritdoc />
    public IRecipeOllama Ollama { get; } = ollama;

    /// <inheritdoc />
    public IRecipePython Python { get; } = python;

    /// <inheritdoc />
    public IRecipeMarketplace Marketplace { get; } = marketplace;

    /// <inheritdoc />
    public IRecipeDotNet DotNet { get; } = dotnet;

    /// <inheritdoc />
    public IRecipeNuGet NuGet { get; } = nuget;

    /// <inheritdoc />
    public IAptDownloader Apt { get; } = apt ?? new NoBaselineApt();

    /// <inheritdoc />
    public void Component(string name, string version)
        => Output.Component(name, version);
}

/// <summary>
/// The apt downloads of a recipe without a baseline: there is nothing to resolve against.
/// </summary>
internal sealed class NoBaselineApt : IAptDownloader
{
    /// <inheritdoc />
    public Task<IReadOnlyList<DownloadedPackage>> Download(string directory, IReadOnlyList<string> services, IReadOnlyList<string> support, CancellationToken cancellation = default)
        => throw Missing();

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> FindAll(string pattern, CancellationToken cancellation = default)
        => throw Missing();

    /// <inheritdoc />
    public Task<bool> Exists(string package, CancellationToken cancellation = default)
        => throw Missing();

    /// <inheritdoc />
    public Task<IReadOnlyList<string>?> Plan(IReadOnlyList<string> packages, CancellationToken cancellation = default)
        => throw Missing();

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> Versions(string package, CancellationToken cancellation = default)
        => throw Missing();

    /// <inheritdoc />
    public Task Pin(string packages, string? version, CancellationToken cancellation = default)
        => throw Missing();

    private InvalidOperationException Missing()
        => new("this recipe has no baseline, so it cannot look into the Debian archive (add a baseline to recipe.json)");
}
