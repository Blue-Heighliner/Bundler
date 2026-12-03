namespace BlueHeighliner.Bundler;

/// <summary>
/// Builds, installs and uninstalls bundles, and tells where each stands.
/// </summary>
internal interface IBundleEngine
{
    /// <summary>
    /// Lists every bundle with its state.
    /// </summary>
    /// <returns>One row per bundle in list order.</returns>
    IReadOnlyList<BundleStatus> List();

    /// <summary>
    /// Finds the bundle files in the Bundles folder that cannot be installed, with the reason, such as having been made by an older
    /// Bundler build. Incomplete parts, and signatures that do not verify, are in the list of bundles instead.
    /// </summary>
    /// <returns>The files, by name.</returns>
    IReadOnlyList<UnusableFile> Unusable();

    /// <summary>
    /// Builds each bundle into the Bundles folder as <c>&lt;name&gt;.bundle</c>, replacing the file that is there. Everything is
    /// downloaded in its latest stable version. A bundle whose file already holds exactly that is left as it is, unless its files
    /// are not laid out the way the size limit asks, in which case they are only cut up again (nothing is downloaded).
    /// </summary>
    /// <param name="names">The bundles; <c>all</c> means every bundle.</param>
    /// <param name="partLimit">The most bytes one file may hold, or <see langword="null" /> for no limit. A bundle bigger than the limit is written as parts <c>&lt;name&gt;.bundle.001</c>, <c>.002</c> and so on of exactly the limit each, the last one holding the rest. At least 1 MB.</param>
    /// <param name="cancellation">Stops the build when cancelled (a model download continues next time).</param>
    /// <returns>A task that completes when all are built.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The limit is below 1 MB.</exception>
    Task Build(IReadOnlyList<string> names, long? partLimit = null, CancellationToken cancellation = default);

    /// <summary>
    /// Installs each bundle from its file in the Bundles folder, after the bundles it needs. Needs administrator rights. A
    /// bundle that is installed already is skipped: to install a different file of it, reinstall it. A bundle whose signature does
    /// not verify is installed only when <see cref="RunOptions.ConfirmUnverified" /> accepts it.
    /// </summary>
    /// <param name="names">The bundles.</param>
    /// <param name="options">How to run.</param>
    /// <param name="cancellation">Stops the install when cancelled.</param>
    /// <returns>A task that completes when all are installed.</returns>
    Task Install(IReadOnlyList<string> names, RunOptions options, CancellationToken cancellation = default);

    /// <summary>
    /// Removes what the bundles installed, dependents first. Needs administrator rights. Refuses while another installed
    /// bundle needs one of them.
    /// </summary>
    /// <param name="names">The bundles.</param>
    /// <param name="options">How to run.</param>
    /// <param name="cancellation">Stops the uninstall when cancelled.</param>
    /// <returns>A task that completes when all are removed.</returns>
    Task Uninstall(IReadOnlyList<string> names, RunOptions options, CancellationToken cancellation = default);

    /// <summary>
    /// Uninstalls the bundles that are installed and then installs all of them again, from their files in the Bundles folder.
    /// Needs administrator rights. Everything is checked before anything is removed: every file must be there and no other
    /// installed bundle may need one that is removed. Asks once for all.
    /// </summary>
    /// <param name="names">The bundles.</param>
    /// <param name="options">How to run.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>A task that completes when all are installed again.</returns>
    Task Reinstall(IReadOnlyList<string> names, RunOptions options, CancellationToken cancellation = default);

    /// <summary>
    /// Works out what an install of some bundles installs: those bundles and the missing bundles they need, needs first.
    /// </summary>
    /// <param name="names">The bundles asked for.</param>
    /// <returns>The bundles to install in order.</returns>
    IReadOnlyList<string> InstallPlan(IReadOnlyList<string> names);
}

/// <inheritdoc />
internal sealed class BundleEngine(IBundleCatalog catalog, IBundleFiles files, IBundleArchive archive, IStateStore states, IUsers users, IPaths paths, IMachine machine, IProcessRunner runner, IInstalledScripts scripts, IScriptDocuments documents, IByteSizes sizes, ILog log) : IBundleEngine
{
    private readonly long minimumPart = 1_000_000;

    private readonly string uninstallScriptFile = "uninstall.sh";

    /// <inheritdoc />
    public IReadOnlyList<BundleStatus> List()
        => catalog.All.Select(Status).ToList();

