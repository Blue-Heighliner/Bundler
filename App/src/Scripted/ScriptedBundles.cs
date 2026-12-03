namespace BlueHeighliner.Bundler;

/// <summary>
/// Finds the bundles that are not part of Bundler, by reading data only and running nothing: recipes in the recipes folder, bundle
/// files named <c>name@target.bundle</c> in the Bundles folder and the records of installs, so an installed bundle stays known when
/// its file and recipe are gone.
/// </summary>
internal interface IScriptedBundles
{
    /// <summary>
    /// Looks again at what is there. Anything that cannot be read is left out, with one warning.
    /// </summary>
    /// <returns>The bundles, by id.</returns>
    IReadOnlyList<IScriptedBundle> Find();
}

/// <inheritdoc />
internal sealed partial class ScriptedBundles(IPaths paths, IBundleFiles files, IBundleArchive archive, IRecipeBuilder builder, IScriptRunner runner, IInstalledScripts installed, IScriptDocuments documents, ICompatibility compatibility, IScriptSystems systems, ILog log) : IScriptedBundles
{
    private readonly ConcurrentDictionary<string, bool> warned = new();

    /// <inheritdoc />
    public IReadOnlyList<IScriptedBundle> Find()
    {
        SortedDictionary<string, ScriptedBundleSources> found = new(StringComparer.Ordinal);
        ScriptedBundleSources Sources(string id)
            => found.GetValueOrDefault(id) ?? new() { Id = id };

        foreach (string directory in Folders(Path.Combine(paths.State)))
        {
            string id = Path.GetFileName(directory);
            string path = Path.Combine(directory, "manifest.json");
            if (File.Exists(path) && Read(path, id, () => documents.Parse<ScriptManifest>(File.ReadAllText(path)), manifest => manifest.Id) is ScriptManifest manifest)
            {
                found[id] = Sources(id) with { Installed = manifest };
            }
        }

        foreach (string id in FileIds())
        {
            if (files.Find(id) is BundleFile file && Read(file.Paths[0], id, () => documents.Parse<ScriptManifest>(archive.ReadEntry(file, "manifest.json") ?? throw new InvalidDataException("it has no manifest.json")), manifest => Id(manifest.Name, manifest.System, manifest.Id)) is ScriptManifest manifest)
            {
                found[id] = Sources(id) with { File = manifest };
            }
        }

        foreach (string directory in Folders(paths.Recipes))
        {
            string id = Path.GetFileName(directory);
            string path = Path.Combine(directory, "recipe.json");
            if (File.Exists(path) && Read(path, id, () => documents.Parse<Recipe>(File.ReadAllText(path)), recipe => systems.Id(recipe.Name, recipe.System)) is Recipe recipe)
            {
                found[id] = Sources(id) with { Recipe = recipe, RecipeDirectory = directory };
            }
        }

        return [.. found.Values.Select(sources => new ScriptedBundle(sources, builder, runner, installed, documents, compatibility, systems))];
    }

    [GeneratedRegex(@"^(?<id>.+?)\.bundle(\.[0-9]{3,})?\z")]
    private static partial Regex BundleName();

    private IEnumerable<string> Folders(string directory)
        => Directory.Exists(directory) ? Directory.EnumerateDirectories(directory).Where(folder => documents.IsId(Path.GetFileName(folder))) : [];

    private IEnumerable<string> FileIds()
        => Directory.Exists(paths.Bundles)
            ? Directory.EnumerateFiles(paths.Bundles).Select(path => BundleName().Match(Path.GetFileName(path))).Where(match => match.Success).Select(match => match.Groups["id"].Value).Where(documents.IsId).Distinct()
            : [];

    private string Id(string name, ScriptSystem system, string claimed)
        => systems.Id(name, system) == claimed ? claimed : throw new InvalidDataException($"it says it is {claimed} but its name and requirements make {systems.Id(name, system)}");

    private T? Read<T>(string path, string expected, Func<T> read, Func<T, string> id)
        where T : class
    {
        try
        {
            T document = read();
            return id(document) == expected ? document : throw new InvalidDataException($"it says it is {id(document)} where {expected} is expected");
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            if (warned.TryAdd($"{path}: {exception.Message}", true))
            {
                log.Warn($"{path} is left out: {exception.Message}");
            }

            return null;
        }
    }
}
