return await RecipeHost.Run(args, async (build, cancellation) =>
{
    IReadOnlyList<DownloadedPackage> packages = await build.Apt.Download(Path.Combine(build.Payload, "debs"), ["krita"], [], cancellation);
    foreach (string name in new[] { "krita", "krita-data" })
    {
        if (packages.FirstOrDefault(package => package.Name == name) is { } found)
        {
            build.Component(name, found.Version);
        }
    }
});
