namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// What to mirror into an offline NuGet feed.
/// </summary>
public sealed record RecipeNuGetSpec
{
    /// <summary>Gets the package list: one id per line, optionally <c>@version</c> or <c>@dotnet</c> (the channel's major version), a leading <c>?</c> for optional and <c>=</c> for exactly this package without its dependencies, <c>#</c> for comments.</summary>
    public required string PackageList { get; init; }

    /// <summary>Gets the packages whose license a person read and allowed: lines of id, tab, license, note.</summary>
    public string Reviewed { get; init; } = string.Empty;

    /// <summary>Gets the .NET channels to mirror for, such as <c>10.0</c> and <c>11.0</c>.</summary>
    public IReadOnlyList<string> Channels { get; init; } = [];

    /// <summary>Gets the template packs to carry, from the newest stable release.</summary>
    public IReadOnlyList<string> TemplatePackages { get; init; } = [];

    /// <summary>Gets the package ids whose references are removed from the template packs.</summary>
    public IReadOnlyList<string> TemplateStrip { get; init; } = [];

    /// <summary>Gets the method calls that are removed from the code of the template packs.</summary>
    public IReadOnlyList<string> TemplateStripCalls { get; init; } = [];

    /// <summary>Gets the templates that are created and restored once so that the packages they use are in the feed.</summary>
    public IReadOnlyList<string> WarmTemplates { get; init; } = [];
}

/// <summary>
/// What a mirror holds.
/// </summary>
/// <param name="Versions">The versions of each listed package that were mirrored, by package id.</param>
/// <param name="Templates">The version of each template pack, by id.</param>
/// <param name="Total">The number of package versions in the feed with their dependencies.</param>
/// <param name="Licenses">The license rows of the feed.</param>
public sealed record RecipeNuGetResult(IReadOnlyDictionary<string, IReadOnlyList<string>> Versions, IReadOnlyDictionary<string, string> Templates, int Total, IReadOnlyList<RecipeLicense> Licenses);

/// <summary>
/// Mirrors NuGet packages from nuget.org into a feed folder that works offline, with the packages everything depends on.
/// </summary>
public interface IRecipeNuGet
{
    /// <summary>
    /// Mirrors the packages for every channel: restores them with the SDK of the channel for linux-x64 and win-x64, fetches each
    /// listed package exactly, and writes the feed to <c>nuget</c> in the payload, the template packs to <c>templates</c> and the
    /// licenses of all packages to <c>nuget-licenses.tsv</c>.
    /// </summary>
    /// <param name="spec">What to mirror.</param>
    /// <param name="payload">The payload folder.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>What the mirror holds.</returns>
    /// <exception cref="InvalidOperationException">A listed package has no stable release or a template pack changed.</exception>
    Task<RecipeNuGetResult> Mirror(RecipeNuGetSpec spec, string payload, CancellationToken cancellation = default);

    /// <summary>Puts package files into a feed folder in the layout NuGet reads (<c>id/version/id.version.nupkg</c> with the checksum and the nuspec).</summary>
    /// <param name="feed">The feed folder.</param>
    /// <param name="packages">The package files.</param>
    void Place(string feed, IEnumerable<string> packages);

    /// <summary>
    /// Reads the license of every package in a feed folder, writes them to a file and warns about the ones that need a review.
    /// </summary>
    /// <param name="feed">The feed folder.</param>
    /// <param name="reviewed">The packages a person read and allowed: lines of id, tab, license, note.</param>
    /// <param name="table">The file to write.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The license rows.</returns>
    Task<IReadOnlyList<RecipeLicense>> WriteLicenses(string feed, string reviewed, string table, CancellationToken cancellation = default);

