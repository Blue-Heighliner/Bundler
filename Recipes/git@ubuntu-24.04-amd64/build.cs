return await RecipeHost.Run(args, async (build, cancellation) =>
{
    IReadOnlyList<DownloadedPackage> packages = await build.Apt.Download(Path.Combine(build.Payload, "debs"), ["git"], [], cancellation);
    foreach (string name in new[] { "git" })
    {
        if (packages.FirstOrDefault(package => package.Name == name) is { } found)
        {
            build.Component(name, found.Version);
        }
    }
});
