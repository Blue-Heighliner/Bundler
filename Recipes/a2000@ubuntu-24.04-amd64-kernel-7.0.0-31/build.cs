return await RecipeHost.Run(args, async (build, cancellation) =>
{
    string wanted = build.Target?.Kernel ?? throw new InvalidOperationException("the system in recipe.json names no kernel");
    string installedPackages = await File.ReadAllTextAsync(build.Baseline!.InstalledPackages, cancellation);
    Match installed = Regex.Match(installedPackages, $@"(?m)^Package: linux-image-(?<kernel>{Regex.Escape(wanted)}(?:-[a-z]+)?)\n(?:.+\n)*?Version: (?<version>\S+)$");
    if (!installed.Success)
    {
        throw new InvalidOperationException($"the system's package list has no kernel {wanted}");
    }

    string kernel = installed.Groups["kernel"].Value;
    string kernelVersion = installed.Groups["version"].Value;
    string latest = (await build.Web.GetString("https://download.nvidia.com/XFree86/Linux-x86_64/latest.txt", cancellation)).Split(' ', '\n')[0].Trim();
    if (!Regex.IsMatch(latest, @"^\d+\.\d+"))
    {
        throw new InvalidOperationException($"unexpected answer from NVIDIA: '{latest}'");
    }

    build.Output.Info($"NVIDIA's latest stable release is {latest}");
    int newest = int.Parse(latest.Split('.')[0]);
    (string series, string driver, string modules)? chosen = null;
    foreach (int candidate in (await build.Apt.FindAll(@"nvidia-driver-[0-9]+-open", cancellation)).Select(name => int.Parse(name["nvidia-driver-".Length..^"-open".Length])).Where(number => number <= newest).OrderDescending())
    {
        string driverName = $"nvidia-driver-{candidate}-open";
        string modulesName = $"linux-modules-nvidia-{candidate}-open-{kernel}";
        if (await build.Apt.Exists(modulesName, cancellation))
        {
            // Ubuntu can publish a driver before the modules built from it, so an older version of the series may be the one that fits.
            List<string?> versions = [null, .. (await build.Apt.Versions(driverName, cancellation)).Skip(1)];
            foreach (string? older in versions)
            {
                await build.Apt.Pin("*nvidia*", older?[..older.LastIndexOf('-')], cancellation);
                if (await build.Apt.Plan([driverName, modulesName], cancellation) is { } plan
                    && plan.All(name => Regex.Match(name, @"nvidia[a-z-]*-(?<series>[0-9]{3})(?:-|$)") is not { Success: true } match || int.Parse(match.Groups["series"].Value) == candidate))
                {
                    chosen = (candidate.ToString(), driverName, modulesName);
                    if (older is not null)
                    {
                        build.Output.Warn($"the newest {candidate} driver has no prebuilt modules for kernel {kernel} yet, so {older} is used");
                    }

                    break;
                }
            }
        }

        if (chosen is not null)
        {
            break;
        }

        await build.Apt.Pin("*nvidia*", null, cancellation);
        build.Output.Info($"the {candidate} series has no prebuilt modules for kernel {kernel} that fit its driver packages");
    }

    (string series, string driver, string modules) = chosen ?? throw new InvalidOperationException($"Ubuntu has no packaged NVIDIA open driver up to the {newest} series with prebuilt modules for kernel {kernel}");
    build.Output.Info($"the newest series with prebuilt modules for kernel {kernel} is {series}");
    IReadOnlyList<DownloadedPackage> packages = await build.Apt.Download(Path.Combine(build.Payload, "debs"), [driver, modules], [], cancellation);
    // The modules depend on their kernel by name only, so apt accepts ones built against another upload of it.
    string builtFor = packages.First(package => package.Name == modules).Version.Split('+')[0];
    if (builtFor != kernelVersion)
    {
        throw new InvalidOperationException($"{modules} is built for kernel package {builtFor}, but the system has {kernelVersion}");
    }

    if (packages.FirstOrDefault(package => Regex.IsMatch(package.Name, @"^linux-(image|headers|modules-[0-9]|modules-extra|generic|hwe)")) is { } other)
    {
        throw new InvalidOperationException($"the bundle would bring the kernel package {other.Name}, but must use the system's kernel {kernelVersion}");
    }

    build.Output.Info($"the modules are built for the system's kernel package {kernelVersion}, and no kernel is brought");
    string version = packages.First(package => package.Name == driver).Version;
    version = version[(version.IndexOf(':') + 1)..];
    version = version.Contains('-') ? version[..version.LastIndexOf('-')] : version;
    if (version != latest)
    {
        build.Output.Warn($"Ubuntu packages the NVIDIA {series} driver as {version}, NVIDIA's own latest is {latest}. The Ubuntu build is used.");
    }

    await File.WriteAllTextAsync(Path.Combine(build.Payload, "version.txt"), version, cancellation);
    await File.WriteAllTextAsync(Path.Combine(build.Payload, "kernel.txt"), kernel, cancellation);
    build.Component("nvidia-driver", version);
    build.Component("nvidia-modules", series);
});
