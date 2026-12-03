namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// Answers one run of a build recipe.
/// </summary>
internal interface IRecipeSession
{
    /// <summary>
    /// Runs a recipe for a command line with <c>--payload FOLDER</c>, <c>--cache FOLDER</c> and <c>--recipe FILE</c> (the recipe's
    /// <c>recipe.json</c>, whose <c>baseline</c> the apt downloads resolve against), ending with a result message.
    /// </summary>
    /// <param name="arguments">The command line.</param>
    /// <param name="recipe">The recipe.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The exit code: zero when the build succeeded.</returns>
    Task<int> Run(IReadOnlyList<string> arguments, Func<IRecipeBuild, CancellationToken, Task> recipe, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class RecipeSession(IScriptOutput output) : IRecipeSession
{
    /// <inheritdoc />
    public async Task<int> Run(IReadOnlyList<string> arguments, Func<IRecipeBuild, CancellationToken, Task> recipe, CancellationToken cancellation = default)
    {
        try
        {
            string payload = Option(arguments, "--payload");
            string cache = Option(arguments, "--cache");
            string? recipeFile = arguments.Contains("--recipe") ? Option(arguments, "--recipe") : null;
            RecipeTarget? target = recipeFile is null ? null : Target(recipeFile);
            RecipeBaseline? baseline = recipeFile is null ? null : Baseline(recipeFile);
            Directory.CreateDirectory(payload);
            CommandRunner commands = new(output);
            using HttpClient client = new(new SocketsHttpHandler { AutomaticDecompression = System.Net.DecompressionMethods.All }) { Timeout = Timeout.InfiniteTimeSpan, DefaultRequestHeaders = { { "User-Agent", "bundler" } } };
            AptDownloader? apt = baseline is null ? null : new AptDownloader(baseline, cache, commands, output);
            RecipeLicenses licenses = new();
            RecipeWeb web = new(client, Path.Combine(cache, "downloads"), commands, output);
            RecipeDotNet dotnet = new(web, commands, output, Path.Combine(cache, "downloads"));
            RecipeNuGet nuget = new(web, dotnet, new RecipeNuGetPackages(), new RecipeNuGetLayout(), new RecipeTemplatePatcher(), new RecipeNuGetLicenses(licenses), output, Path.Combine(cache, "nuget"));
            await recipe(new RecipeBuild(payload, target, baseline, output, web, new RecipeOllama(client, Path.Combine(cache, "downloads", "ollama"), commands, output), new RecipePython(commands, output, licenses), dotnet, nuget, new RecipeMarketplace(web, output), apt), cancellation);
            output.Result(true);
            return 0;
        }
        catch (Exception exception)
        {
            output.Result(false, exception.Message);
            return 1;
        }
    }

    private string Option(IReadOnlyList<string> arguments, string name)
    {
        int index = arguments.ToList().IndexOf(name);
        return index >= 0 && index + 1 < arguments.Count ? Path.GetFullPath(arguments[index + 1]) : throw new InvalidOperationException($"{name} is missing");
    }

    private JsonNode Document(string recipe)
        => JsonNode.Parse(File.ReadAllText(recipe)) ?? throw new InvalidDataException("recipe.json is empty");

    private RecipeTarget? Target(string recipe)
        => Document(recipe)["system"] is JsonNode system
            ? new()
            {
                Architecture = system["architecture"]?.GetValue<string>() ?? throw new InvalidDataException("the system in recipe.json has no architecture"),
                Distribution = system["distribution"]?.GetValue<string>() ?? string.Empty,
                Release = system["release"]?.GetValue<string>(),
                Kernel = system["kernel"]?.GetValue<string>(),
            }
            : null;

    private RecipeBaseline? Baseline(string recipe)
    {
        JsonNode document = Document(recipe);
        if (document["baseline"] is not JsonNode baseline)
        {
            return null;
        }

        string Text(JsonNode? node, string name)
            => node?[name]?.GetValue<string>() ?? throw new InvalidDataException($"the baseline in recipe.json has no {name}");

        IReadOnlyList<string> Texts(JsonNode? node, string name)
            => node?[name] is JsonArray items && items.Count > 0 ? [.. items.Select(item => item?.GetValue<string>() ?? throw new InvalidDataException($"the baseline in recipe.json has an empty entry in {name}"))] : throw new InvalidDataException($"the baseline in recipe.json has no {name}");

        if (baseline["sources"] is not JsonArray { Count: > 0 } sources)
        {
            throw new InvalidDataException("the baseline in recipe.json has no sources");
        }

        string folder = Path.GetDirectoryName(recipe)!;
        return new()
        {
            Id = Text(baseline, "id"),
            Architecture = document["system"]?["architecture"]?.GetValue<string>() ?? throw new InvalidDataException("the system in recipe.json has no architecture"),
            Sources = [.. sources.Select(source => new RecipeSource(Text(source, "uri"), Texts(source, "suites"), Texts(source, "components")))],
            RepositoryKeys = Path.Combine(folder, "repository-keys.gpg"),
            InstalledPackages = Path.Combine(folder, "installed-packages.txt"),
        };
    }
}
