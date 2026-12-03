return await ScriptHost.Run(args, new DotNetScript());

/// <summary>Adds the .NET SDKs and the offline NuGet feed and points NuGet at the feed.</summary>
internal sealed class DotNetScript : IInstallScript
{
    private static readonly string root = "/usr/share/dotnet";

    private static readonly string link = "/usr/local/bin/dotnet";

    private static readonly string nugetConfig = "/usr/local/share/NuGet/Config/bundler.config";

    /// <inheritdoc />
    public async Task Install(ScriptContext context, CancellationToken cancellation = default)
    {
        string payload = context.Payload ?? throw new InvalidOperationException("an install needs the payload");
        context.Output.Step("Ubuntu packages");
        await context.Apt.InstallRecorded(Path.Combine(payload, "debs"), context.Records, cancellation);
        await InstallDotNet(context, payload, cancellation);

        context.Output.Step("Offline NuGet feed");
        context.Feed.Add(Path.Combine(payload, "nuget"), context.Records);
        context.Feed.WriteConfig(nugetConfig);
        if (File.Exists(Path.Combine(payload, "nuget-licenses.tsv")))
        {
            File.Copy(Path.Combine(payload, "nuget-licenses.tsv"), Path.Combine(context.Feed.Directory, "LICENSES.tsv"), overwrite: true);
        }

        context.Output.Step("NuGet settings for each user");
        if (context.Users.Count == 0)
        {
            context.Output.Warn("no normal user accounts found, so no NuGet settings were written. Run the install again after creating one.");
        }

        foreach (string user in context.Users)
        {
            await SetUpUser(context, user, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Uninstall(ScriptContext context, CancellationToken cancellation = default)
    {
        // "dotnet build-server shutdown" misses users' servers, and one left running without its files fails the builds after a reinstall.
        await context.Commands.Run(new() { FileName = "pkill", Arguments = ["-f", $"{root}/sdk/.*(MSBuild|VBCSCompiler)"], Check = false }, cancellation);

        foreach (string user in context.Users.Where(user => Directory.Exists(context.Home.Home(user))))
        {
            context.Files.RestoreBackup(Path.Combine(context.Home.Home(user), ".nuget", "NuGet", "NuGet.Config"), "bundler");
        }

        context.Files.Remove(nugetConfig);
        context.Files.RemoveEmpty(Path.GetDirectoryName(nugetConfig)!);
        context.Files.RemoveEmpty(Path.GetDirectoryName(Path.GetDirectoryName(nugetConfig)!)!);
        context.Files.RemoveTree(context.Feed.Directory);
        context.Files.RemoveEmpty(Path.GetDirectoryName(context.Feed.Directory)!);
        RemoveDotNet(context);
        context.Files.RemoveBlock("/etc/environment", "dotnet");
        await context.Apt.RemoveAdded(context.Records, cancellation);
    }

    private async Task InstallDotNet(ScriptContext context, string payload, CancellationToken cancellation)
    {
        context.Output.Step(".NET SDKs");
        IReadOnlyList<string> installed = await InstalledVersions(context, cancellation);
        List<string> wanted = [];
        foreach (string tarball in Directory.EnumerateFiles(Path.Combine(payload, "dotnet"), "dotnet-sdk-*-linux-x64.tar.gz").Order(Comparer<string>.Create(context.Versions.Compare)))
        {
            string bundled = Path.GetFileName(tarball)["dotnet-sdk-".Length..^"-linux-x64.tar.gz".Length];
            string major = bundled.Split('.')[0];
            string? have = installed.Where(version => version.Split('.')[0] == major).LastOrDefault();
            if (context.Decisions.Install($".NET {major} SDK", have, bundled))
            {
                wanted.Add(tarball);
            }
        }

        if (wanted.Count > 0)
        {
            await Unpack(context, wanted, cancellation);
        }

        if (!File.Exists(link) && new FileInfo(link).LinkTarget is null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(link)!);
            File.CreateSymbolicLink(link, Path.Combine(root, "dotnet"));
            context.Records.Write("dotnet-link", link);
        }

        context.Files.SetBlock("/etc/environment", "dotnet", ["DOTNET_CLI_TELEMETRY_OPTOUT=1", "DOTNET_NOLOGO=1", "DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1"]);
        context.Output.Info((await context.Commands.Run(new() { FileName = Path.Combine(root, "dotnet"), Arguments = ["--list-sdks"], Check = false }, cancellation)).Output.Trim());
    }

    private async Task<IReadOnlyList<string>> InstalledVersions(ScriptContext context, CancellationToken cancellation)
    {
        List<string> found = [];
        foreach (string program in new[] { "dotnet", Path.Combine(root, "dotnet") })
        {
            ScriptCommandResult result = await context.Commands.Run(new() { FileName = program, Arguments = ["--list-sdks"], Check = false }, cancellation);
            found.AddRange(result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split(' ')[0]));
        }

        return [.. found.Distinct().Order(Comparer<string>.Create(context.Versions.Compare))];
    }

    private async Task Unpack(ScriptContext context, List<string> tarballs, CancellationToken cancellation)
    {
        string staging = root + ".new";
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, recursive: true);
        }

