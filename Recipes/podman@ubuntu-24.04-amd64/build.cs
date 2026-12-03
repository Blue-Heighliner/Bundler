return await RecipeHost.Run(args, async (build, cancellation) =>
{
    IReadOnlyList<DownloadedPackage> packages = await build.Apt.Download(Path.Combine(build.Payload, "debs"), ["podman"], ["uidmap", "passt", "slirp4netns", "aardvark-dns", "catatonit", "dbus-user-session"], cancellation);
    foreach (string name in new[] { "podman", "conmon", "crun", "netavark", "aardvark-dns", "passt", "golang-github-containers-common" })
    {
        if (packages.FirstOrDefault(package => package.Name == name) is { } found)
        {
            build.Component(name, found.Version);
        }
    }
});
