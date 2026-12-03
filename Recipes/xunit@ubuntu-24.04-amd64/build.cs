return await RecipeHost.Run(args, async (build, cancellation) =>
{
    RecipeNuGetResult nuget = await build.NuGet.Mirror(
        new()
        {
            PackageList = await File.ReadAllTextAsync("assets/packages.txt", cancellation),
            Reviewed = File.Exists("assets/reviewed.tsv") ? await File.ReadAllTextAsync("assets/reviewed.tsv", cancellation) : string.Empty,
            Channels = ["10.0", "11.0"],
            TemplatePackages = ["xunit.v3.templates"],
            WarmTemplates = ["xunit3"],
        },
        build.Payload,
        cancellation);
    string[] version2Packages = ["xunit", "xunit.core", "xunit.assert", "xunit.extensibility.core", "xunit.extensibility.execution", "xunit.runner.console", "xunit.runner.utility"];
    foreach (string id in version2Packages.Where(id => Directory.Exists(Path.Combine(build.Payload, "nuget", id))))
    {
        throw new InvalidOperationException($"the xunit 2.x package {id} ended up in the bundle, but this bundle is v3 only. Find out which package depends on it.");
    }


    build.Component("xunit.v3", string.Join(", ", nuget.Versions["xunit.v3"]));
    build.Component("xunit.runner.visualstudio", string.Join(", ", nuget.Versions["xunit.runner.visualstudio"]));
    build.Component("Microsoft.NET.Test.Sdk", string.Join(", ", nuget.Versions["Microsoft.NET.Test.Sdk"]));
    build.Component("coverlet.collector", string.Join(", ", nuget.Versions["coverlet.collector"]));
    build.Component("Moq", string.Join(", ", nuget.Versions["Moq"]));
});
