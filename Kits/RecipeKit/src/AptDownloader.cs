namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// Downloads the Debian packages the baseline system lacks, using a private apt setup that holds that system's package list.
/// </summary>
public interface IAptDownloader
{
    /// <summary>
    /// Downloads packages, with the dependencies the baseline lacks, into a folder and makes it a local apt repository an install can use.
    /// </summary>
    /// <param name="directory">The folder.</param>
    /// <param name="services">The programs the bundle is for, downloaded even when the baseline has them.</param>
    /// <param name="support">Packages they need, downloaded only when the baseline lacks them.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The packages in the folder.</returns>
    /// <exception cref="InvalidOperationException">apt cannot work the packages out, or the install would remove a package of the baseline.</exception>
    Task<IReadOnlyList<DownloadedPackage>> Download(string directory, IReadOnlyList<string> services, IReadOnlyList<string> support, CancellationToken cancellation = default);

    /// <summary>Finds the packages of the archive whose whole name matches a regular expression.</summary>
    /// <param name="pattern">The expression.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The names, in version order.</returns>
    Task<IReadOnlyList<string>> FindAll(string pattern, CancellationToken cancellation = default);

    /// <summary>Tells whether the archive has a package.</summary>
    /// <param name="package">The package.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>Whether it has.</returns>
    Task<bool> Exists(string package, CancellationToken cancellation = default);

    /// <summary>Works out which packages installing some would add to the baseline system.</summary>
    /// <param name="packages">The packages.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The names of the packages that would be installed, or <see langword="null" /> when apt cannot do it or it would remove packages.</returns>
    Task<IReadOnlyList<string>?> Plan(IReadOnlyList<string> packages, CancellationToken cancellation = default);

    /// <summary>Lists the versions of a package that the archive offers.</summary>
    /// <param name="package">The package.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The versions, newest first.</returns>
    Task<IReadOnlyList<string>> Versions(string package, CancellationToken cancellation = default);

