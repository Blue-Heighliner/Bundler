return await ScriptHost.Run(args, new GodotScript());

/// <summary>Installs Godot with its export templates and adds its packages to the offline NuGet feed.</summary>
internal sealed class GodotScript : IInstallScript
{
    private static readonly string root = "/opt/godot";

    /// <inheritdoc />
    public async Task Install(ScriptContext context, CancellationToken cancellation = default)
    {
        string payload = context.Payload ?? throw new InvalidOperationException("an install needs the payload");
        await context.Apt.InstallRecorded(Path.Combine(payload, "debs"), context.Records, cancellation);
        string version = (await File.ReadAllTextAsync(Path.Combine(payload, "version.txt"), cancellation)).Trim();
        context.Output.Step($"Godot {version}");
        ScriptCommandResult existing = await context.Commands.Run(new() { FileName = "godot", Arguments = ["--headless", "--version"], Check = false }, cancellation);
        string? have = existing.Success ? context.Decisions.VersionIn(existing.Output.Split('\n')[0]) : null;
        if (context.Decisions.Install("Godot", have, version))
        {
            await InstallEditor(context, payload, version, cancellation);
        }

        context.Output.Step("Godot NuGet packages");
        context.Feed.Add(Path.Combine(payload, "nuget"), context.Records);
        context.Output.Info((await context.Commands.Run(new() { FileName = "godot", Arguments = ["--headless", "--version"], Check = false }, cancellation)).Output.Split('\n')[0].Trim());
    }

    /// <inheritdoc />
    public async Task Uninstall(ScriptContext context, CancellationToken cancellation = default)
    {
        if (context.Records.IsOwned("godot"))
        {
            string templates = context.Records.Read("templates-version")?.Trim() ?? string.Empty;
            foreach (string user in context.Users.Where(user => Directory.Exists(context.Home.Home(user))))
            {
                if (templates.Length > 0)
                {
                    context.Files.Remove(Path.Combine(context.Home.Home(user), ".local", "share", "godot", "export_templates", templates));
                }
            }

            context.Files.Remove("/usr/local/bin/godot");
            context.Files.Remove("/usr/share/applications/godot.desktop");
            context.Files.RemoveTree(root);
        }
        else
        {
            context.Output.Info("Godot was already on this computer and was not installed by this bundle, so it is left in place");
        }

        context.Feed.Remove(context.Records);
        await context.Apt.RemoveAdded(context.Records, cancellation);
    }

    private async Task InstallEditor(ScriptContext context, string payload, string version, CancellationToken cancellation)
    {
        string editor = Directory.EnumerateFiles(Path.Combine(payload, "godot"), "Godot_v*_mono_linux_x86_64.zip").First();
        string templates = Directory.EnumerateFiles(Path.Combine(payload, "godot"), "Godot_v*_export_templates.tpz").First();
        string destination = Path.Combine(root, version);
        Directory.CreateDirectory(root);
        string temporary = Path.Combine(root, ".unpack");
        context.Files.RemoveTree(temporary);

        ZipFile.ExtractToDirectory(editor, temporary);
        context.Files.RemoveTree(destination);
        Directory.Move(Directory.EnumerateDirectories(temporary).First(), destination);
        Directory.Delete(temporary, recursive: true);
        Readable(destination);
        string binary = Directory.EnumerateFiles(destination, "Godot_v*_mono_linux.x86_64").First();
        File.SetUnixFileMode(binary, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        context.Files.Remove("/usr/local/bin/godot");
        File.CreateSymbolicLink("/usr/local/bin/godot", binary);
        await File.WriteAllTextAsync(
            "/usr/share/applications/godot.desktop",
            "[Desktop Entry]\nName=Godot Engine\nGenericName=Game engine\nComment=2D and 3D game engine with C# support\nExec=/usr/local/bin/godot %f\nIcon=applications-games\nTerminal=false\nType=Application\nMimeType=application/x-godot-project;\nCategories=Development;IDE;\nStartupWMClass=Godot\n",
            cancellation);
        foreach (string other in Directory.EnumerateDirectories(root).Where(other => other != destination && other != Path.Combine(root, "export_templates")))
        {
            Directory.Delete(other, recursive: true);
        }

        context.Output.Step("Export templates");
        string templateVersion = ReadTemplateVersion(templates);
        string templateRoot = Path.Combine(root, "export_templates");
        Directory.CreateDirectory(templateRoot);
        foreach (string other in Directory.EnumerateDirectories(templateRoot).Where(other => Path.GetFileName(other) != templateVersion))
        {
            Directory.Delete(other, recursive: true);
        }

        string templateFolder = Path.Combine(templateRoot, templateVersion);
        context.Files.RemoveTree(templateFolder);
        ZipFile.ExtractToDirectory(templates, temporary);
        Directory.Move(Path.Combine(temporary, "templates"), templateFolder);
        Directory.Delete(temporary, recursive: true);
        Readable(templateRoot);
        context.Records.Write("templates-version", templateVersion);
        foreach (string user in context.Users)
        {
            await LinkTemplates(context, user, templateRoot, templateVersion, cancellation);
        }

        context.Records.MarkOwned("godot");
    }

    private async Task LinkTemplates(ScriptContext context, string user, string templateRoot, string templateVersion, CancellationToken cancellation)
    {
        string folder = Path.Combine(context.Home.Home(user), ".local", "share", "godot", "export_templates");
        await context.Home.MakeDirectory(user, folder, cancellation);
        foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
        {
            if (new FileInfo(entry).LinkTarget is string target && target.StartsWith(templateRoot + "/", StringComparison.Ordinal))
            {
                context.Files.Remove(entry);
            }
        }

        string link = Path.Combine(folder, templateVersion);
        File.CreateSymbolicLink(link, Path.Combine(templateRoot, templateVersion));
        await context.Home.Own(user, [link], cancellation);
    }

    private string ReadTemplateVersion(string templates)
    {
        using ZipArchive zip = ZipFile.OpenRead(templates);
        using StreamReader reader = new((zip.GetEntry("templates/version.txt") ?? throw new InvalidOperationException("the export templates file has no version.txt")).Open());
        return reader.ReadToEnd().Trim();
    }

    private void Readable(string folder)
    {
        foreach (string entry in Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories))
        {
            UnixFileMode current = File.GetUnixFileMode(entry);
            File.SetUnixFileMode(entry, current | UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead | (Directory.Exists(entry) ? UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute : UnixFileMode.None));
        }
    }
}
