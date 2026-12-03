namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// Controls systemd services. Everything is skipped quietly when systemd is not what runs the computer (a chroot, a container), so an install
/// can finish there; the services start at the next boot.
/// </summary>
public interface ISystemd
{
    /// <summary>Gets whether systemd runs this computer.</summary>
    bool IsRunning { get; }

    /// <summary>Makes systemd read the unit files again.</summary>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>A task that completes when it is done.</returns>
    Task Reload(CancellationToken cancellation = default);

    /// <summary>Runs <c>systemctl</c> for a service.</summary>
    /// <param name="verb">What to do, such as <c>enable</c>, <c>restart</c> or <c>disable --now</c>.</param>
    /// <param name="service">The service.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>A task that completes when it is done.</returns>
    Task Control(string verb, string service, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Systemd(ICommandRunner runner, string runFolder = "/run/systemd/system") : ISystemd
{
    /// <inheritdoc />
    public bool IsRunning => Directory.Exists(runFolder);

    /// <inheritdoc />
    public async Task Reload(CancellationToken cancellation = default)
    {
        if (IsRunning)
        {
            await runner.Run(new() { FileName = "systemctl", Arguments = ["daemon-reload"], Check = false }, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Control(string verb, string service, CancellationToken cancellation = default)
    {
        if (IsRunning)
        {
            await runner.Run(new() { FileName = "systemctl", Arguments = [.. verb.Split(' '), service], Check = false }, cancellation);
        }
    }
}
