namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// Puts a program that comes as one archive into a folder of its own, <c>/opt/&lt;program&gt;/&lt;version&gt;</c>, and links its commands into
/// <c>/usr/local/bin</c>, so versions sit side by side and an uninstall takes out exactly what was put there.
/// </summary>
public interface IToolSetup
{
    /// <summary>Finds the newest version that is installed in a program's folder.</summary>
    /// <param name="root">The folder of the program, such as <c>/opt/node</c>.</param>
    /// <returns>The version, or <see langword="null" /> when there is none.</returns>
    string? InstalledVersion(string root);

    /// <summary>
    /// Unpacks an archive into the folder of a version (dropping the folder the archive has at its top) and links commands to files in
    /// it. A command that exists already and is not a link into the program's folder is left alone and reported.
    /// </summary>
    /// <param name="records">The records of the install, which note what was put where.</param>
    /// <param name="archive">The archive.</param>
    /// <param name="root">The folder of the program.</param>
    /// <param name="version">The version.</param>
    /// <param name="commands">The links to make: name in <c>/usr/local/bin</c> and path inside the version folder. A command whose file is not in the archive is skipped.</param>
    /// <param name="strip">How many folders at the top of the archive to drop.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>A task that completes when the version is in place.</returns>
    Task Install(IScriptRecords records, string archive, string root, string version, IReadOnlyDictionary<string, string> commands, int strip = 1, CancellationToken cancellation = default);

    /// <summary>
    /// Removes the links and the version folder that <see cref="Install" /> made, and the program's folder when it is empty then.
    /// </summary>
    /// <param name="records">The records of the install.</param>
    void Uninstall(IScriptRecords records);
}

/// <inheritdoc />
internal sealed class ToolSetup(ICommandRunner runner, IToolVersions versions, IScriptOutput output, string binaries = "/usr/local/bin") : IToolSetup
{
    /// <inheritdoc />
    public string? InstalledVersion(string root)
        => Directory.Exists(root)
            ? Directory.EnumerateDirectories(root).Select(Path.GetFileName).OfType<string>().Where(name => !name.EndsWith(".partial", StringComparison.Ordinal) && char.IsDigit(name[0]))
                .OrderBy(name => name, Comparer<string>.Create(versions.Compare)).LastOrDefault()
            : null;

    /// <inheritdoc />
    public async Task Install(IScriptRecords records, string archive, string root, string version, IReadOnlyDictionary<string, string> commands, int strip = 1, CancellationToken cancellation = default)
    {
        string folder = Path.Combine(root, version);
        string partial = folder + ".partial";
        Directory.CreateDirectory(root);
        if (Directory.Exists(partial))
        {
            Directory.Delete(partial, recursive: true);
        }

        Directory.CreateDirectory(partial);
        await runner.Run(new() { FileName = "tar", Arguments = ["-xf", archive, "-C", partial, $"--strip-components={strip}", "--no-same-owner"] }, cancellation);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        Directory.Move(partial, folder);
        records.Write("tool-folder", folder);
        records.MarkOwned("tool");
        output.Info($"unpacked into {folder}");

        Directory.CreateDirectory(binaries);
        foreach ((string name, string inside) in commands)
        {
            if (!File.Exists(Path.Combine(folder, inside)))
            {
                output.Info($"{name} is not in this version, so no command {name} is linked");
                continue;
            }

            string link = Path.Combine(binaries, name);
            string? existing = new FileInfo(link).LinkTarget;
            if ((File.Exists(link) || existing is not null) && !(existing is not null && existing.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
            {
                output.Warn($"{link} is already there and is not a link into {root}, so it is left alone and {name} stays what it was");
                continue;
            }

            DeleteIfPresent(link);
            File.CreateSymbolicLink(link, Path.Combine(folder, inside));
            records.Add("links", link);
        }
    }

    /// <inheritdoc />
    public void Uninstall(IScriptRecords records)
    {
        string? folder = records.Read("tool-folder")?.Trim();
        if (folder is null)
        {
            return;
        }

        foreach (string link in records.Lines("links"))
        {
            string? target = new FileInfo(link).LinkTarget;
            if (target is not null && target.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                File.Delete(link);
            }
        }

        if (!records.IsOwned("tool") || !Directory.Exists(folder))
        {
            return;
        }

        Directory.Delete(folder, recursive: true);
        string root = Path.GetDirectoryName(folder)!;
        if (Directory.Exists(root) && !Directory.EnumerateFileSystemEntries(root).Any())
        {
            Directory.Delete(root);
        }
    }

    private void DeleteIfPresent(string path)
    {
        if (Directory.Exists(Path.GetDirectoryName(path)))
        {
            File.Delete(path);
        }
    }
}
