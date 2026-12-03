return await RecipeHost.Run(args, async (build, cancellation) =>
{
    RecipeNuGetResult nuget = await build.NuGet.Mirror(
        new()
        {
            PackageList = await File.ReadAllTextAsync("assets/packages.txt", cancellation),
            Reviewed = File.Exists("assets/reviewed.tsv") ? await File.ReadAllTextAsync("assets/reviewed.tsv", cancellation) : string.Empty,
            Channels = ["10.0", "11.0"],
            TemplatePackages = ["Avalonia.Templates"],
            TemplateStrip = ["AvaloniaUI.DiagnosticsSupport"],
            TemplateStripCalls = ["WithDeveloperTools", "AttachDeveloperTools"],
            WarmTemplates = ["avalonia.app", "avalonia.mvvm"],
        },
        build.Payload,
        cancellation);

    build.Component("Avalonia", string.Join(", ", nuget.Versions["Avalonia"]));
    build.Component("CommunityToolkit.Mvvm", string.Join(", ", nuget.Versions["CommunityToolkit.Mvvm"]));
    build.Component("Tmds.DBus.Protocol", string.Join(", ", nuget.Versions["Tmds.DBus.Protocol"]));
    build.Component("xunit.v3", string.Join(", ", nuget.Versions["xunit.v3"]));
    build.Component("Avalonia.Templates", nuget.Templates["Avalonia.Templates"]);
});
