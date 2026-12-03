return await ScriptHost.Run(args, new VsCodeScript());

/// <summary>Installs VS Code with its extensions and sets it up to work offline for every user.</summary>
internal sealed class VsCodeScript : IInstallScript
{
    private static readonly JsonObject clineState = new()
    {
        ["welcomeViewCompleted"] = true,
        ["telemetrySetting"] = "disabled",
        ["actModeApiProvider"] = "ollama",
        ["planModeApiProvider"] = "ollama",
        ["ollamaBaseUrl"] = "http://127.0.0.1:11434",
    };

    private static readonly JsonObject clineSettings = new() { ["telemetryOptOut"] = true, ["autoUpdateEnabled"] = false };

    /// <inheritdoc />
    public async Task Install(ScriptContext context, CancellationToken cancellation = default)
    {
        string payload = context.Payload ?? throw new InvalidOperationException("an install needs the payload");
        context.Output.Step("Ubuntu packages");
        await context.Commands.Run(new() { FileName = "debconf-set-selections", Input = "code code/add-microsoft-repo boolean false\n" }, cancellation);
        await context.Apt.InstallRecorded(Path.Combine(payload, "debs"), context.Records, cancellation);

        context.Output.Step("git defaults");
        await context.Commands.Run(new() { FileName = "git", Arguments = ["config", "--system", "init.defaultBranch", "main"] }, cancellation);
        await context.Commands.Run(new() { FileName = "git", Arguments = ["config", "--system", "core.editor", "code --wait"] }, cancellation);

        context.Output.Step("VS Code and Cline settings for each user");
        string extensionFolder = Path.Combine(context.Records.Directory, "extensions");
        context.Files.RemoveTree(extensionFolder);
        Directory.CreateDirectory(extensionFolder);
        foreach (string file in Directory.EnumerateFiles(Path.Combine(payload, "extensions")))
        {
            File.Copy(file, Path.Combine(extensionFolder, Path.GetFileName(file)), overwrite: true);
        }

        string dotnetBin = context.Files.FindExecutable("dotnet") ?? "/usr/share/dotnet/dotnet";
        string settings = File.ReadAllText(Path.Combine(payload, "vscode-settings.json")).Replace("/usr/share/dotnet/dotnet", dotnetBin, StringComparison.Ordinal);
        context.Records.Write("vscode-settings.json", settings);
        context.Records.Write("cline-rules", File.ReadAllText(Path.Combine(payload, "offline-dotnet.md")));
        if (context.Users.Count == 0)
        {
            context.Output.Warn("no normal user accounts found, so no VS Code settings were written. Run the install again after creating one.");
        }

        DirectoryInfo staged = Directory.CreateTempSubdirectory("bundler-vsix-");
        try
        {
            File.SetUnixFileMode(staged.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            foreach (string file in Directory.EnumerateFiles(extensionFolder, "*.vsix"))
            {
                string copy = Path.Combine(staged.FullName, Path.GetFileName(file));
                File.Copy(file, copy);
                File.SetUnixFileMode(copy, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            }

            foreach (string user in context.Users)
            {
                await SetUpUser(context, payload, user, settings, staged.FullName, cancellation);
            }
        }
        finally
        {
            staged.Delete(recursive: true);
        }
    }

    /// <inheritdoc />
    public async Task Uninstall(ScriptContext context, CancellationToken cancellation = default)
    {
        string settings = context.Records.Read("vscode-settings.json") ?? "{}";
        IReadOnlyList<string> installed = [.. ExtensionRows(context.Records.Directory).Select(row => row.Id)];
        foreach (string user in context.Users.Where(user => Directory.Exists(context.Home.Home(user))))
        {
            string home = context.Home.Home(user);
            IReadOnlyList<string> owned = context.Records.Lines($"extensions-owned-{user}");
            context.Output.Info($"user {user}");
            foreach (string id in installed.Reverse().Where(owned.Contains))
            {
                await context.Home.RunAs(user, "code", ["--uninstall-extension", id], false, cancellation);
                string extensions = Path.Combine(home, ".vscode", "extensions");
                if (Directory.Exists(extensions))
                {
                    foreach (string folder in Directory.EnumerateDirectories(extensions, $"{id}-*").Where(folder => char.IsDigit(Path.GetFileName(folder)[id.Length + 1])))
                    {
                        context.Files.RemoveTree(folder);
                    }
                }
            }

            await context.Home.UnsetJson(user, Path.Combine(home, ".config", "Code", "User", "settings.json"), (JsonObject)JsonNode.Parse(settings)!, cancellation);
            await context.Home.UnsetJson(user, Path.Combine(home, ".cline", "data", "globalState.json"), clineState, cancellation);
            await context.Home.UnsetJson(user, Path.Combine(home, ".cline", "data", "settings", "global-settings.json"), clineSettings, cancellation);
            string rules = Path.Combine(home, "Documents", "Cline", "Rules", "offline-dotnet.md");
            if (File.Exists(rules) && File.ReadAllText(rules) == context.Records.Read("cline-rules"))
            {
                context.Files.Remove(rules);
            }
            else if (File.Exists(rules))
            {
                context.Output.Info($"{rules} was changed, so it is kept");
            }
        }

        await UnsetGit(context, "init.defaultBranch", "main", cancellation);
        await UnsetGit(context, "core.editor", "code --wait", cancellation);
        await context.Apt.RemoveAdded(context.Records, cancellation);
    }

    private async Task UnsetGit(ScriptContext context, string key, string value, CancellationToken cancellation)
    {
        if (context.Files.FindExecutable("git") is null)
        {
            return;
        }

        ScriptCommandResult current = await context.Commands.Run(new() { FileName = "git", Arguments = ["config", "--system", "--get", key], Check = false }, cancellation);
        if (current.Success && current.Output.Trim() == value)
        {
            await context.Commands.Run(new() { FileName = "git", Arguments = ["config", "--system", "--unset", key], Check = false }, cancellation);
        }
    }

    private IEnumerable<(string Id, string Version, string File)> ExtensionRows(string recordsFolder)
    {
        string table = Path.Combine(recordsFolder, "extensions", "extensions.tsv");
        return File.Exists(table) ? File.ReadAllLines(table).Select(line => line.Split('\t')).Where(fields => fields.Length == 3).Select(fields => (fields[0], fields[1], fields[2])) : [];
    }

    private async Task SetUpUser(ScriptContext context, string payload, string user, string settings, string stagedExtensions, CancellationToken cancellation)
    {
        context.Output.Info($"user {user}");
        string home = context.Home.Home(user);
        await context.Home.SetJson(user, Path.Combine(home, ".config", "Code", "User", "settings.json"), (JsonObject)JsonNode.Parse(settings)!, cancellation: cancellation);
        await context.Home.SetJson(user, Path.Combine(home, ".cline", "data", "globalState.json"), clineState, "actModeApiProvider", cancellation);
        await context.Home.SetJson(user, Path.Combine(home, ".cline", "data", "settings", "global-settings.json"), clineSettings, cancellation: cancellation);
        string rules = Path.Combine(home, "Documents", "Cline", "Rules", "offline-dotnet.md");
        string text = File.ReadAllText(Path.Combine(payload, "offline-dotnet.md"));
        if (File.Exists(rules) && File.ReadAllText(rules) != text)
        {
            context.Output.Warn($"{rules} is already there with other content, so it is left as it is");
        }
        else
        {
            await context.Home.Write(user, rules, text, cancellation);
        }

        string listed = (await context.Home.RunAs(user, "code", ["--list-extensions", "--show-versions"], false, cancellation)).Output;
        foreach ((string id, string version, string file) in ExtensionRows(context.Records.Directory))
        {
            string? have = listed.Split('\n').Where(line => line.StartsWith(id + "@", StringComparison.OrdinalIgnoreCase)).Select(line => line[(id.Length + 1)..].Trim()).FirstOrDefault();
            if (context.Decisions.Install($"VS Code extension {id} for {user}", have, version))
            {
                await context.Home.RunAs(user, "code", ["--install-extension", Path.Combine(stagedExtensions, file), "--force"], false, cancellation);
                context.Records.Add($"extensions-owned-{user}", id);
            }
        }

        string present = (await context.Home.RunAs(user, "code", ["--list-extensions"], false, cancellation)).Output;
        foreach ((string id, _, _) in ExtensionRows(context.Records.Directory).Where(row => !present.Contains(row.Id, StringComparison.OrdinalIgnoreCase)))
        {
            context.Output.Warn($"the VS Code extension {id} is not installed for {user}");
        }
    }
}