        Directory.CreateDirectory(staging);
        foreach (string tarball in tarballs)
        {
            await context.Commands.Run(new() { FileName = "tar", Arguments = ["-xzf", tarball, "-C", staging, "--no-same-owner"] }, cancellation);
        }

        bool newerHost = HighestHost(context, staging) is string staged && (HighestHost(context, root) is not string existing || context.Versions.Compare(staged, existing) > 0);
        Directory.CreateDirectory(root);
        Merge(context, staging, root, string.Empty, newerHost);
        Directory.Delete(staging, recursive: true);
    }

    private void Merge(ScriptContext context, string source, string destination, string relative, bool replaceHost)
    {
        foreach (string directory in Directory.EnumerateDirectories(source))
        {
            string path = Path.Combine(relative, Path.GetFileName(directory));
            string target = Path.Combine(destination, Path.GetFileName(directory));
            if (Directory.Exists(target))
            {
                Merge(context, directory, target, path, replaceHost);
            }
            else
            {
                Directory.Move(directory, target);
                context.Records.Add("dotnet-added", path);
            }
        }

        foreach (string file in Directory.EnumerateFiles(source))
        {
            string path = Path.Combine(relative, Path.GetFileName(file));
            string target = Path.Combine(destination, Path.GetFileName(file));
            if (!File.Exists(target))
            {
                File.Move(file, target);
                context.Records.Add("dotnet-added", path);
            }
            else if (replaceHost && path == "dotnet")
            {
                File.Move(file, target, overwrite: true);
            }
        }
    }

    private string? HighestHost(ScriptContext context, string folder)
    {
        string fxr = Path.Combine(folder, "host", "fxr");
        return Directory.Exists(fxr) ? Directory.EnumerateDirectories(fxr).Select(Path.GetFileName).Order(Comparer<string?>.Create((left, right) => context.Versions.Compare(left!, right!))).LastOrDefault() : null;
    }

    private async Task SetUpUser(ScriptContext context, string user, CancellationToken cancellation)
    {
        context.Output.Info($"user {user}");
        string nuget = Path.Combine(context.Home.Home(user), ".nuget", "NuGet", "NuGet.Config");
        if (File.Exists(nuget) && !File.ReadAllText(nuget).Contains("bundler", StringComparison.Ordinal) && !File.Exists(nuget + ".bundler.bak"))
        {
            File.Copy(nuget, nuget + ".bundler.bak");
        }

        await context.Home.MakeDirectory(user, Path.GetDirectoryName(nuget)!, cancellation);
        context.Feed.WriteConfig(nuget);
        await context.Home.Own(user, [nuget], cancellation);
    }

    private void RemoveDotNet(ScriptContext context)
    {
        string dotnet = Path.Combine(root, "dotnet");
        if (context.Records.IsOwned("dotnet"))
        {
            context.Files.RemoveTree(root);
        }
        else
        {
            foreach (string path in context.Records.Lines("dotnet-added").Reverse())
            {
                string full = Path.Combine(root, path);
                context.Files.RemovePath(full);
                context.Files.RemoveEmptyParents(full, root);
            }

            if (!context.Records.Lines("dotnet-added").Any())
            {
                context.Output.Info(".NET was already on this computer and was not installed by this bundle, so it is left in place");
            }

            context.Files.RemoveEmpty(root);
        }

        string? linked = context.Records.Read("dotnet-link")?.Trim();
        if (!string.IsNullOrEmpty(linked))
        {
            context.Files.RemoveLink(linked, dotnet);
        }

        if (context.Records.IsOwned("dotnet"))
        {
            context.Files.RemoveLink(link, dotnet);
        }
    }
}