    /// <inheritdoc />
    public IReadOnlyList<UnusableFile> Unusable()
    {
        List<UnusableFile> unusable = [];
        foreach (string name in files.Names())
        {
            if (files.Find(name) is { Problem: null } file && Unusability(file) is string reason)
            {
                unusable.Add(new() { File = file.IsSplit ? $"{name}.bundle.001 and on" : $"{name}.bundle", Reason = reason });
            }
        }

        return unusable;
    }

    /// <inheritdoc />
    public async Task Build(IReadOnlyList<string> names, long? partLimit = null, CancellationToken cancellation = default)
    {
        if (partLimit < minimumPart)
        {
            throw new ArgumentOutOfRangeException(nameof(partLimit), $"the size limit has to be at least {minimumPart / 1_000_000} MB");
        }

        RequireDebianBased();
        List<IBundle> selected = [.. names.SelectMany(Buildable).Distinct().Select(catalog.Get)];
        foreach (IBundle bundle in selected)
        {
            await BuildOne(bundle, partLimit, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Install(IReadOnlyList<string> names, RunOptions options, CancellationToken cancellation = default)
    {
        RequireDebianBased();
        RequirePrivileged();
        IReadOnlyList<string> plan = InstallPlan(names);
        RequireFiles(plan);

        List<string> asked = [.. names.Select(name => catalog.Get(name).Name)];
        List<string> needed = [.. plan.Except(asked)];
        if (needed.Count > 0)
        {
            log.Info($"{string.Join(", ", asked)} needs {string.Join(", ", needed)} first, installing in this order: {string.Join(", ", plan)}");
        }

        await Confirm(options, $"Install {string.Join(", ", plan)} on this computer?");
        IReadOnlyDictionary<string, string> accepted = await AcceptUnverified(plan.Where(name => !states.Get(name).IsInstalled), options);
        foreach (string name in plan)
        {
            await InstallOne(catalog.Get(name), accepted, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Uninstall(IReadOnlyList<string> names, RunOptions options, CancellationToken cancellation = default)
    {
        RequireDebianBased();
        RequirePrivileged();
        List<IBundle> selected = Selection(names);
        foreach (IBundle bundle in selected.Where(bundle => !states.Get(bundle.Name).IsInstalled && !Directory.Exists(states.Get(bundle.Name).Directory)))
        {
            throw new InvalidOperationException($"{bundle.Name} is not installed");
        }

        CheckDependents(selected);
        await Confirm(options, $"Uninstall {string.Join(", ", selected.Select(bundle => bundle.Name))} from this computer?");
        await RemoveAll(selected, cancellation);
    }

    /// <inheritdoc />
    public async Task Reinstall(IReadOnlyList<string> names, RunOptions options, CancellationToken cancellation = default)
    {
        RequireDebianBased();
        RequirePrivileged();
        List<IBundle> selected = Selection(names);
        List<IBundle> installed = selected.Where(bundle => states.Get(bundle.Name).IsInstalled || Directory.Exists(states.Get(bundle.Name).Directory)).ToList();
        IReadOnlyList<string> plan = InstallPlan(names);
        RequireFiles(plan);
        CheckDependents(installed);
        await Confirm(options, $"Reinstall {string.Join(", ", selected.Select(bundle => bundle.Name))}? What is installed is removed first.");
        IReadOnlyDictionary<string, string> accepted = await AcceptUnverified(plan, options);
        await RemoveAll(installed, cancellation);
        foreach (string name in plan)
        {
            await InstallOne(catalog.Get(name), accepted, cancellation);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> InstallPlan(IReadOnlyList<string> names)
    {
        List<string> plan = [];
        foreach (string name in names)
        {
            Plan(catalog.Get(name), plan);
        }

        return plan;
    }

    private bool Satisfies(string required, IBundle bundle)
        => required == bundle.Name || (bundle is IScriptedBundle scripted && required == scripted.BaseName);

    private IEnumerable<string> Buildable(string name)
    {
        if (name == "all")
        {
            return catalog.All.Where(bundle => bundle is not IScriptedBundle { CanBuild: false }).Select(bundle => bundle.Name);
        }

        List<string> buildable = catalog.All.Any(bundle => bundle.Name == name) ? [] : [.. catalog.Variants(name).Where(variant => variant.CanBuild).Select(variant => variant.Name)];
        return buildable.Count > 0 ? buildable : [name];
    }

    private List<IBundle> Selection(IReadOnlyList<string> names)
        => names.Select(catalog.Get).DistinctBy(bundle => bundle.Name).OrderByDescending(bundle => bundle.Order).ToList();

    private void RequireFiles(IReadOnlyList<string> plan)
    {
        foreach (string name in plan)
        {
            BundleFile file = files.Find(name) ?? throw new InvalidOperationException($"{name} is not built, so it cannot be installed. Build it on an online computer and put {name}.bundle (or all of its parts, {name}.bundle.001 and so on) in {paths.Bundles}.");
            if (file.Problem is not null)
            {
                throw new InvalidOperationException($"{name} cannot be installed: {file.Problem}. Put all of its parts in {paths.Bundles}.");
            }

            (catalog.Get(name) as IScriptedBundle)?.RequireCompatible();
        }
    }

    private async Task<IReadOnlyDictionary<string, string>> AcceptUnverified(IEnumerable<string> plan, RunOptions options)
    {
        Dictionary<string, string> unverified = [];
        foreach (string name in plan)
        {
            if (files.Find(name) is BundleFile file && archive.SignatureProblem(file) is string problem)
            {
                unverified[name] = problem;
                log.Warn($"{name} has no verified signature: {problem}");
            }
        }

        if (unverified.Count == 0)
        {
            return unverified;
        }

        string listed = string.Join('\n', unverified.Select(bundle => $"{bundle.Key}: {bundle.Value}."));
        if (options.ConfirmUnverified is null)
        {
            throw new InvalidDataException($"not installed, because the signature does not verify. {listed}\nTo install anyway, add --allow-unverified, or leave out -y to be asked.");
        }

        string subject = unverified.Count == 1 ? "This bundle has no verified signature" : "These bundles have no verified signature";
        if (!await options.ConfirmUnverified($"WARNING: {subject}, so nothing shows who made it or that it is unchanged.\n\n{listed}\n\nInstalling runs its script with full rights on this computer. Install anyway?"))
        {
            throw new OperationCanceledException("cancelled");
        }

        return unverified;
    }

    private string? Unusability(BundleFile file)
    {
        if (archive.ReadInfo(file) is null)
        {
            return "it is not a bundle file that Bundler can read";
        }

        if (archive.ReadEntry(file, "manifest.json") is null)
        {
            return "made by an older Bundler build, so build again and delete the old file";
        }

        return documents.IsId(file.Name) ? null : "it is ignored because its name is not a bundle id, which is what Bundler names its files";
    }

    private void CheckDependents(List<IBundle> selected)
    {
        foreach (IBundle bundle in selected)
        {
            string[] dependents = catalog.All.Where(other => other.Requires.Any(required => Satisfies(required, bundle)) && states.Get(other.Name).IsInstalled && selected.TrueForAll(chosen => chosen.Name != other.Name)).Select(other => other.Name).ToArray();
            if (dependents.Length > 0)
            {
                throw new InvalidOperationException($"{string.Join(", ", dependents)} {(dependents.Length == 1 ? "needs" : "need")} {bundle.Name}. Uninstall {string.Join(", ", dependents)} first.");
            }
        }
    }

    private async Task RemoveAll(List<IBundle> selected, CancellationToken cancellation)
    {
        foreach (IBundle bundle in selected)
        {
            log.Step($"Uninstalling {bundle.Name}");
            IBundleState state = states.Get(bundle.Name);
            IReadOnlyList<string> accounts = users.Normal().Concat(state.Users).Distinct().ToList();
            if (scripts.IsRecorded(state))
            {
                await scripts.Run(state, "uninstall", null, accounts, cancellation);
            }
            else if (bundle is LegacyBundle)
            {
                if (state.Read(uninstallScriptFile) is null)
                {
                    throw new InvalidOperationException($"{bundle.Name} was installed by a Bundler build that recorded no uninstall script, which this build cannot replace: uninstall it with the build that installed it");
                }

                await runner.Run(new() { FileName = "bash", Arguments = [state.PathOf(uninstallScriptFile)], StreamOutput = true }, cancellation);
            }
            else
            {
                log.Info($"the install of {bundle.Name} stopped before it changed anything, so there is nothing to remove");
            }

            state.End();
            log.Step($"Uninstalled {bundle.Name}");
        }
    }

    private void Plan(IBundle bundle, List<string> plan)
    {
        foreach (IBundle needed in bundle.Requires.Select(catalog.Get).Where(needed => !states.Get(needed.Name).IsInstalled))
        {
            Plan(needed, plan);
        }

        if (!plan.Contains(bundle.Name))
        {
            plan.Add(bundle.Name);
        }
    }

    private BundleStatus Status(IBundle bundle)
    {
        BundleFile? file = files.Find(bundle.Name);
        IBundleState state = states.Get(bundle.Name);
        return new()
        {
            Name = bundle.Name,
            Description = bundle.Description,
            Target = bundle.Target,
            Requires = bundle.Requires,
            State = state.IsInstalled ? (file is not null && file.Problem is null && state.InstalledAt is DateTime installedAt && file.Modified > installedAt ? BundleStanding.Outdated : BundleStanding.Installed) : file is null ? BundleStanding.NotBuilt : BundleStanding.Available,
            FileModified = file?.Modified,
            SignatureWarning = file is { Problem: null } ? archive.SignatureProblem(file) : null,
            FileCount = file?.Paths.Count ?? 0,
            FileProblem = file?.Problem,
        };
    }

    private async Task BuildOne(IBundle bundle, long? partLimit, CancellationToken cancellation)
    {
        IScriptedBundle scripted = bundle as IScriptedBundle ?? throw new InvalidOperationException($"{bundle.Name} has no recipe, so it cannot be built");
        BundleFile? existing = files.Find(bundle.Name);
        if (existing?.Problem is not null)
        {
            log.Warn($"the files of {bundle.Name} in the Bundles folder cannot be used ({existing.Problem}), so it is built again");
            existing = null;
        }

        string staging = Path.Combine(paths.Staging, bundle.Name);
        log.Step($"Building {bundle.Name}: {bundle.Description}");
        IReadOnlyDictionary<string, string> known = existing is null ? new Dictionary<string, string>() : archive.ReadChecksums(existing);
        Directory.CreateDirectory(staging);
        foreach (string entry in Directory.EnumerateFileSystemEntries(staging))
        {
            if (Directory.Exists(entry))
            {
                Directory.Delete(entry, recursive: true);
            }
            else
            {
                File.Delete(entry);
            }
        }

        BuildResult result = await scripted.Build(staging, cancellation);
        log.Step("Checking whether the content changed");
        IReadOnlyDictionary<string, string> checksums = await archive.ComputeChecksums(staging, cancellation);
        if (existing is not null && archive.IsSignedHere(existing) && checksums.Count == known.Count && checksums.All(pair => known.TryGetValue(pair.Key, out string? other) && other == pair.Value))
        {
            Directory.Delete(staging, recursive: true);
            await KeepOrCutUp(bundle, existing, partLimit, cancellation);
            return;
        }

        log.Step($"Packing {bundle.Name}.bundle{(partLimit is long limit ? $" (files of at most {sizes.Format(limit)})" : string.Empty)}");
        BundleInfo info = new()
        {
            Name = bundle.Name,
            Built = DateTimeOffset.Now.ToString("O"),
            BuiltOn = BuiltOn(),
            Components = result.Components,
        };
        BundleFile written = await files.Write(bundle.Name, partLimit, output => archive.Pack(staging, output, info, checksums, cancellation), cancellation);
        Directory.Delete(staging, recursive: true);
        Report(written);
    }

    private async Task KeepOrCutUp(IBundle bundle, BundleFile existing, long? partLimit, CancellationToken cancellation)
    {
        if (existing.Matches(partLimit))
        {
            log.Info($"{bundle.Name} is up to date: {Describe(existing)} already holds the latest versions, so it is left as it is");
            return;
        }

        long free = new DriveInfo(paths.Bundles).AvailableFreeSpace;
        if (free < existing.Length + 100_000_000)
        {
            throw new InvalidOperationException($"{bundle.Name} is up to date but its files are not laid out for the size limit, and there is not enough free space in {paths.Bundles} to cut it up again: {sizes.Format(free)} free, {sizes.Format(existing.Length + 100_000_000)} needed");
        }

        log.Step($"{bundle.Name} is up to date, cutting its files up again for the size limit (nothing is downloaded)");
        BundleFile written = await files.Write(
            bundle.Name,
            partLimit,
            async output =>
            {
                await using Stream input = files.OpenRead(existing);
                await input.CopyToAsync(output, 1 << 20, cancellation);
            },
            cancellation);
        Report(written);
    }

    private void Report(BundleFile written)
    {
        log.Step($"Built {written.Name}: {Describe(written)}");
        log.Info($"Copy {(written.IsSplit ? "all its parts" : "it")} to the Bundles folder next to the app on the offline computer, then install {written.Name} there. A computer that has {written.Name} installed needs it reinstalled to use the new file{(written.IsSplit ? "s" : string.Empty)}.");
    }

    private string Describe(BundleFile file)
        => file.IsSplit ? $"{file.Paths.Count} parts, {Path.GetFileName(file.Paths[0])} to {Path.GetFileName(file.Paths[^1])} ({sizes.Format(file.Length)})" : $"{Path.GetFileName(file.Paths[0])} ({sizes.Format(file.Length)})";

    private async Task InstallOne(IBundle bundle, IReadOnlyDictionary<string, string> accepted, CancellationToken cancellation)
    {
        IScriptedBundle scripted = bundle as IScriptedBundle ?? throw new InvalidOperationException($"{bundle.Name} was installed by an older Bundler build and can only be uninstalled. Uninstall it, then install the bundle of the same name from its recipe.");
        BundleFile file = files.Find(bundle.Name)!;
        _ = archive.ReadInfo(file) ?? throw new InvalidDataException($"{Describe(file)} is not a readable bundle file");
        IBundleState state = states.Get(bundle.Name);
        if (state.IsInstalled)
        {
            log.Info($"{bundle.Name} is already installed, skipped. To install this file, reinstall {bundle.Name}.");
            return;
        }

        long size = file.Length;
        long free = new DriveInfo(paths.Unpack).AvailableFreeSpace;
        if (free < size + 500_000_000)
        {
            throw new InvalidOperationException($"not enough free space in {paths.Unpack} to unpack {bundle.Name}: {free / 1_000_000} MB free, {(size + 500_000_000) / 1_000_000} MB needed.");
        }

        string work = Path.Combine(paths.Unpack, "bundler." + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            // Closed to other users until the signature is checked: a tar from anyone can hold files that are dangerous to leave around.
            CreatePrivate(work);
            log.Step($"Unpacking {bundle.Name} ({size / 1_000_000} MB)");
            await archive.Extract(file, work, cancellation);
            log.Step($"Checking the signature and the files of {bundle.Name}");
            // The unpacked checksums, which the files are held to, have to be what was verified or accepted with its warning.
            if (archive.SignatureProblem(work) is string problem && accepted.GetValueOrDefault(bundle.Name) != problem)
            {
                throw new InvalidDataException($"{bundle.Name} cannot be installed: {problem}. That did not show when it was checked, so nobody was warned of it.");
            }

            IReadOnlyList<string> damaged = await archive.Verify(work, cancellation);
            if (damaged.Count > 0)
            {
                throw new InvalidDataException($"{Describe(file)} is damaged or was changed ({damaged.Count} files do not match its checksums), copy it again");
            }

            Open(work);

            log.Step($"Installing {bundle.Name}");
            IReadOnlyList<string> accounts = users.Normal();
            await scripted.Install(work, state, accounts, cancellation);
            state.Begin(accounts);
            log.Step($"Installed {bundle.Name}");
        }
        finally
        {
            if (Directory.Exists(work))
            {
                Directory.Delete(work, recursive: true);
            }
        }
    }

    private void CreatePrivate(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(directory);
        }
        else
        {
            Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private void Open(string directory)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }
    }

    private async Task Confirm(RunOptions options, string question)
    {
        if (options.Confirm is not null && !await options.Confirm(question))
        {
            throw new OperationCanceledException("cancelled");
        }
    }

    private void RequireDebianBased()
    {
        if (machine.DebianProblem is string problem)
        {
            throw new PlatformNotSupportedException($"Bundler builds and installs bundles on Debian-based Linux only: {problem}.");
        }
    }

    private void RequirePrivileged()
    {
        if (!machine.IsPrivileged)
        {
            throw new UnauthorizedAccessException("installing and uninstalling need administrator rights");
        }
    }

    private string BuiltOn()
    {
        string? line = File.Exists("/etc/os-release") ? File.ReadLines("/etc/os-release").FirstOrDefault(entry => entry.StartsWith("PRETTY_NAME=", StringComparison.Ordinal)) : null;
        return line?["PRETTY_NAME=".Length..].Trim('"') ?? "unknown";
    }
}
