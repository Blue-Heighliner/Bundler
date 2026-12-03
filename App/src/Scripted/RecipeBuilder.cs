namespace BlueHeighliner.Bundler;

/// <summary>
/// Builds a bundle from its recipe, with the .NET SDK of the build computer: runs <c>build.cs</c> for the payload, compiles
/// <c>install.cs</c> and writes the manifest.
/// </summary>
internal interface IRecipeBuilder
{
    /// <summary>
    /// Fills a folder with the content of the bundle. The recipe and the libraries built into Bundler are put into a scratch folder that is the same on
    /// every build, so nothing is written into the recipes folder and an unchanged script compiles to the same bytes.
    /// </summary>
    /// <param name="recipeDirectory">The folder of the recipe.</param>
    /// <param name="recipe">Its facts.</param>
    /// <param name="staging">The empty folder to fill.</param>
    /// <param name="cancellation">Stops the build when cancelled.</param>
    /// <returns>What was built.</returns>
    /// <exception cref="InvalidOperationException">The .NET SDK is missing, a script fails, or the recipe does not hold together.</exception>
    Task<BuildResult> Build(string recipeDirectory, Recipe recipe, string staging, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class RecipeBuilder(IPaths paths, IMachine machine, IProcessRunner processes, IScriptRunner scripts, IScriptDocuments documents, ICompatibility compatibility, IScriptSystems systems, IResources resources, IHashing hashing, ILog log) : IRecipeBuilder
{
    private readonly string installedPackages = "installed-packages.txt";

    /// <inheritdoc />
    public async Task<BuildResult> Build(string recipeDirectory, Recipe recipe, string staging, CancellationToken cancellation = default)
    {
        string dotnet = machine.FindExecutable("dotnet") ?? throw new InvalidOperationException("building a recipe needs the .NET SDK on this computer (the dotnet command was not found)");
        string id = systems.Id(recipe.Name, recipe.System);
        if (Path.GetFileName(recipeDirectory) != id)
        {
            throw new InvalidOperationException($"the folder of the recipe has to be named {id}, built from its name and what it needs");
        }

        string recipes = Path.Combine(paths.Cache, "recipes");
        string work = Path.Combine(recipes, "work", id);
        if (Directory.Exists(work))
        {
            Directory.Delete(work, recursive: true);
        }

        string[] settings = ["-p:PublishAot=false", "-p:UseAppHost=false"];
        string tree = Path.Combine(work, "tree");
        string source = Path.Combine(tree, "Recipes", id);
        Extract("kits", Path.Combine(tree, "Kits"));
        Extract("recipes", Path.Combine(tree, "Recipes"));
        Copy(recipeDirectory, source);
        ScriptBaseline? baselineUsed = await Baseline(recipe.Baseline, source, id, cancellation);
        string home = Path.Combine(recipes, "home");
        Dictionary<string, string?> environment = new()
        {
            ["HOME"] = home,
            ["DOTNET_CLI_HOME"] = home,
            ["NUGET_PACKAGES"] = Path.Combine(recipes, "packages"),
            ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1",
            ["DOTNET_NOLOGO"] = "1",
            ["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0",
            ["MSBUILDDISABLENODEREUSE"] = "1",
            ["UseSharedCompilation"] = "false",
        };
        Directory.CreateDirectory(home);

        log.Step($"Running the build recipe of {id}");
        ScriptOutcome built = await scripts.Run(
            new()
            {
                FileName = dotnet,
                Arguments = ["run", "--no-cache", .. settings, "build.cs", "--", "--payload", Path.Combine(staging, "payload"), "--cache", Path.Combine(recipes, "apt"), "--recipe", Path.Combine(source, "recipe.json")],
                WorkingDirectory = source,
                Environment = environment,
            },
            cancellation);
        if (built.Components.Count == 0)
        {
            throw new InvalidOperationException($"the build recipe of {id} reported no components");
        }

        log.Step($"Compiling the install script of {id}");
        string compiled = Path.Combine(work, "script");
        await processes.Run(new() { FileName = dotnet, Arguments = ["build", "install.cs", "--no-incremental", .. settings, "-c", "Release", "-o", compiled], WorkingDirectory = source, Environment = environment }, cancellation);
        string script = Path.Combine(staging, "script");
        Directory.CreateDirectory(Path.Combine(script, "source"));
        foreach (string dll in Directory.EnumerateFiles(compiled, "*.dll"))
        {
            File.Copy(dll, Path.Combine(script, Path.GetFileName(dll)));
        }

        File.Copy(Path.Combine(source, "install.cs"), Path.Combine(script, "source", "install.cs"));
        ScriptOutcome info = await scripts.RunScript(Path.Combine(script, "install.dll"), ["info"], cancellation);
        if (info.Protocol != compatibility.Protocol)
        {
            throw new InvalidOperationException($"the install script of {id} speaks protocol {info.Protocol?.ToString() ?? "unknown"}, not {compatibility.Protocol}");
        }

        List<ScriptService> services = [.. recipe.Services.Select(service => service.Component is null
            ? service
            : service with { Component = null, Version = built.Components.GetValueOrDefault(service.Component) ?? throw new InvalidOperationException($"the build recipe of {id} did not report the component {service.Component}") })];
        ScriptManifest manifest = new()
        {
            Format = 1,
            Name = recipe.Name,
            Id = id,
            Description = recipe.Description,
            Order = recipe.Order,
            Requires = recipe.Requires,
            System = recipe.System,
            Baseline = baselineUsed,
            Protocol = compatibility.Protocol,
            Runtime = Environment.Version.Major,
            Services = services,
            Licenses = services.SelectMany(service => service.Licenses).Distinct().Order(StringComparer.Ordinal).ToDictionary(license => license, license => LicenseText(recipe, recipeDirectory, license)),
        };
        await File.WriteAllTextAsync(Path.Combine(staging, "manifest.json"), documents.Format(manifest), cancellation);
        return new() { Components = [.. built.Components.OrderBy(component => component.Key, StringComparer.Ordinal).Select(component => $"{component.Key} {component.Value}")] };
    }

    private async Task<ScriptBaseline?> Baseline(RecipeBaselineEntry? baseline, string source, string id, CancellationToken cancellation = default)
    {
        if (baseline is null)
        {
            return null;
        }

        try
        {
            return new() { Id = baseline.Id, PackageListSha256 = await hashing.Sha256(Path.Combine(source, installedPackages), cancellation) };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"the baseline of {id} cannot be read: {exception.Message}", exception);
        }
    }

    private void Extract(string folder, string destination)
    {
        foreach (string name in resources.Names(folder))
        {
            string target = Path.Combine(destination, name[(folder.Length + 1)..]);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, resources.Bytes(name).Span);
        }
    }

    private string LicenseText(Recipe recipe, string recipeDirectory, string license)
    {
        string path = recipe.LicenseFile(recipeDirectory, license) ?? throw new InvalidOperationException($"the license {license} needs an entry in the licenses of recipe.json that names a file inside the recipe");
        return File.Exists(path) ? File.ReadAllText(path) : throw new InvalidOperationException($"there is no text for the license {license}: {recipe.Licenses[license]} was not found in the recipe");
    }

    private void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.EnumerateFiles(from))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }

        foreach (string folder in Directory.EnumerateDirectories(from).Where(folder => Path.GetFileName(folder) is not ("bin" or "obj" or "info")))
        {
            Copy(folder, Path.Combine(to, Path.GetFileName(folder)));
        }
    }
}
