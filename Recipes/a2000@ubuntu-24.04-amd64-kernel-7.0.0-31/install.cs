return await ScriptHost.Run(args, new A2000Script());

/// <summary>Installs the NVIDIA driver, removing another series first, and reports the graphics card.</summary>
internal sealed class A2000Script : IInstallScript
{
    private static readonly string[] a2000Ids = ["2531", "2571"];

    /// <inheritdoc />
    public async Task Install(ScriptContext context, CancellationToken cancellation = default)
    {
        string payload = context.Payload ?? throw new InvalidOperationException("an install needs the payload");
        context.Output.Step("Graphics hardware");
        ReportGraphicsCards(context);

        context.Output.Step("NVIDIA driver");
        string version = (await File.ReadAllTextAsync(Path.Combine(payload, "version.txt"), cancellation)).Trim();
        string built = (await File.ReadAllTextAsync(Path.Combine(payload, "kernel.txt"), cancellation)).Trim();
        string? have = await InstalledVersion(context, cancellation);
        if (context.Decisions.Install("NVIDIA driver", have, version))
        {
            await RemoveOtherSeries(context, version.Split('.')[0], cancellation);
            await context.Apt.InstallRecorded(Path.Combine(payload, "debs"), context.Records, cancellation);
            context.Records.MarkOwned("driver");
        }

        string loaded = File.Exists("/sys/module/nvidia/version") ? File.ReadAllText("/sys/module/nvidia/version").Trim() : string.Empty;
        if (loaded != version)
        {
            string running = File.ReadAllText("/proc/sys/kernel/osrelease").Trim();
            context.Output.Warn(running == built
                ? "restart the computer to load the driver."
                : $"restart the computer to load the driver. The prebuilt modules are for kernel {built} but this computer runs {running}: the driver only loads with {built}, so start that kernel (pick it in the boot menu) or use a bundle built for {running}.");
        }

        ScriptCommandResult cards = await context.Commands.Run(new() { FileName = "nvidia-smi", Arguments = ["-L"], Check = false }, cancellation);
        if (cards.Success && cards.Output.Contains("GPU"))
        {
            context.Output.Info(cards.Output.Trim());
        }
    }

    /// <inheritdoc />
    public async Task Uninstall(ScriptContext context, CancellationToken cancellation = default)
    {
        if (context.Records.IsOwned("driver"))
        {
            await context.Apt.RemoveAdded(context.Records, cancellation);
            context.Output.Warn("restart the computer to unload the driver (the display falls back to the open nouveau driver).");
        }
        else
        {
            context.Output.Info("the NVIDIA driver was already on this computer and was not installed by this bundle, so it is left in place");
            await context.Apt.RemoveAdded(context.Records, cancellation);
        }
    }

    private async Task RemoveOtherSeries(ScriptContext context, string series, CancellationToken cancellation)
    {
        ScriptCommandResult result = await context.Commands.Run(new() { FileName = "dpkg-query", Arguments = ["-W", "-f", "${db:Status-Status} ${Package}\n", "nvidia-driver-*", "nvidia-kernel-common-*", "nvidia-utils-*", "libnvidia-gl-*"], Check = false }, cancellation);
        IEnumerable<string> others = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split(' ')).Where(fields => fields.Length == 2 && fields[0] == "installed")
            .Select(fields => Regex.Match(fields[1], @"^(?:nvidia-driver|nvidia-kernel-common|nvidia-utils|libnvidia-gl)-([0-9]+)").Groups[1].Value).Where(other => other.Length > 0 && other != series).Distinct();
        foreach (string other in others)
        {
            context.Output.Info($"the NVIDIA {other} driver is installed and the bundle brings the {series} series, which cannot be installed next to it: removing the {other} packages first");
            IReadOnlyList<string> removed = await context.Apt.RemoveInstalled($@"(?:lib)?nvidia-[a-z0-9-]*-{other}(?:-.*)?|xserver-xorg-video-nvidia-{other}|linux-modules-nvidia-{other}-.*", cancellation);
            context.Output.Info($"removed {string.Join(' ', removed)}");
        }
    }

    private async Task<string?> InstalledVersion(ScriptContext context, CancellationToken cancellation)
    {
        ScriptCommandResult result = await context.Commands.Run(new() { FileName = "dpkg-query", Arguments = ["-W", "-f", "${db:Status-Status} ${Package} ${Version}\n", "nvidia-driver-*"], Check = false }, cancellation);
        return result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split(' ')).Where(fields => fields.Length == 3 && fields[0] == "installed")
            .Select(fields => Upstream(fields[2])).OrderBy(version => Version.TryParse(version, out Version? parsed) ? parsed : new Version(0, 0)).LastOrDefault();
    }

    private string Upstream(string version)
    {
        string withoutEpoch = version[(version.IndexOf(':') + 1)..];
        return withoutEpoch.Contains('-') ? withoutEpoch[..withoutEpoch.LastIndexOf('-')] : withoutEpoch;
    }

    private void ReportGraphicsCards(ScriptContext context)
    {
        bool found = false;
        if (Directory.Exists("/sys/bus/pci/devices"))
        {
            foreach (string device in Directory.EnumerateDirectories("/sys/bus/pci/devices"))
            {
                if (Read(device, "vendor") == "0x10de" && Read(device, "class").StartsWith("0x03", StringComparison.Ordinal))
                {
                    string id = Read(device, "device").Replace("0x", string.Empty);
                    found = true;
                    context.Output.Info(a2000Ids.Contains(id) ? $"NVIDIA RTX A2000 found ({device}, device id {id})" : $"NVIDIA GPU found, but it is not an RTX A2000 (device id {id})");
                }
            }
        }

        if (!found)
        {
            context.Output.Warn("no NVIDIA graphics card was found on this computer. The driver is installed anyway and starts working when a card is fitted.");
        }
    }

    private string Read(string device, string file)
        => File.Exists(Path.Combine(device, file)) ? File.ReadAllText(Path.Combine(device, file)).Trim() : string.Empty;
}
