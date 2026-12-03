return await RecipeHost.Run(args, async (build, cancellation) =>
{
    IReadOnlyList<DownloadedPackage> packages = await build.Apt.Download(Path.Combine(build.Payload, "debs"), ["gimp"], [], cancellation);
    build.Component("gimp", packages.First(package => package.Name == "gimp").Version);
});
