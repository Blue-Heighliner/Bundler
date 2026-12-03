namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// The offline NuGet feed of the computer: a folder that the bundles of NuGet packages add to, which the NuGet settings of the machine
/// and of every user point at. Versions that two bundles share are removed only with the last of them.
/// </summary>
public interface INuGetFeed
{
    /// <summary>Gets the folder of the feed.</summary>
    string Directory { get; }

    /// <summary>Gets whether the feed folder exists.</summary>
    bool Exists { get; }

    /// <summary>
    /// Copies the package versions of a folder into the feed that it does not have yet. Added ones are recorded as <c>nuget-added</c>,
    /// ones that were there already as <c>nuget-shared</c>.
    /// </summary>
    /// <param name="source">The folder with <c>id/version</c> folders.</param>
    /// <param name="records">The records of the install.</param>
    /// <returns>How many versions were added and how many the folder held.</returns>
    (int Added, int Total) Add(string source, IScriptRecords records);

    /// <summary>Writes a NuGet settings file whose only source is the feed.</summary>
    /// <param name="path">The file.</param>
    void WriteConfig(string path);

    /// <summary>Finds the version of a template pack that a user has installed.</summary>
    /// <param name="user">The user.</param>
    /// <param name="id">The template pack.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The version, or <see langword="null" /> when the user does not have it.</returns>
    Task<string?> TemplateVersion(string user, string id, CancellationToken cancellation = default);

    /// <summary>Installs a template pack for a user, from a copy the user can read.</summary>
    /// <param name="user">The user.</param>
    /// <param name="nupkg">The package file.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>Whether it worked.</returns>
    Task<bool> InstallTemplate(string user, string nupkg, CancellationToken cancellation = default);

    /// <summary>
    /// Removes what an install added to the feed. A version another bundle shares goes to that bundle's own record instead and stays.
    /// </summary>
    /// <param name="records">The records of the install.</param>
    void Remove(IScriptRecords records);
}

/// <inheritdoc />
internal sealed class NuGetFeed(IScriptUsers users, string directory = "/opt/bundler/nuget-feed") : INuGetFeed
{
    private readonly string recordFile = "nuget-added";

    private readonly string sharedFile = "nuget-shared";

    string INuGetFeed.Directory => directory;

    /// <inheritdoc />
    public bool Exists => System.IO.Directory.Exists(directory);

    /// <inheritdoc />
    public (int Added, int Total) Add(string source, IScriptRecords records)
    {
        System.IO.Directory.CreateDirectory(directory);
        int added = 0;
        string[] packages = [.. System.IO.Directory.EnumerateFiles(source, "*.nupkg", SearchOption.AllDirectories).Select(path => Path.GetDirectoryName(path)!).Distinct()];
        foreach (string package in packages)
        {
            string relative = Path.GetRelativePath(source, package).Replace('\\', '/');
            string target = Path.Combine(directory, relative);
            if (System.IO.Directory.Exists(target) && System.IO.Directory.EnumerateFiles(target, "*.nupkg").Any())
            {
                if (!records.Lines(recordFile).Contains(relative))
                {
                    records.Add(sharedFile, relative);
                }

                continue;
            }

            System.IO.Directory.CreateDirectory(target);
            foreach (string file in System.IO.Directory.EnumerateFiles(package))
            {
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
            }

            records.Add(recordFile, relative);
            added++;
        }

        MakeReadable(directory);
        return (added, packages.Length);
    }

    /// <inheritdoc />
    public void WriteConfig(string path)
    {
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(
            path,
            $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<!-- bundler: restore uses only the offline feed on this computer. Remove this file or add sources to change that. -->\n<configuration>\n  <packageSources>\n    <clear />\n    <add key=\"bundler\" value=\"{directory}\" />\n  </packageSources>\n</configuration>\n");
    }

    /// <inheritdoc />
    public async Task<string?> TemplateVersion(string user, string id, CancellationToken cancellation = default)
    {
        ScriptCommandResult result = await users.RunAs(user, "dotnet", ["new", "uninstall"], false, cancellation);
        bool found = false;
        foreach (string raw in result.Output.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Equals(id, StringComparison.OrdinalIgnoreCase))
            {
                found = true;
            }
            else if (found && line.StartsWith("Version:", StringComparison.OrdinalIgnoreCase))
            {
                return line["Version:".Length..].Trim();
            }
            else if (found && line.Length == 0)
            {
                found = false;
            }
        }

        return null;
    }

    /// <inheritdoc />
    public async Task<bool> InstallTemplate(string user, string nupkg, CancellationToken cancellation = default)
    {
        DirectoryInfo staged = System.IO.Directory.CreateTempSubdirectory("bundler-template-");
        try
        {
            string copy = Path.Combine(staged.FullName, Path.GetFileName(nupkg));
            File.Copy(nupkg, copy);
            if (OperatingSystem.IsLinux())
            {
                File.SetUnixFileMode(staged.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
                File.SetUnixFileMode(copy, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            }

            return (await users.RunAs(user, "dotnet", ["new", "install", copy, "--force"], false, cancellation)).Success;
        }
        finally
        {
            staged.Delete(recursive: true);
        }
    }

    /// <inheritdoc />
    public void Remove(IScriptRecords records)
    {
        foreach (string relative in records.Lines(recordFile))
        {
            if (HandOver(relative, records))
            {
                continue;
            }

            string target = Path.Combine(directory, relative);
            if (System.IO.Directory.Exists(target))
            {
                System.IO.Directory.Delete(target, recursive: true);
            }

            string? parent = Path.GetDirectoryName(target);
            if (parent is not null && System.IO.Directory.Exists(parent) && !System.IO.Directory.EnumerateFileSystemEntries(parent).Any())
            {
                System.IO.Directory.Delete(parent);
            }
        }
    }

    private bool HandOver(string relative, IScriptRecords records)
    {
        string own = Path.GetFullPath(records.Directory);
        string? root = Path.GetDirectoryName(own.TrimEnd(Path.DirectorySeparatorChar));
        if (root is null || !System.IO.Directory.Exists(root))
        {
            return false;
        }

        foreach (string other in System.IO.Directory.EnumerateDirectories(root).Where(other => Path.GetFullPath(other) != own).Order(StringComparer.Ordinal))
        {
            string shared = Path.Combine(other, sharedFile);
            if (File.Exists(shared) && File.ReadAllLines(shared).Contains(relative))
            {
                File.AppendAllLines(Path.Combine(other, recordFile), [relative]);
                File.WriteAllLines(shared, File.ReadAllLines(shared).Where(line => line != relative));
                return true;
            }
        }

        return false;
    }

    private void MakeReadable(string folder)
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        foreach (string entry in System.IO.Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories))
        {
            File.SetUnixFileMode(entry, System.IO.Directory.Exists(entry)
                ? UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute
                : UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }
    }
}
