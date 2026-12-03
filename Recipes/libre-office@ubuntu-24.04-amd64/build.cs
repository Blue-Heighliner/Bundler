return await RecipeHost.Run(args, async (build, cancellation) =>
{
    IReadOnlyList<DownloadedPackage> packages = await build.Apt.Download(Path.Combine(build.Payload, "debs"), ["libreoffice-writer", "libreoffice-calc", "libreoffice-impress", "libreoffice-draw", "libreoffice-math", "libreoffice-base"], ["libreoffice-sdbc-firebird", "libreoffice-script-provider-python", "libreoffice-lightproof-en"], cancellation);
    foreach (string name in new[] { "libreoffice-writer", "libreoffice-calc", "libreoffice-impress", "libreoffice-draw", "libreoffice-math", "libreoffice-base" })
    {
        if (packages.FirstOrDefault(package => package.Name == name) is { } found)
        {
            build.Component(name, found.Version);
        }
    }
});
