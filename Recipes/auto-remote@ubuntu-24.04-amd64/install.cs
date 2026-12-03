return await ScriptHost.Run(args, new AutoRemoteScript());

/// <summary>Installs the Auto Remote server and desktop client and sets the server up as a service of every user.</summary>
internal sealed class AutoRemoteScript : IInstallScript
{
    private static readonly int defaultPort = 52679;

    private static readonly int localContext = 16384;

    private static readonly string localModel = "gemma4:26b";

    private static readonly string root = "/opt/auto-remote";

    private static readonly string server = Path.Combine(root, "server", "Markwardt.AutoRemote.Server");

    private static readonly string client = Path.Combine(root, "desktop", "Markwardt.AutoRemote.DesktopClient");

    private static readonly string icon = "/usr/share/icons/hicolor/1024x1024/apps/auto-remote.png";

    private static readonly string desktopEntry = "/usr/share/applications/auto-remote.desktop";

    private static readonly string versionFile = Path.Combine(root, "version.txt");

    private static readonly string unitText = $"""
        [Unit]
        Description=Auto-Remote server

        [Service]
        ExecStart={server} %h/.config/auto-remote/config.json
        WorkingDirectory=%h
        Environment=PATH=%h/.local/bin:/usr/lib/dotnet:%h/.dotnet/tools:/usr/local/bin:/usr/bin:/bin
        Restart=on-failure
        RestartSec=5

        [Install]
        WantedBy=default.target

        """;

    private static readonly string desktopEntryText = $"""
        [Desktop Entry]
        Type=Application
        Name=Auto Remote
        Comment=Auto Remote desktop client
        Exec={client}
        Icon={icon}
        Terminal=false
        Categories=Development;
        StartupWMClass=Markwardt.AutoRemote.DesktopClient

        """;

    private static string EnvironmentText
        => new JsonObject
        {
            ["version"] = 1,
            ["defaultService"] = "Local",
            ["localModels"] = new JsonObject { ["fast"] = localModel, ["balanced"] = localModel, ["strong"] = localModel, ["max"] = localModel },
            ["localContexts"] = new JsonObject { ["fast"] = localContext, ["balanced"] = localContext, ["strong"] = localContext, ["max"] = localContext },
        }.ToJsonString(new() { WriteIndented = true }) + "\n";

