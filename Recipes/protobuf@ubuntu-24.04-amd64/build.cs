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

    build.Component("protobuf-net", string.Join(", ", nuget.Versions["protobuf-net"]));
});
