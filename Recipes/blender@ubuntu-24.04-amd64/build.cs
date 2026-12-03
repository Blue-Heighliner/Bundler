return await RecipeHost.Run(args, async (build, cancellation) =>
{
    string releases = "https://download.blender.org/release/";
    string listing = await build.Web.GetString(releases, cancellation);
    List<string> series = Regex.Matches(listing, @"href=""(Blender\d+\.\d+)/""").Select(match => match.Groups[1].Value).Distinct().OrderByDescending(name => Version.Parse(name["Blender".Length..])).ToList();
    foreach (string folder in series.Select(name => $"{releases}{name}/"))
    {
        string index = await build.Web.GetString(folder, cancellation);
        string? version = Regex.Matches(index, @"href=""blender-(\d+\.\d+\.\d+)-linux-x64\.tar\.xz""").Select(match => match.Groups[1].Value).Distinct().OrderByDescending(found => Version.Parse(found)).FirstOrDefault();
        if (version is null)
        {
            continue;
        }

        string fileName = $"blender-{version}-linux-x64.tar.xz";
        string sums = await build.Web.GetString($"{folder}blender-{version}.sha256", cancellation);
        string hash = sums.Split('\n')
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(fields => fields.Length == 2 && fields[1].TrimStart('*') == fileName)
            .Select(fields => fields[0])
            .FirstOrDefault() ?? throw new InvalidOperationException($"Blender {version}: no checksum for {fileName}");

        await build.Web.Download(folder + fileName, Path.Combine(build.Payload, fileName), $"sha256:{hash}", cancellation);
        await build.Apt.Download(Path.Combine(build.Payload, "debs"), [], ["xz-utils", "libx11-6", "libxi6", "libxxf86vm1", "libxfixes3", "libxrender1", "libxkbcommon0", "libsm6", "libice6", "libgl1", "libegl1", "libwayland-client0", "libwayland-cursor0", "libwayland-egl1", "libdecor-0-0", "libdbus-1-3", "libfontconfig1"], cancellation);
        build.Component("blender", version);
        return;
    }

    throw new InvalidOperationException("no Blender release with a Linux x64 archive was found");
});
