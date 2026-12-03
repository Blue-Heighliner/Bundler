namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// Creates and removes the system users and groups a service runs as.
/// </summary>
public interface ISystemAccounts
{
    /// <summary>Creates a system user with a group of the same name when they do not exist.</summary>
    /// <param name="name">The user and group.</param>
    /// <param name="home">The home folder.</param>
    /// <param name="createHome">Whether the home folder is created (a service that keeps its data elsewhere does not need it).</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns><see langword="true" /> when the user was created now.</returns>
    Task<bool> EnsureUser(string name, string home, bool createHome = true, CancellationToken cancellation = default);

    /// <summary>Adds a user to the groups that exist among those named.</summary>
    /// <param name="user">The user.</param>
    /// <param name="groups">The groups; the ones this computer does not have are skipped.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>A task that completes when it is done.</returns>
    Task Join(string user, IReadOnlyList<string> groups, CancellationToken cancellation = default);

    /// <summary>Removes a user, and the group of the same name when it is left.</summary>
    /// <param name="name">The user.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>A task that completes when it is done.</returns>
    Task Remove(string name, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class SystemAccounts(ICommandRunner runner) : ISystemAccounts
{
    /// <inheritdoc />
    public async Task<bool> EnsureUser(string name, string home, bool createHome = true, CancellationToken cancellation = default)
    {
        if (!(await Try("getent", ["group", name], cancellation)).Success)
        {
            await runner.Run(new() { FileName = "groupadd", Arguments = ["-r", name] }, cancellation);
        }

        if ((await Try("id", [name], cancellation)).Success)
        {
            return false;
        }

        await runner.Run(new() { FileName = "useradd", Arguments = ["-r", "-g", name, "-d", home, createHome ? "-m" : "-M", "-s", "/usr/sbin/nologin", name] }, cancellation);
        return true;
    }

    /// <inheritdoc />
    public async Task Join(string user, IReadOnlyList<string> groups, CancellationToken cancellation = default)
    {
        foreach (string group in groups)
        {
            if ((await Try("getent", ["group", group], cancellation)).Success)
            {
                await Try("usermod", ["-aG", group, user], cancellation);
            }
        }
    }

    /// <inheritdoc />
    public async Task Remove(string name, CancellationToken cancellation = default)
    {
        await Try("userdel", [name], cancellation);
        if ((await Try("getent", ["group", name], cancellation)).Success)
        {
            await Try("groupdel", [name], cancellation);
        }
    }

    private Task<ScriptCommandResult> Try(string fileName, IReadOnlyList<string> arguments, CancellationToken cancellation)
        => runner.Run(new() { FileName = fileName, Arguments = arguments, Check = false }, cancellation);
}
