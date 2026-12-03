return await ScriptHost.Run(args, new OllamaScript());

/// <summary>Installs Ollama, runs it as a service only this computer can reach and adds the control panel app.</summary>
internal sealed class OllamaScript : IInstallScript
{
    private static readonly string dropInFolder = "/etc/systemd/system/ollama.service.d";

    private static readonly string panelRoot = "/opt/ollama-control-panel";

    private static readonly string panel = Path.Combine(panelRoot, "OllamaControl");

    private static readonly string panelIcon = Path.Combine(panelRoot, "ollama-control-panel.svg");

    private static readonly string panelEntry = "/usr/share/applications/ollama-control-panel.desktop";

    private static readonly string panelEntryText = $"""
[Desktop Entry]
Type=Application
Name=Ollama Control Panel
Comment=Manage the Ollama service, its models and its settings
Exec={panel}
Icon={panelIcon}
Terminal=false
Categories=Development;
Keywords=ollama;models;ai;llm;
StartupWMClass=OllamaControl
""" + "\n";

    private static readonly string unit = """
[Unit]
Description=Ollama Service
After=network.target

[Service]
ExecStart=/usr/bin/ollama serve
User=ollama
Group=ollama
Restart=always
RestartSec=3

[Install]
WantedBy=multi-user.target
""" + "\n";

    private static readonly string dropIn = """
# Written by the ollama bundle of Bundler.
[Service]
# Local only, no cloud features, one model at a time, kept loaded between agent steps.
Environment="OLLAMA_HOST=127.0.0.1:11434"
Environment="OLLAMA_NO_CLOUD=1"
Environment="OLLAMA_FLASH_ATTENTION=1"
Environment="OLLAMA_MAX_LOADED_MODELS=1"
Environment="OLLAMA_NUM_PARALLEL=1"
Environment="OLLAMA_KEEP_ALIVE=30m"
# On a machine with an NVIDIA GPU, wait until the driver answers so Ollama does not start in CPU-only mode.
ExecStartPre=-/bin/sh -c 'lspci -nn 2>/dev/null | grep -qi "[[]10de:" && for i in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15; do nvidia-smi -L >/dev/null 2>&1 && exit 0; sleep 2; done; exit 0'
""" + "\n";

