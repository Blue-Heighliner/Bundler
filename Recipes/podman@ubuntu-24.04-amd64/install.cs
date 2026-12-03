return await ScriptHost.Run(args, new PodmanScript());

/// <summary>Installs Podman and gives users the subordinate ids rootless containers need.</summary>
internal sealed class PodmanScript : IInstallScript
{
    /// <inheritdoc />
    public async Task Install(ScriptContext context, CancellationToken cancellation = default)
    {
        string payload = context.Payload ?? throw new InvalidOperationException("an install needs the payload");
        await context.Apt.InstallRecorded(Path.Combine(payload, "debs"), context.Records, cancellation);
        foreach (string user in context.Users)
        {
            await GiveRange(context, user, cancellation);
        }

        context.Output.Info((await context.Commands.Run(new() { FileName = "podman", Arguments = ["--version"] }, cancellation)).Output.Trim());
    }

    /// <inheritdoc />
    public async Task Uninstall(ScriptContext context, CancellationToken cancellation = default)
    {
        foreach (string line in context.Records.Lines("subids"))
        {
            string[] parts = line.Split(' ');
            if (parts.Length == 2 && int.TryParse(parts[1], out int start))
            {
                await context.Commands.Run(new() { FileName = "usermod", Arguments = ["--del-subuids", $"{start}-{start + 65535}", "--del-subgids", $"{start}-{start + 65535}", parts[0]], Check = false }, cancellation);
            }
        }

        await context.Apt.RemoveAdded(context.Records, cancellation);
        context.Output.Warn("container images and volumes of each user stay in ~/.local/share/containers; delete that folder if you do not need them.");
    }

    private async Task GiveRange(ScriptContext context, string user, CancellationToken cancellation)
    {
        if (HasRange("/etc/subuid", user) && HasRange("/etc/subgid", user))
        {
            return;
        }

        long start = new[] { "/etc/subuid", "/etc/subgid" }.Where(File.Exists).SelectMany(File.ReadAllLines)
            .Select(line => line.Split(':')).Where(fields => fields.Length == 3 && long.TryParse(fields[1], out _) && long.TryParse(fields[2], out _))
            .Select(fields => long.Parse(fields[1]) + long.Parse(fields[2])).Append(100000).Max();
        await context.Commands.Run(new() { FileName = "usermod", Arguments = ["--add-subuids", $"{start}-{start + 65535}", "--add-subgids", $"{start}-{start + 65535}", user] }, cancellation);
        context.Records.Add("subids", $"{user} {start}");
        context.Output.Info($"{user} got the subordinate id range {start}-{start + 65535}");
    }

    private bool HasRange(string file, string user)
        => File.Exists(file) && File.ReadLines(file).Any(line => line.StartsWith(user + ":", StringComparison.Ordinal));
}
