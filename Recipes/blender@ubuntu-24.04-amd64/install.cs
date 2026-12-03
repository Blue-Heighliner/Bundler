return await ScriptHost.Run(args, new BlenderScript());

/// <summary>Installs Blender into <c>/opt/blender</c> with its command and menu entry.</summary>
internal sealed class BlenderScript : IInstallScript
{
    private static readonly string root = "/opt/blender";

    /// <inheritdoc />
    public async Task Install(ScriptContext context, CancellationToken cancellation = default)
    {
        string payload = context.Payload ?? throw new InvalidOperationException("an install needs the payload");
        await context.Apt.InstallRecorded(Path.Combine(payload, "debs"), context.Records, cancellation);
        string archive = Directory.EnumerateFiles(payload, "blender-*-linux-x64.tar.xz").First();
        string version = new Regex(@"[0-9]+(\.[0-9]+)+").Match(Path.GetFileName(archive)).Value;
        ScriptCommandResult existing = await context.Commands.Run(new() { FileName = "blender", Arguments = ["--version"], Check = false }, cancellation);
        string? have = existing.Success ? context.Decisions.VersionIn(existing.Output.Split('\n')[0]) : null;
        if (context.Decisions.Install("Blender", have, version))
        {
            await context.Tools.Install(context.Records, archive, root, version, new Dictionary<string, string> { ["blender"] = "blender" }, cancellation: cancellation);
            string desktop = "/usr/share/applications/blender.desktop";
            await File.WriteAllTextAsync(
                desktop,
                $"[Desktop Entry]\nName=Blender\nGenericName=3D modeler\nComment=3D modeling, animation, rendering and more\nExec=/usr/local/bin/blender %f\nIcon={root}/{version}/blender.svg\nTerminal=false\nType=Application\nMimeType=application/x-blender;\nCategories=Graphics;3DGraphics;\nStartupWMClass=Blender\n",
                cancellation);
            context.Records.Add("files", desktop);
            foreach (string other in Directory.EnumerateDirectories(root).Where(other => Path.GetFileName(other) != version))
            {
                Directory.Delete(other, recursive: true);
            }
        }

        ScriptCommandResult now = await context.Commands.Run(new() { FileName = "blender", Arguments = ["--version"], Check = false }, cancellation);
        context.Output.Info(now.Output.Split('\n')[0]);
    }

    /// <inheritdoc />
    public async Task Uninstall(ScriptContext context, CancellationToken cancellation = default)
    {
        if (!context.Records.IsOwned("tool"))
        {
            context.Output.Info("Blender was already on this computer and was not installed by this bundle, so it is left in place");
        }

        foreach (string file in context.Records.Lines("files"))
        {
            File.Delete(file);
        }

        context.Tools.Uninstall(context.Records);
        await context.Apt.RemoveAdded(context.Records, cancellation);
    }
}