    /// <summary>Finds the newest stable version of a package.</summary>
    /// <param name="packageId">The package.</param>
    /// <param name="range">A version prefix such as <c>10.*</c>, or <see langword="null" /> for any.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The version, or <see langword="null" /> when there is no stable release.</returns>
    Task<string?> Latest(string packageId, string? range = null, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class RecipeNuGet(
    IRecipeWeb web,
    IRecipeDotNet dotnet,
    IRecipeNuGetPackages list,
    IRecipeNuGetLayout layout,
    IRecipeTemplatePatcher patcher,
    IRecipeNuGetLicenses licenses,
    IScriptOutput output,
    string cache) : IRecipeNuGet
{
    private readonly string[] runtimes = ["linux-x64", "win-x64"];

    private string Work => Path.Combine(cache, "nuget-work");

    private string Config => Path.Combine(Work, "NuGet.Config");

    /// <inheritdoc />
    public async Task<string?> Latest(string packageId, string? range = null, CancellationToken cancellation = default)
    {
        try
        {
            JsonNode index = await web.GetJson($"https://api.nuget.org/v3-flatcontainer/{packageId.ToLowerInvariant()}/index.json", cancellation);
            return index["versions"]!.AsArray().Select(node => node!.GetValue<string>()).Where(version => !version.Contains('-') && (range is null || version.StartsWith(range.TrimEnd('*'), StringComparison.Ordinal)))
                .OrderBy(version => version, new RecipeVersionOrder()).LastOrDefault();
        }
        catch (HttpRequestException exception) when (exception.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public void Place(string feed, IEnumerable<string> packages)
    {
        foreach (string package in packages)
        {
            layout.Place(feed, package);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RecipeLicense>> WriteLicenses(string feed, string reviewed, string table, CancellationToken cancellation = default)
    {
        IReadOnlyList<RecipeLicense> rows = licenses.Report(feed, reviewed);
        await File.WriteAllTextAsync(table, licenses.Format(rows), cancellation);
        if (rows.Any(row => row.NeedsReview))
        {
            output.Warn("these packages have a license that is not on the permissive list, read their terms before using the bundle:");
            foreach (RecipeLicense row in rows.Where(row => row.NeedsReview))
            {
                output.Warn($"    {row.Id} {row.Version}: {row.License}");
            }
        }

        return rows;
    }

    /// <inheritdoc />
    public async Task<RecipeNuGetResult> Mirror(RecipeNuGetSpec spec, string payload, CancellationToken cancellation = default)
    {
        IReadOnlyList<RecipeDotNetRelease> releases = await dotnet.Releases(spec.Channels, cancellation);
        output.Step("Looking up the packages");
        Dictionary<(string Channel, string Id), string> versions = [];
        List<RecipeNuGetPackage> wanted = [];
        foreach (RecipeNuGetPackage package in list.Parse(spec.PackageList))
        {
            Dictionary<string, string> found = [];
            foreach (RecipeDotNetRelease release in releases)
            {
                string? version = package.Version is string pinned && Range(package, release) is null ? pinned : await Latest(package.Id, Range(package, release), cancellation);
                if (version is not null)
                {
                    found[release.Channel] = version;
                }
            }

            if (found.Count == 0)
            {
                if (package.Optional)
                {
                    output.Warn($"{package.Id} has no stable release on nuget.org, skipped");
                    continue;
                }

                throw new InvalidOperationException($"package {package.Id} has no stable release on nuget.org");
            }

            foreach ((string channel, string version) in found)
            {
                versions[(channel, package.Id)] = version;
            }

            wanted.Add(package);
        }

        await Begin(cancellation);
        try
        {
            foreach (RecipeDotNetRelease release in releases)
            {
                List<RecipeNuGetPackage> present = [.. wanted.Where(package => versions.ContainsKey((release.Channel, package.Id)))];
                List<RecipeNuGetPackage> restore = [.. present.Where(package => !package.Alone && !list.IsPlatformPack(package.Id)).Select(package => package with { Version = Range(package, release) ?? package.Version })];
                output.Step($"Downloading {restore.Count} packages and everything they depend on, for net{release.Channel}");
                await Restore(release, restore, cancellation);
                foreach (RecipeNuGetPackage package in present)
                {
                    await FetchExact(package.Id, versions[(release.Channel, package.Id)], cancellation);
                }
            }

            await BuildTemplates(spec, releases, payload, cancellation);
            foreach (RecipeDotNetRelease release in releases.Where(_ => spec.WarmTemplates.Count > 0))
            {
                output.Step($"Downloading the packages the templates use, for net{release.Channel}");
                await RestoreTemplates(release, spec.WarmTemplates, cancellation);
            }

            Collect(Path.Combine(payload, "nuget"));
        }
        finally
        {
            End();
        }

        IReadOnlyList<RecipeLicense> rows = await WriteLicenses(Path.Combine(payload, "nuget"), spec.Reviewed, Path.Combine(payload, "nuget-licenses.tsv"), cancellation);
        Dictionary<string, IReadOnlyList<string>> mirrored = wanted.ToDictionary(
            package => package.Id,
            package => (IReadOnlyList<string>)[.. releases.Where(release => versions.ContainsKey((release.Channel, package.Id))).Select(release => versions[(release.Channel, package.Id)]).Distinct()]);
        Dictionary<string, string> templates = spec.TemplatePackages.ToDictionary(id => id, id => TemplateVersion(Path.Combine(payload, "templates"), id) ?? string.Empty);
        return new(mirrored, templates, Directory.EnumerateFiles(Path.Combine(payload, "nuget"), "*.nupkg", SearchOption.AllDirectories).Count(), rows);
    }

    private string? TemplateVersion(string directory, string id)
    {
        string? file = Directory.Exists(directory) ? Directory.EnumerateFiles(directory, $"{id}.*.nupkg").Select(Path.GetFileNameWithoutExtension).FirstOrDefault(name => char.IsDigit(name![id.Length + 1])) : null;
        return file?[(id.Length + 1)..];
    }

    private string? Range(RecipeNuGetPackage package, RecipeDotNetRelease release)
        => package.Version == "dotnet" ? $"{release.Channel.Split('.')[0]}.*" : package.Version is string version && version.Contains('*') ? version : null;

    private async Task BuildTemplates(RecipeNuGetSpec spec, IReadOnlyList<RecipeDotNetRelease> releases, string payload, CancellationToken cancellation)
    {
        if (spec.TemplatePackages.Count == 0)
        {
            return;
        }

        string folder = Path.Combine(payload, "templates");
        Directory.CreateDirectory(folder);
        foreach (string id in spec.TemplatePackages)
        {
            string version = await Latest(id, null, cancellation) ?? throw new InvalidOperationException($"template pack {id} has no stable release");
            string file = Path.Combine(folder, $"{id}.{version}.nupkg");
            string lower = id.ToLowerInvariant();
            await web.Download($"https://api.nuget.org/v3-flatcontainer/{lower}/{version.ToLowerInvariant()}/{lower}.{version.ToLowerInvariant()}.nupkg", file, null, cancellation);
            if (spec.TemplateStrip.Count > 0)
            {
                output.Info($"removing the references to {string.Join(", ", spec.TemplateStrip)} from the {id} templates");
                patcher.Patch(file, spec.TemplateStrip, spec.TemplateStripCalls);
            }

            await Dotnet(releases[^1], ["new", "install", file], check: true, cancellation);
        }
    }

    private async Task Begin(CancellationToken cancellation)
    {
        End();
        foreach (string folder in new[] { "packages", "home", "proj", "run", "dl" })
        {
            Directory.CreateDirectory(Path.Combine(Work, folder));
        }

        await File.WriteAllTextAsync(
            Config,
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<configuration>\n  <packageSources>\n    <clear />\n    <add key=\"nuget.org\" value=\"https://api.nuget.org/v3/index.json\" protocolVersion=\"3\" />\n  </packageSources>\n</configuration>\n",
            cancellation);
    }

    private async Task Restore(RecipeDotNetRelease release, IReadOnlyList<RecipeNuGetPackage> packages, CancellationToken cancellation)
    {
        string references = string.Concat(packages.Select(package => $"    <PackageReference Include=\"{package.Id}\" Version=\"{package.Version ?? "*"}\" />\n"));
        string project = Path.Combine(Work, "proj", "Mirror.csproj");
        await File.WriteAllTextAsync(
            project,
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net{release.Channel}</TargetFramework>\n    <RuntimeIdentifiers>{string.Join(';', runtimes)}</RuntimeIdentifiers>\n    <SelfContained>true</SelfContained>\n    <NuGetAudit>false</NuGetAudit>\n    <DisableImplicitNuGetFallbackFolder>true</DisableImplicitNuGetFallbackFolder>\n  </PropertyGroup>\n  <ItemGroup>\n{references}  </ItemGroup>\n</Project>\n",
            cancellation);
        await Dotnet(release, ["restore", project, "--configfile", Config, "--force", "-v", "q"], check: true, cancellation);
    }

    private async Task FetchExact(string id, string version, CancellationToken cancellation)
    {
        string lowerId = id.ToLowerInvariant();
        string lowerVersion = version.ToLowerInvariant();
        string file = Path.Combine(Work, "dl", $"{lowerId}.{lowerVersion}.nupkg");
        await web.Download($"https://api.nuget.org/v3-flatcontainer/{lowerId}/{lowerVersion}/{lowerId}.{lowerVersion}.nupkg", file, null, cancellation);
        layout.Place(Path.Combine(Work, "packages"), file);
    }

    private async Task RestoreTemplates(RecipeDotNetRelease release, IReadOnlyList<string> templates, CancellationToken cancellation)
    {
        foreach (string template in templates)
        {
            output.Info($"template {template} for net{release.Channel}");
            string folder = Path.Combine(Work, "tpl");
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }

            Directory.CreateDirectory(folder);
            string[] create = ["new", template, "-o", folder, "--no-restore"];
            if (!(await Dotnet(release, [.. create, "-f", $"net{release.Channel}"], check: false, cancellation)).Success && !(await Dotnet(release, create, check: false, cancellation)).Success)
            {
                output.Warn($"template {template} is not available, skipped");
                continue;
            }

            if (!(await Dotnet(release, ["restore", folder, "--configfile", Config, "-v", "q"], check: false, cancellation)).Success)
            {
                output.Warn($"restore of template {template} failed");
            }
        }
    }

    private void Collect(string destination)
    {
        string packages = Path.Combine(Work, "packages");
        foreach (string directory in Directory.EnumerateFiles(packages, "*.nupkg", SearchOption.AllDirectories).Select(path => Path.GetDirectoryName(path)!).Distinct())
        {
            string target = Path.Combine(destination, Path.GetRelativePath(packages, directory));
            Directory.CreateDirectory(target);
            foreach (string file in Directory.EnumerateFiles(directory).Where(file => file.EndsWith(".nupkg") || file.EndsWith(".nupkg.sha512") || file.EndsWith(".nuspec")))
            {
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
            }
        }
    }

    private void End()
    {
        if (Directory.Exists(Work))
        {
            Directory.Delete(Work, recursive: true);
        }
    }

    private Task<ScriptCommandResult> Dotnet(RecipeDotNetRelease release, IReadOnlyList<string> arguments, bool check, CancellationToken cancellation)
        => dotnet.Run(
            release,
            arguments,
            Path.Combine(Work, "run"),
            new Dictionary<string, string> { ["NUGET_PACKAGES"] = Path.Combine(Work, "packages"), ["DOTNET_CLI_HOME"] = Path.Combine(Work, "home"), ["NUGET_HTTP_CACHE_PATH"] = Path.Combine(Work, "http") },
            check,
            cancellation);
}
