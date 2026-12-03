namespace BlueHeighliner.Bundler.ScriptKit;

/// <summary>
/// The install script of a bundle of NuGet packages: it adds them to the offline feed that the dotnet bundle set up, installs the
/// template packs it carries for every user, and installs the Debian packages it carries, if any.
/// </summary>
/// <param name="templatePackages">The template packs in <c>templates</c> of the payload.</param>
public sealed class NuGetBundleScript(IReadOnlyList<string> templatePackages) : IInstallScript
{
    /// <inheritdoc />
    public async Task Install(ScriptContext context, CancellationToken cancellation = default)
    {
        string payload = context.Payload ?? throw new InvalidOperationException("an install needs the payload");
        if (!context.Feed.Exists)
        {
            throw new InvalidOperationException("the offline NuGet feed is missing (install the dotnet bundle first)");
        }

        context.Output.Step("Adding packages to the offline NuGet feed");
        (int added, int total) = context.Feed.Add(Path.Combine(payload, "nuget"), context.Records);
        context.Output.Info($"{added} new package versions added, {total - added} were already in the feed (older versions are kept)");
        string licenses = Path.Combine(payload, "nuget-licenses.tsv");
        if (File.Exists(licenses))
        {
            string table = Path.Combine(context.Feed.Directory, "LICENSES.tsv");
            string[] known = File.Exists(table) ? File.ReadAllLines(table) : [];
            File.AppendAllLines(table, File.ReadAllLines(licenses).Where(line => line.Length > 0 && !known.Contains(line)));
        }

        if (Directory.Exists(Path.Combine(payload, "debs")))
        {
            context.Output.Step("Ubuntu packages");
            await context.Apt.InstallRecorded(Path.Combine(payload, "debs"), context.Records, cancellation);
        }

        await InstallTemplates(context, payload, cancellation);
    }

    /// <inheritdoc />
    public async Task Uninstall(ScriptContext context, CancellationToken cancellation = default)
    {
        foreach (string line in context.Records.Lines("templates-owned"))
        {
            string[] parts = line.Split(' ', 2);
            if (parts.Length == 2)
            {
                await context.Home.RunAs(parts[0], "dotnet", ["new", "uninstall", parts[1]], false, cancellation);
            }
        }

        context.Feed.Remove(context.Records);
        await context.Apt.RemoveAdded(context.Records, cancellation);
    }

    private async Task InstallTemplates(ScriptContext context, string payload, CancellationToken cancellation)
    {
        if (templatePackages.Count == 0)
        {
            return;
        }

        string kept = Path.Combine(context.Records.Directory, "templates");
        Directory.CreateDirectory(kept);
        foreach (string file in Directory.EnumerateFiles(Path.Combine(payload, "templates"), "*.nupkg"))
        {
            File.Copy(file, Path.Combine(kept, Path.GetFileName(file)), overwrite: true);
        }

        foreach (string id in templatePackages)
        {
            string version = TemplateVersion(Path.Combine(payload, "templates"), id) ?? string.Empty;
            string file = Path.Combine(kept, $"{id}.{version}.nupkg");
            foreach (string user in context.Users)
            {
                string? have = await context.Feed.TemplateVersion(user, id, cancellation);
                if (!context.Decisions.Install($"dotnet templates {id} for {user}", have, version))
                {
                    continue;
                }

                if (await context.Feed.InstallTemplate(user, file, cancellation))
                {
                    context.Records.Add("templates-owned", $"{user} {id}");
                }
                else
                {
                    context.Output.Warn($"could not install the template pack {id} for {user}");
                }
            }
        }
    }

    private string? TemplateVersion(string directory, string id)
    {
        string? file = Directory.Exists(directory) ? Directory.EnumerateFiles(directory, $"{id}.*.nupkg").Select(Path.GetFileNameWithoutExtension).FirstOrDefault(name => char.IsDigit(name![id.Length + 1])) : null;
        return file?[(id.Length + 1)..];
    }
}
