namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// Works in the home folders of the normal users of the computer, with the files made theirs.
/// </summary>
public interface IScriptUsers
{
    /// <summary>Finds the home folder of a user.</summary>
    /// <param name="user">The user.</param>
    /// <returns>The folder.</returns>
    /// <exception cref="InvalidOperationException">There is no such user.</exception>
    string Home(string user);

    /// <summary>Creates a folder and the missing ones above it, each owned by the user.</summary>
    /// <param name="user">The user.</param>
    /// <param name="directory">The folder.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>A task that completes when the folders exist.</returns>
    Task MakeDirectory(string user, string directory, CancellationToken cancellation = default);

    /// <summary>Makes files and folders owned by a user, as far as they exist.</summary>
    /// <param name="user">The user.</param>
    /// <param name="paths">The files and folders.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>A task that completes when it is done.</returns>
    Task Own(string user, IEnumerable<string> paths, CancellationToken cancellation = default);

    /// <summary>Writes a file for a user, creating the folders above it.</summary>
    /// <param name="user">The user.</param>
    /// <param name="path">The file.</param>
    /// <param name="text">The text.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>A task that completes when the file is written.</returns>
    Task Write(string user, string path, string text, CancellationToken cancellation = default);

    /// <summary>Sets keys in a JSON file of a user.</summary>
    /// <param name="user">The user.</param>
    /// <param name="path">The file.</param>
    /// <param name="updates">The keys and values.</param>
    /// <param name="skipWhenPresent">A key that, when the file has it, leaves the file alone.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>A task that completes when it is done.</returns>
    Task SetJson(string user, string path, JsonObject updates, string? skipWhenPresent = null, CancellationToken cancellation = default);

    /// <summary>Removes keys that an install set from a JSON file of a user.</summary>
    /// <param name="user">The user.</param>
    /// <param name="path">The file.</param>
    /// <param name="expected">The keys and values the install set.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>A task that completes when it is done.</returns>
    Task UnsetJson(string user, string path, JsonObject expected, CancellationToken cancellation = default);

    /// <summary>Runs a program as a user, in that user's home.</summary>
    /// <param name="user">The user.</param>
    /// <param name="fileName">The program.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="check">Whether a failure throws.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The result.</returns>
    Task<ScriptCommandResult> RunAs(string user, string fileName, IReadOnlyList<string> arguments, bool check = true, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class ScriptUsers(ICommandRunner runner, IScriptJson json, string passwd = "/etc/passwd") : IScriptUsers
{
    /// <inheritdoc />
    public string Home(string user)
    {
        foreach (string line in File.ReadLines(passwd))
        {
            string[] fields = line.Split(':');
            if (fields.Length >= 6 && fields[0] == user)
            {
                return fields[5];
            }
        }

        throw new InvalidOperationException($"no such user: {user}");
    }

    /// <inheritdoc />
    public async Task MakeDirectory(string user, string directory, CancellationToken cancellation = default)
    {
        List<string> missing = [];
        string? current = directory;
        while (current is not null && !Directory.Exists(current))
        {
            missing.Insert(0, current);
            current = Path.GetDirectoryName(current);
        }

        foreach (string folder in missing)
        {
            Directory.CreateDirectory(folder);
            await Own(user, [folder], cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Own(string user, IEnumerable<string> paths, CancellationToken cancellation = default)
    {
        string[] existing = [.. paths.Where(path => File.Exists(path) || Directory.Exists(path))];
        if (existing.Length > 0)
        {
            await runner.Run(new() { FileName = "chown", Arguments = ["-h", $"{user}:", .. existing] }, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Write(string user, string path, string text, CancellationToken cancellation = default)
    {
        await MakeDirectory(user, Path.GetDirectoryName(path)!, cancellation);
        await File.WriteAllTextAsync(path, text, cancellation);
        await Own(user, [path], cancellation);
    }

    /// <inheritdoc />
    public async Task SetJson(string user, string path, JsonObject updates, string? skipWhenPresent = null, CancellationToken cancellation = default)
    {
        await MakeDirectory(user, Path.GetDirectoryName(path)!, cancellation);
        json.Set(path, updates, skipWhenPresent);
        await Own(user, [path, path + ".bundler.bak"], cancellation);
    }

    /// <inheritdoc />
    public async Task UnsetJson(string user, string path, JsonObject expected, CancellationToken cancellation = default)
    {
        if (json.Unset(path, expected))
        {
            await Own(user, [path, path + ".bundler.bak"], cancellation);
        }
    }

    /// <inheritdoc />
    public Task<ScriptCommandResult> RunAs(string user, string fileName, IReadOnlyList<string> arguments, bool check = true, CancellationToken cancellation = default)
        => runner.Run(
            new()
            {
                FileName = "runuser",
                Arguments = ["-u", user, "--", "env", $"HOME={Home(user)}", "DOTNET_CLI_TELEMETRY_OPTOUT=1", "DOTNET_NOLOGO=1", fileName, .. arguments],
                WorkingDirectory = "/",
                Check = check,
            },
            cancellation);
}
