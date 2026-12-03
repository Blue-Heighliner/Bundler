namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// The install script of a program that comes as one archive in the payload: it goes into <c>/opt/&lt;folder&gt;/&lt;version&gt;</c> and its commands
/// are linked into <c>/usr/local/bin</c>. The version is the one in the archive's file name.
/// </summary>
/// <param name="name">The program as it is named in the log.</param>
/// <param name="folder">The folder under <c>/opt</c>.</param>
/// <param name="archivePattern">A file pattern for the archive in the payload.</param>
/// <param name="commands">Makes the links from the version: name in <c>/usr/local/bin</c> and path in the version folder.</param>
/// <param name="check">The command and arguments that are run at the end to report what is installed.</param>
/// <param name="strip">How many folders at the top of the archive to drop.</param>
/// <param name="probe">The command that prints the version of a copy of the program anywhere on the computer, or <see langword="null" /> to go by the program's own folder.</param>
/// <param name="home">The folder the programs go into.</param>
public sealed class ArchiveToolScript(string name, string folder, string archivePattern, Func<string, IReadOnlyDictionary<string, string>> commands, IReadOnlyList<IReadOnlyList<string>> check, int strip = 1, IReadOnlyList<string>? probe = null, string home = "/opt") : IInstallScript
{
    /// <inheritdoc />
    public async Task Install(ScriptContext context, CancellationToken cancellation = default)
    {
        string payload = context.Payload ?? throw new InvalidOperationException("an install needs the payload");
        string archive = Directory.EnumerateFiles(payload, archivePattern, SearchOption.AllDirectories).FirstOrDefault() ?? throw new InvalidOperationException($"the bundle holds no {archivePattern}");
        string bundled = new ToolVersions().Find(Path.GetFileName(archive));
        string root = Path.Combine(home, folder);
        string? have = context.Tools.InstalledVersion(root);
        if (probe is not null)
        {
            ScriptCommandResult found = await context.Commands.Run(new() { FileName = probe[0], Arguments = [.. probe.Skip(1)], Check = false }, cancellation);
            have = found.Success ? context.Decisions.VersionIn(found.Output + found.Error) : null;
        }

        if (context.Decisions.Install(name, have, bundled))
        {
            await context.Tools.Install(context.Records, archive, root, bundled, commands(bundled), strip, cancellation);
            string license = Path.Combine(payload, "LICENSE");
            if (File.Exists(license))
            {
                File.Copy(license, Path.Combine(root, bundled, "LICENSE"), overwrite: true);
            }
        }

        foreach (IReadOnlyList<string> command in check)
        {
            ScriptCommandResult result = await context.Commands.Run(new() { FileName = command[0], Arguments = [.. command.Skip(1)], Check = false }, cancellation);
            context.Output.Info(result.Success ? result.Output.Trim() : $"{command[0]} did not run: {result.Error.Trim()}");
        }
    }

    /// <inheritdoc />
    public Task Uninstall(ScriptContext context, CancellationToken cancellation = default)
    {
        if (!context.Records.IsOwned("tool"))
        {
            context.Output.Info($"{name} was already on this computer and was not installed by this bundle, so it is left in place");
        }

        context.Tools.Uninstall(context.Records);
        return Task.CompletedTask;
    }
}
