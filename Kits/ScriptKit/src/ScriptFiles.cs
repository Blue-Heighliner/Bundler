namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// Writes and removes the configuration files an install owns.
/// </summary>
public interface IScriptFiles
{
    /// <summary>Writes a file unless it already has exactly that text. Missing folders are created.</summary>
    /// <param name="path">The file.</param>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true" /> when the file was written, <see langword="false" /> when it was the same already.</returns>
    bool WriteIfChanged(string path, string text);

    /// <summary>
    /// Puts lines into a file as a block that is marked with the tag, replacing the block of the same tag that is there. Without a file one is created.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="tag">The tag in the marker lines.</param>
    /// <param name="lines">The lines of the block.</param>
    void SetBlock(string path, string tag, IEnumerable<string> lines);

    /// <summary>Removes the block of a tag from a file and leaves the rest as it is.</summary>
    /// <param name="path">The file.</param>
    /// <param name="tag">The tag in the marker lines.</param>
    void RemoveBlock(string path, string tag);

    /// <summary>Finds a program on the search path.</summary>
    /// <param name="name">The program.</param>
    /// <returns>Its full path, or <see langword="null" /> when no folder of the search path has it.</returns>
    string? FindExecutable(string name);

    /// <summary>Tells whether a folder holds any file, in any level below it.</summary>
    /// <param name="path">The folder.</param>
    /// <returns>Whether it exists and has a file.</returns>
    bool HasFiles(string path);

    /// <summary>Deletes a file when it exists.</summary>
    /// <param name="path">The file.</param>
    void Remove(string path);

    /// <summary>Deletes a folder with everything in it when it exists.</summary>
    /// <param name="path">The folder.</param>
    void RemoveTree(string path);

    /// <summary>Deletes a folder when it exists and is empty.</summary>
    /// <param name="path">The folder.</param>
    void RemoveEmpty(string path);

    /// <summary>Deletes a file, a link or a folder with everything in it, whichever the path is.</summary>
    /// <param name="path">The path.</param>
    void RemovePath(string path);

    /// <summary>Deletes the empty folders above a path, nearest first, and stops at the folder given or at the first one that is not empty.</summary>
    /// <param name="path">The path whose parents are cleaned.</param>
    /// <param name="stop">The folder that is kept.</param>
    void RemoveEmptyParents(string path, string stop);

    /// <summary>Deletes a link when it points at a target or into it, and leaves any other link or file.</summary>
    /// <param name="link">The link.</param>
    /// <param name="target">The file or folder it must point at, or into.</param>
    void RemoveLink(string link, string target);

    /// <summary>Puts a file's backup back, when the file still holds the marker that shows an install wrote it.</summary>
    /// <param name="path">The file.</param>
    /// <param name="marker">The text the install put into the file.</param>
    void RestoreBackup(string path, string marker);
}

/// <inheritdoc />
internal sealed class ScriptFiles : IScriptFiles
{
    /// <inheritdoc />
    public bool WriteIfChanged(string path, string text)
    {
        if (File.Exists(path) && File.ReadAllText(path) == text)
        {
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, text);
        return true;
    }

    /// <inheritdoc />
    public void SetBlock(string path, string tag, IEnumerable<string> lines)
    {
        RemoveBlock(path, tag);
        List<string> content = File.Exists(path) ? [.. File.ReadAllLines(path)] : [];
        content.Add($"# bundler {tag} begin");
        content.AddRange(lines);
        content.Add($"# bundler {tag} end");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllLines(path, content);
    }

    /// <inheritdoc />
    public void RemoveBlock(string path, string tag)
    {
        if (!File.Exists(path))
        {
            return;
        }

        List<string> kept = [];
        bool inside = false;
        foreach (string line in File.ReadAllLines(path))
        {
            if (line == $"# bundler {tag} begin")
            {
                inside = true;
            }
            else if (inside)
            {
                inside = line != $"# bundler {tag} end";
            }
            else
            {
                kept.Add(line);
            }
        }

        File.WriteAllLines(path, kept);
    }

    /// <inheritdoc />
    public string? FindExecutable(string name)
        => (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Select(folder => Path.Combine(folder, name)).FirstOrDefault(File.Exists);

    /// <inheritdoc />
    public bool HasFiles(string path)
        => Directory.Exists(path) && Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Any();

    /// <inheritdoc />
    public void Remove(string path)
    {
        if (File.Exists(path) || new FileInfo(path).LinkTarget is not null)
        {
            File.Delete(path);
        }
    }

    /// <inheritdoc />
    public void RemoveTree(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    /// <inheritdoc />
    public void RemovePath(string path)
    {
        if (new FileInfo(path).LinkTarget is not null || File.Exists(path))
        {
            File.Delete(path);
        }
        else if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    /// <inheritdoc />
    public void RemoveEmptyParents(string path, string stop)
    {
        string? parent = Path.GetDirectoryName(path);
        while (parent is not null && parent != stop && parent != "/" && parent.StartsWith(stop, StringComparison.Ordinal) && Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
        {
            Directory.Delete(parent);
            parent = Path.GetDirectoryName(parent);
        }
    }

    /// <inheritdoc />
    public void RemoveLink(string link, string target)
    {
        string? found = new FileInfo(link).LinkTarget;
        if (found is not null && (found == target || found.StartsWith(target.TrimEnd('/') + "/", StringComparison.Ordinal)))
        {
            File.Delete(link);
        }
    }

    /// <inheritdoc />
    public void RestoreBackup(string path, string marker)
    {
        if (File.Exists(path) && File.ReadAllText(path).Contains(marker, StringComparison.Ordinal))
        {
            File.Delete(path);
            if (File.Exists(path + ".bundler.bak"))
            {
                File.Move(path + ".bundler.bak", path);
            }
        }
    }

    /// <inheritdoc />
    public void RemoveEmpty(string path)
    {
        if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
        {
            Directory.Delete(path);
        }
    }
}