    /// <summary>
    /// Makes apt prefer one version for some packages in the plans and downloads that follow, in place of the pin that was set before.
    /// </summary>
    /// <param name="packages">The package names, as an apt preferences <c>Package</c> line takes them, such as <c>*nvidia*</c>.</param>
    /// <param name="version">The version to prefer, as a prefix such as <c>580.178.04</c>, or <see langword="null" /> to prefer the newest again.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>A task that completes when the pin is set.</returns>
    Task Pin(string packages, string? version, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed partial class AptDownloader(RecipeBaseline baseline, string cache, ICommandRunner runner, IScriptOutput output) : IAptDownloader
{
    private bool prepared;

    private string Root => Path.Combine(cache, "apt-" + baseline.Id);

    private IReadOnlyList<string> Options
        =>
        [
            "-o", $"Dir::State={Root}/state", "-o", $"Dir::State::lists={Root}/state/lists", "-o", $"Dir::State::status={Root}/status",
            "-o", $"Dir::Cache={Root}/cache", "-o", $"Dir::Cache::archives={Root}/cache/archives",
            "-o", $"Dir::Etc::sourcelist={Root}/sources.list", "-o", $"Dir::Etc::sourceparts={Root}/none",
            "-o", $"Dir::Etc::preferences={Root}/none/prefs", "-o", $"Dir::Etc::preferencesparts={Root}/none",
            "-o", "Debug::NoLocking=true", "-o", $"APT::Architecture={baseline.Architecture}", "-o", $"APT::Architectures::={baseline.Architecture}",
            "-o", "Acquire::Languages=none", "-o", "APT::Install-Recommends=false", "-o", "APT::Get::List-Cleanup=false",
        ];

    /// <inheritdoc />
    public async Task<IReadOnlyList<DownloadedPackage>> Download(string directory, IReadOnlyList<string> services, IReadOnlyList<string> support, CancellationToken cancellation = default)
    {
        await Prepare(cancellation);
        Directory.CreateDirectory(directory);
        string status = await File.ReadAllTextAsync(baseline.InstalledPackages, cancellation);
        HashSet<string> present = [.. NamePattern().Matches(status).Select(match => match.Groups["name"].Value)];
        Dictionary<string, string> names = [];
        List<string> wanted = [];
        foreach (string service in services)
        {
            if (service.EndsWith(".deb", StringComparison.Ordinal))
            {
                File.Copy(service, Path.Combine(directory, Path.GetFileName(service)), overwrite: true);
                names[service] = Field((await runner.Run(new() { FileName = "dpkg-deb", Arguments = ["-f", service] }, cancellation)).Output, "Package");
                wanted.Add(Path.GetFullPath(service));
            }
            else
            {
                names[service] = service;
                wanted.Add(service);
            }
        }

        wanted.AddRange(support.Where(package => !present.Contains(package)));
        HashSet<string> local = [.. services.Where(service => service.EndsWith(".deb", StringComparison.Ordinal)).Select(service => names[service])];

        output.Step($"Working out the packages the baseline system needs: {string.Join(' ', wanted.Select(Path.GetFileName))}");
        ScriptCommandResult simulation = await runner.Run(new() { FileName = "apt-get", Arguments = [.. Options, "-s", "-qq", "install", .. wanted], Check = false }, cancellation);
        if (!simulation.Success)
        {
            throw new InvalidOperationException($"apt could not resolve: {string.Join(' ', wanted)}\n{simulation.Error.Trim()}");
        }

        string[] removals = [.. RemovePattern().Matches(simulation.Output).Select(match => match.Groups["name"].Value.Replace($":{baseline.Architecture}", string.Empty))];
        if (removals.Length > 0)
        {
            throw new InvalidOperationException($"installing {string.Join(' ', wanted)} on the baseline system would remove {string.Join(' ', removals)}");
        }

        List<(string Name, string Version)> plan = [.. PlanPattern().Matches(simulation.Output).Select(match => (match.Groups["name"].Value.Replace($":{baseline.Architecture}", string.Empty), match.Groups["version"].Value))];
        foreach ((string name, string version) in plan.Where(item => !local.Contains(item.Name)))
        {
            output.Info($"{name} {version}");
            await Fetch(directory, $"{name}={version}", cancellation);
        }

        foreach (string service in services.Where(service => !service.EndsWith(".deb", StringComparison.Ordinal) && plan.TrueForAll(item => item.Name != service)))
        {
            output.Info($"{service} (the baseline system has it already)");
            await Fetch(directory, service, cancellation);
        }

        foreach (string file in Directory.EnumerateFiles(directory, "*%3a*.deb"))
        {
            File.Move(file, file.Replace("%3a", "-"), overwrite: true);
        }

        await File.WriteAllLinesAsync(Path.Combine(directory, "top-level.txt"), services.Select(service => names[service]), cancellation);
        await File.WriteAllLinesAsync(Path.Combine(directory, "support.txt"), support.Where(wanted.Contains), cancellation);
        return await Index(directory, cancellation);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> FindAll(string pattern, CancellationToken cancellation = default)
    {
        await Prepare(cancellation);
        ScriptCommandResult names = await runner.Run(new() { FileName = "apt-cache", Arguments = [.. Options, "pkgnames"] }, cancellation);
        Regex expression = new($"^(?:{pattern})$");
        return [.. names.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(name => expression.IsMatch(name)).OrderBy(name => Regex.Replace(name, @"\d+", number => number.Value.PadLeft(8, '0')), StringComparer.Ordinal)];
    }

    /// <inheritdoc />
    public async Task<bool> Exists(string package, CancellationToken cancellation = default)
    {
        await Prepare(cancellation);
        return (await runner.Run(new() { FileName = "apt-cache", Arguments = [.. Options, "show", "--no-all-versions", package], Check = false }, cancellation)).Success;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>?> Plan(IReadOnlyList<string> packages, CancellationToken cancellation = default)
    {
        await Prepare(cancellation);
        ScriptCommandResult simulation = await runner.Run(new() { FileName = "apt-get", Arguments = [.. Options, "-s", "-qq", "install", .. packages], Check = false }, cancellation);
        return simulation.Success && !RemovePattern().IsMatch(simulation.Output)
            ? [.. PlanPattern().Matches(simulation.Output).Select(match => match.Groups["name"].Value.Replace($":{baseline.Architecture}", string.Empty))]
            : null;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> Versions(string package, CancellationToken cancellation = default)
    {
        await Prepare(cancellation);
        ScriptCommandResult listed = await runner.Run(new() { FileName = "apt-cache", Arguments = [.. Options, "madison", package], Check = false }, cancellation);
        return [.. listed.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split('|')).Where(fields => fields.Length == 3 && fields[0].Trim() == package).Select(fields => fields[1].Trim()).Distinct()];
    }

    /// <inheritdoc />
    public async Task Pin(string packages, string? version, CancellationToken cancellation = default)
    {
        await Prepare(cancellation);
        string preferences = Path.Combine(Root, "none", "prefs");
        if (version is null)
        {
            File.Delete(preferences);
            return;
        }

        string names = PatternText().IsMatch(packages) ? packages : throw new InvalidOperationException($"'{packages}' cannot be part of an apt pin");
        await File.WriteAllTextAsync(preferences, $"Package: {names}\nPin: version {Safe(version)}*\nPin-Priority: 1001\n", cancellation);
    }

    [GeneratedRegex(@"^Inst (?<name>\S+) (?:\[\S+\] )?\((?<version>\S+) ", RegexOptions.Multiline)]
    private static partial Regex PlanPattern();

    [GeneratedRegex(@"^Remv (?<name>\S+)", RegexOptions.Multiline)]
    private static partial Regex RemovePattern();

    [GeneratedRegex(@"^Package: (?<name>\S+)$", RegexOptions.Multiline)]
    private static partial Regex NamePattern();

    private async Task Prepare(CancellationToken cancellation = default)
    {
        if (prepared)
        {
            return;
        }

        if (!File.Exists(baseline.RepositoryKeys))
        {
            throw new InvalidOperationException($"the repository keys {baseline.RepositoryKeys} of the baseline {baseline.Id} were not found");
        }

        foreach (string folder in new[] { "state/lists/partial", "cache/archives/partial", "none" })
        {
            Directory.CreateDirectory(Path.Combine(Root, folder));
        }

        File.Delete(Path.Combine(Root, "none", "prefs"));
        File.Copy(baseline.InstalledPackages, Path.Combine(Root, "status"), overwrite: true);
        string sources = Path.Combine(Root, "sources.list");
        string[] lines = [.. baseline.Sources.SelectMany(source => source.Suites.Select(suite => $"deb [arch={baseline.Architecture} signed-by={baseline.RepositoryKeys}] {Safe(source.Uri)} {Safe(suite)} {string.Join(' ', source.Components.Select(Safe))}"))];
        if (File.Exists(sources) && !File.ReadAllLines(sources).SequenceEqual(lines))
        {
            Directory.Delete(Path.Combine(Root, "state", "lists"), recursive: true);
            Directory.CreateDirectory(Path.Combine(Root, "state", "lists", "partial"));
        }

        await File.WriteAllLinesAsync(sources, lines, cancellation);
        output.Step($"Refreshing the package lists of the baseline {baseline.Id}");
        ScriptCommandResult result = await runner.Run(new() { FileName = "apt-get", Arguments = [.. Options, "-qq", "update"], Check = false }, cancellation);
        if (!result.Success)
        {
            throw new InvalidOperationException($"could not refresh the package lists (is this computer online?): {result.Error.Trim()}");
        }

        prepared = true;
    }

    private string Safe(string value)
        => SafeText().IsMatch(value) ? value : throw new InvalidOperationException($"'{value}' cannot be part of a sources line");

    [GeneratedRegex(@"^[A-Za-z0-9._:/+~%-]+\z")]
    private static partial Regex SafeText();

    [GeneratedRegex(@"^[a-z0-9.+*-]+\z")]
    private static partial Regex PatternText();

    private async Task Fetch(string directory, string package, CancellationToken cancellation = default)
        => await runner.Run(new() { FileName = "apt-get", Arguments = [.. Options, "-qq", "download", package], WorkingDirectory = directory }, cancellation);

    private async Task<IReadOnlyList<DownloadedPackage>> Index(string directory, CancellationToken cancellation = default)
    {
        StringBuilder index = new();
        List<DownloadedPackage> packages = [];
        foreach (string path in Directory.EnumerateFiles(directory, "*.deb").Order(StringComparer.Ordinal))
        {
            string control = (await runner.Run(new() { FileName = "dpkg-deb", Arguments = ["-f", path] }, cancellation)).Output.TrimEnd('\n');
            index.Append(control).Append($"\nFilename: ./{Path.GetFileName(path)}\nSize: {new FileInfo(path).Length}\nSHA256: {await Sha256(path, cancellation)}\n\n");
            packages.Add(new(Field(control, "Package"), Field(control, "Version")));
        }

        string list = Path.Combine(directory, "Packages");
        await File.WriteAllTextAsync(list, index.ToString(), cancellation);
        await File.WriteAllTextAsync(
            Path.Combine(directory, "Release"),
            $"Origin: bundler\nLabel: bundler\nSuite: local\nCodename: local\nArchitectures: {baseline.Architecture}\nSHA256:\n {await Sha256(list, cancellation)} {new FileInfo(list).Length} Packages\n",
            cancellation);
        return packages;
    }

    private string Field(string control, string field)
        => control.Split('\n').FirstOrDefault(line => line.StartsWith(field + ": ", StringComparison.Ordinal))?[(field.Length + 2)..].Trim() ?? string.Empty;

    private async Task<string> Sha256(string path, CancellationToken cancellation = default)
    {
        await using FileStream stream = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellation));
    }
}
