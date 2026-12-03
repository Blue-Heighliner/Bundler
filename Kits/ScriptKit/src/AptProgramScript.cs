namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// The install script of a bundle that is only Ubuntu packages, which it carries in <c>debs</c> in its payload.
/// </summary>
/// <param name="programs">The packages whose installed versions are reported after the install.</param>
public sealed class AptProgramScript(IReadOnlyList<string> programs) : IInstallScript
{
    /// <inheritdoc />
    public async Task Install(ScriptContext context, CancellationToken cancellation = default)
    {
        string payload = context.Payload ?? throw new InvalidOperationException("an install needs the payload");
        await context.Apt.InstallRecorded(Path.Combine(payload, "debs"), context.Records, cancellation);
        foreach (string program in programs)
        {
            context.Output.Info($"{program} {await context.Apt.InstalledVersion(program, cancellation) ?? throw new InvalidOperationException($"{program} is not installed after the install")}");
        }
    }

    /// <inheritdoc />
    public Task Uninstall(ScriptContext context, CancellationToken cancellation = default)
        => context.Apt.RemoveAdded(context.Records, cancellation);
}