    /// <inheritdoc />
    public async Task Install(ScriptContext context, CancellationToken cancellation = default)
    {
        string payload = context.Payload ?? throw new InvalidOperationException("an install needs the payload");
        await context.Apt.InstallRecorded(Path.Combine(payload, "debs"), context.Records, cancellation);
        await InstallPanel(context, Path.Combine(payload, "control-panel"), cancellation);

        string archive = Directory.EnumerateFiles(payload, "ollama-*-linux-amd64.tar.zst").First();
        string bundled = context.Decisions.VersionIn(Path.GetFileName(archive)) ?? throw new InvalidOperationException("the archive name has no version");
        string? existing = context.Files.FindExecutable("ollama");
        string? have = null;
        if (existing is not null)
        {
            ScriptCommandResult result = await context.Commands.Run(new() { FileName = existing, Arguments = ["--version"], Check = false }, cancellation);
            have = context.Decisions.VersionIn(result.Output + result.Error);
        }

        string prefix = existing is null ? "/usr" : Path.GetDirectoryName(Path.GetDirectoryName(existing))!;
        bool changed = false;
        if (context.Decisions.Install("Ollama", have, bundled))
        {
            await context.Commands.Run(new() { FileName = "tar", Arguments = ["--zstd", "-xf", archive, "-C", prefix] }, cancellation);
            context.Records.MarkOwned("ollama");
            context.Records.Write("ollama-prefix", prefix);
            changed = true;
        }

        string binary = have is null || changed ? Path.Combine(prefix, "bin", "ollama") : existing!;
        await context.Accounts.EnsureUser("ollama", "/usr/share/ollama", cancellation: cancellation);
        await context.Accounts.Join("ollama", ["render", "video"], cancellation);

        changed |= context.Files.WriteIfChanged("/etc/systemd/system/ollama.service", unit.Replace("ExecStart=/usr/bin/ollama", $"ExecStart={binary}", StringComparison.Ordinal));
        changed |= context.Files.WriteIfChanged(Path.Combine(dropInFolder, "zz-bundler.conf"), dropIn);
        if (!context.Systemd.IsRunning)
        {
            context.Output.Info("systemd is not running here, the Ollama service will start at the next boot");
            return;
        }

        await context.Systemd.Reload(cancellation);
        await context.Systemd.Control("enable", "ollama", cancellation);
        await context.Systemd.Control(changed ? "restart" : "start", "ollama", cancellation);
        for (int attempt = 0; attempt < 30 && !(await context.Commands.Run(new() { FileName = binary, Arguments = ["list"], Check = false }, cancellation)).Success; attempt++)
        {
            await Task.Delay(TimeSpan.FromSeconds(1), cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Uninstall(ScriptContext context, CancellationToken cancellation = default)
    {
        await UninstallPanel(context, cancellation);
        await context.Systemd.Control("disable --now", "ollama", cancellation);
        context.Files.Remove("/etc/systemd/system/ollama.service");
        context.Files.Remove(Path.Combine(dropInFolder, "zz-bundler.conf"));
        context.Files.RemoveEmpty(dropInFolder);
        await context.Systemd.Reload(cancellation);
        if (!context.Records.IsOwned("ollama"))
        {
            context.Output.Info("Ollama was already on this computer and was not installed by this bundle, so it is left in place");
        }
        else
        {
            string prefix = context.Records.Read("ollama-prefix")?.Trim() ?? "/usr";
            context.Files.Remove(Path.Combine(prefix, "bin", "ollama"));
            context.Files.RemoveTree(Path.Combine(prefix, "lib", "ollama"));
            string models = "/usr/share/ollama/.ollama/models";
            if (context.Files.HasFiles(Path.Combine(models, "manifests")) || context.Files.HasFiles(Path.Combine(models, "manifests-v2")))
            {
                context.Output.Warn("Ollama models are still in /usr/share/ollama (the ollama user is kept). Delete that folder by hand if you do not need them.");
            }
            else
            {
                await context.Accounts.Remove("ollama", cancellation);
                context.Files.RemoveTree("/usr/share/ollama");
            }
        }

        await context.Apt.RemoveAdded(context.Records, cancellation);
    }

    private async Task InstallPanel(ScriptContext context, string source, CancellationToken cancellation = default)
    {
        // The window aborts on its first start without a font cache.
        await context.Commands.Run(new() { FileName = "fc-cache", Arguments = ["-s"], Check = false }, cancellation);
        string bundled = (await File.ReadAllTextAsync(Path.Combine(source, "version.txt"), cancellation)).Trim();
        context.Output.Step($"Ollama Control Panel {bundled}");
        string versionFile = Path.Combine(panelRoot, "version.txt");
        string? have = File.Exists(versionFile) ? (await File.ReadAllTextAsync(versionFile, cancellation)).Trim() : null;
        if (!context.Decisions.Install("Ollama Control Panel", have, bundled))
        {
            return;
        }

        Place(Path.Combine(source, "OllamaControl"), panel, executable: true);
        foreach (string name in new[] { "LICENSE", "THIRD-PARTY-NOTICES.txt", "ollama-control-panel.svg", "version.txt" })
        {
            Place(Path.Combine(source, name), Path.Combine(panelRoot, name), executable: false);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(panelEntry)!);
        await File.WriteAllTextAsync(panelEntry, panelEntryText, cancellation);
        File.SetUnixFileMode(panelEntry, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        await context.Commands.Run(new() { FileName = "update-desktop-database", Arguments = ["/usr/share/applications"], Check = false }, cancellation);
        context.Records.MarkOwned("control-panel");
        context.Output.Info($"app {panel}, app finder entry {panelEntry}");
    }

    private async Task UninstallPanel(ScriptContext context, CancellationToken cancellation = default)
    {
        if (context.Records.IsOwned("control-panel"))
        {
            context.Files.Remove(panelEntry);
            context.Files.RemoveTree(panelRoot);
            await context.Commands.Run(new() { FileName = "update-desktop-database", Arguments = ["/usr/share/applications"], Check = false }, cancellation);
        }
        else if (File.Exists(panel))
        {
            context.Output.Info("Ollama Control Panel was already on this computer and was not installed by this bundle, so it is left in place");
        }

        string settings = Path.Combine(dropInFolder, "zz-ollama-control-panel.conf");
        if (File.Exists(settings))
        {
            context.Output.Warn($"the service settings made in Ollama Control Panel are still in {settings} and apply again when Ollama is installed again. Delete that file if you do not want that.");
        }
    }

    private void Place(string source, string destination, bool executable)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        string temporary = destination + ".new";
        File.Copy(source, temporary, overwrite: true);
        UnixFileMode read = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
        File.SetUnixFileMode(temporary, executable ? read | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute : read);
        File.Move(temporary, destination, overwrite: true);
    }
}
