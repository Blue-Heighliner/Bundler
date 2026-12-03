return await RecipeHost.Run(args, async (build, cancellation) =>
{
    RecipeNuGetResult nuget = await build.NuGet.Mirror(
        new()
        {
            PackageList = await File.ReadAllTextAsync("assets/packages.txt", cancellation),
            Reviewed = File.Exists("assets/reviewed.tsv") ? await File.ReadAllTextAsync("assets/reviewed.tsv", cancellation) : string.Empty,
            Channels = ["10.0", "11.0"],
        },
        build.Payload,
        cancellation);
    IReadOnlyList<DownloadedPackage> packages = await build.Apt.Download(Path.Combine(build.Payload, "debs"), ["sqlitebrowser"], [], cancellation);
    build.Component("Microsoft.Data.Sqlite", string.Join(", ", nuget.Versions["Microsoft.Data.Sqlite"]));
    build.Component("SQLitePCLRaw.core", string.Join(", ", nuget.Versions["SQLitePCLRaw.core"]));
    build.Component("System.Data.SQLite", string.Join(", ", nuget.Versions["System.Data.SQLite"]));
    build.Component("sqlite-net-pcl", string.Join(", ", nuget.Versions["sqlite-net-pcl"]));
    build.Component("sqlitebrowser", packages.First(package => package.Name == "sqlitebrowser").Version);
});
