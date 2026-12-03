return await RecipeHost.Run(args, async (build, cancellation) =>
{
    IReadOnlyList<DownloadedPackage> packages = await build.Apt.Download(Path.Combine(build.Payload, "debs"), ["xvfb", "xauth", "xdotool", "scrot", "openbox", "cage", "wtype", "wlrctl", "grim", "imagemagick"], [], cancellation);
    foreach (string name in new[] { "xvfb", "xauth", "xdotool", "scrot", "openbox", "cage", "wtype", "wlrctl", "grim", "imagemagick" })
    {
        if (packages.FirstOrDefault(package => package.Name == name) is { } found)
        {
            build.Component(name, found.Version);
        }
    }
});
