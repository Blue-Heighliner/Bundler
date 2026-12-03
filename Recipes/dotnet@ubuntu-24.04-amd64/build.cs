return await RecipeHost.Run(args, async (build, cancellation) =>
{
    IReadOnlyList<RecipeDotNetRelease> releases = await build.DotNet.Releases(["10.0", "11.0"], cancellation);
    foreach (RecipeDotNetRelease release in releases)
    {
        await build.DotNet.Download(release, Path.Combine(build.Payload, "dotnet", release.FileName), cancellation);
    }

    string icu = (await build.Apt.FindAll(@"libicu[0-9]+", cancellation)).LastOrDefault() ?? throw new InvalidOperationException("could not find the ICU library in the Ubuntu 24.04 archive");
    string ssl = (await build.Apt.FindAll(@"libssl[0-9]+(t64)?", cancellation)).LastOrDefault() ?? throw new InvalidOperationException("could not find the OpenSSL library in the Ubuntu 24.04 archive");
    await build.Apt.Download(Path.Combine(build.Payload, "debs"), [], ["ca-certificates", "tzdata", "zlib1g", "libstdc++6", "libgcc-s1", icu, ssl], cancellation);

    await build.NuGet.Mirror(
        new()
        {
            PackageList = await File.ReadAllTextAsync("assets/packages.txt", cancellation),
            Reviewed = File.Exists("assets/reviewed.tsv") ? await File.ReadAllTextAsync("assets/reviewed.tsv", cancellation) : string.Empty,
            Channels = ["10.0", "11.0"],
            WarmTemplates = ["console", "classlib", "worker", "webapi", "web", "mvc", "razor", "blazor", "grpc"],
        },
        build.Payload,
        cancellation);

    build.Component("dotnet-10", releases[0].Version);
    build.Component("dotnet-11", releases[1].Version);
    build.Component("nuget-feed", "net10.0, net11.0");
});