    /// <inheritdoc />
    public async Task Install(ScriptContext context, CancellationToken cancellation = default)
    {
        string payload = context.Payload ?? throw new InvalidOperationException("an install needs the payload");
        await context.Apt.InstallRecorded(Path.Combine(payload, "debs"), context.Records, cancellation);
        await context.Commands.Run(new() { FileName = "fc-cache", Arguments = ["-s"], Check = false }, cancellation);
        string bundled = (await File.ReadAllTextAsync(Path.Combine(payload, "version.txt"), cancellation)).Trim();
        context.Output.Step($"Auto Remote {bundled}");
        string? have = File.Exists(versionFile) ? (await File.ReadAllTextAsync(versionFile, cancellation)).Trim() : null;
        if (context.Decisions.Install("Auto Remote", have, bundled))
        {
            await InstallFiles(context, payload, bundled, cancellation);
        }

        context.Output.Step("Server service for each user");
        if (context.Users.Count == 0)
        {
            context.Output.Warn("no normal user accounts found, so no server service was set up. Run the install again after creating one.");
        }

        for (int index = 0; index < context.Users.Count; index++)
        {
            await SetUpUser(context, context.Users[index], index, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Uninstall(ScriptContext context, CancellationToken cancellation = default)
    {
        foreach (string user in context.Records.Lines("service-users"))
        {
            if (HomeOf(context, user) is string home && Directory.Exists(home))
            {
                await RemoveUser(context, user, home, cancellation);
            }
        }

        foreach (string user in context.Records.Lines("linger-users"))
        {
            if (!(await context.Commands.Run(new() { FileName = "loginctl", Arguments = ["disable-linger", user], Check = false }, cancellation)).Success)
            {
                context.Files.Remove(Path.Combine("/var/lib/systemd/linger", user));
            }
        }

        if (context.Records.IsOwned("auto-remote"))
        {
            context.Files.Remove(desktopEntry);
            context.Files.Remove(icon);
            context.Files.RemoveTree(root);
            await context.Commands.Run(new() { FileName = "update-desktop-database", Arguments = ["/usr/share/applications"], Check = false }, cancellation);
        }
        else
        {
            context.Output.Info("Auto Remote was already on this computer and was not installed by this bundle, so it is left in place");
        }

        await context.Apt.RemoveAdded(context.Records, cancellation);
    }

    private async Task InstallFiles(ScriptContext context, string payload, string bundled, CancellationToken cancellation)
    {
        Place(Path.Combine(payload, "server", "Markwardt.AutoRemote.Server"), server, executable: true);
        Place(Path.Combine(payload, "desktop", "Markwardt.AutoRemote.DesktopClient"), client, executable: true);
        Place(Path.Combine(payload, "THIRD-PARTY-NOTICES.txt"), Path.Combine(root, "THIRD-PARTY-NOTICES.txt"), executable: false);
        Place(Path.Combine(payload, "LICENSE"), Path.Combine(root, "LICENSE"), executable: false);
        Place(Path.Combine(payload, "auto-remote.png"), icon, executable: false);
        Directory.CreateDirectory(Path.GetDirectoryName(desktopEntry)!);
        await File.WriteAllTextAsync(desktopEntry, desktopEntryText, cancellation);
        File.SetUnixFileMode(desktopEntry, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        await context.Commands.Run(new() { FileName = "update-desktop-database", Arguments = ["/usr/share/applications"], Check = false }, cancellation);
        await File.WriteAllTextAsync(versionFile, bundled, cancellation);
        context.Records.MarkOwned("auto-remote");
        context.Output.Info($"server {server}, client {client}, app finder entry {desktopEntry}");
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

    private async Task SetUpUser(ScriptContext context, string user, int position, CancellationToken cancellation)
    {
        context.Output.Info($"user {user}");
        string home = context.Home.Home(user);
        await context.Home.MakeDirectory(user, Path.Combine(home, ".local", "share"), cancellation);
        string config = Path.Combine(home, ".config", "auto-remote", "config.json");
        if (File.Exists(config))
        {
            context.Output.Info($"{config} exists, its key and settings are kept");
        }
        else
        {
            await context.Home.Write(user, config, ConfigText(NewKey(), position == 0 ? null : defaultPort + position), cancellation);
            File.SetUnixFileMode(config, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            context.Output.Info($"created {config} with a new key (read it there to connect a client)");
        }

        string environment = Path.Combine(home, ".local", "share", "AutoRemote", "environment.json");
        if (File.Exists(environment))
        {
            context.Output.Info($"{environment} exists, its AI settings are kept");
        }
        else
        {
            await context.Home.Write(user, environment, EnvironmentText, cancellation);
            File.SetUnixFileMode(environment, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            context.Output.Info($"created {environment}: new workspaces run on the local {localModel} model through OpenCode and Ollama");
        }

        string unit = Path.Combine(home, ".config", "systemd", "user", "auto-remote.service");
        if (File.Exists(unit) && await File.ReadAllTextAsync(unit, cancellation) != unitText && !context.Records.Lines("service-users").Contains(user))
        {
            context.Output.Warn($"{unit} is already there and is not the one of this bundle, so it is left alone and no service was set up for {user}");
            return;
        }

        await context.Home.Write(user, unit, unitText, cancellation);
        string wants = Path.Combine(Path.GetDirectoryName(unit)!, "default.target.wants");
        await context.Home.MakeDirectory(user, wants, cancellation);
        string link = Path.Combine(wants, "auto-remote.service");
        if (new FileInfo(link).LinkTarget is null)
        {
            File.CreateSymbolicLink(link, unit);
            await context.Home.Own(user, [link], cancellation);
        }

        context.Records.Add("service-users", user);
        await EnableLinger(context, user, cancellation);
        await Start(context, user, cancellation);
    }

    private async Task EnableLinger(ScriptContext context, string user, CancellationToken cancellation)
    {
        string marker = Path.Combine("/var/lib/systemd/linger", user);
        if (File.Exists(marker))
        {
            return;
        }

        if (!(await context.Commands.Run(new() { FileName = "loginctl", Arguments = ["enable-linger", user], Check = false }, cancellation)).Success)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            await File.WriteAllTextAsync(marker, string.Empty, cancellation);
        }

        context.Records.Add("linger-users", user);
        context.Output.Info($"{user}'s services keep running without a login (linger)");
    }

    private async Task Start(ScriptContext context, string user, CancellationToken cancellation)
    {
        if (!context.Systemd.IsRunning)
        {
            context.Output.Info("systemd is not running here, the server service starts at the next boot");
            return;
        }

        string machine = $"{user}@.host";
        await context.Commands.Run(new() { FileName = "systemctl", Arguments = ["--user", "-M", machine, "daemon-reload"], Check = false }, cancellation);
        if (!(await context.Commands.Run(new() { FileName = "systemctl", Arguments = ["--user", "-M", machine, "restart", "auto-remote.service"], Check = false }, cancellation)).Success)
        {
            context.Output.Warn($"the server service of {user} could not be started now, it starts at the next login or boot");
        }
    }

    private async Task RemoveUser(ScriptContext context, string user, string home, CancellationToken cancellation)
    {
        string machine = $"{user}@.host";
        if (context.Systemd.IsRunning)
        {
            await context.Commands.Run(new() { FileName = "systemctl", Arguments = ["--user", "-M", machine, "disable", "--now", "auto-remote.service"], Check = false }, cancellation);
        }

        string unitFolder = Path.Combine(home, ".config", "systemd", "user");
        context.Files.Remove(Path.Combine(unitFolder, "default.target.wants", "auto-remote.service"));
        context.Files.Remove(Path.Combine(unitFolder, "auto-remote.service"));
        foreach (string folder in new[] { Path.Combine(unitFolder, "default.target.wants"), unitFolder, Path.GetDirectoryName(unitFolder)! })
        {
            context.Files.RemoveEmpty(folder);
        }

        if (context.Systemd.IsRunning)
        {
            await context.Commands.Run(new() { FileName = "systemctl", Arguments = ["--user", "-M", machine, "daemon-reload"], Check = false }, cancellation);
        }

        context.Output.Info($"user {user}: the service is removed; {Path.Combine(home, ".config", "auto-remote", "config.json")} and the data in {Path.Combine(home, ".local", "share", "AutoRemote")} are kept");
    }

    private string? HomeOf(ScriptContext context, string user)
    {
        try
        {
            return context.Home.Home(user);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private string ConfigText(string key, int? port)
    {
        JsonObject config = new() { ["key"] = key };
        if (port is int value && value != defaultPort)
        {
            config["port"] = value;
        }

        return config.ToJsonString(new() { WriteIndented = true }) + "\n";
    }

    private string NewKey()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
}
