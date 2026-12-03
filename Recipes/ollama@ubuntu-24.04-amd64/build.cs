return await RecipeHost.Run(args, async (build, cancellation) =>
{
    RecipeRelease release = await build.GitHub.Newest("ollama/ollama", @"^v(\d+\.\d+\.\d+)$", [@"^ollama-linux-amd64\.tar\.zst$"], cancellation);
    string version = release.Tag.TrimStart('v');
    await build.Web.Download(release.Assets[0].Url, Path.Combine(build.Payload, $"ollama-{version}-linux-amd64.tar.zst"), release.Assets[0].Hash, cancellation);
    string repository = "Markwardt-Labs/Ollama-Control-Panel";
    RecipeRelease panel = await build.GitHub.Newest(repository, @"^v?(\d+\.\d+\.\d+)$", [@"^OllamaControl$", @"^THIRD-PARTY-NOTICES\.txt$"], cancellation);
    string folder = Path.Combine(build.Payload, "control-panel");
    for (int index = 0; index < panel.Assets.Count; index++)
    {
        await build.Web.Download(panel.Assets[index].Url, Path.Combine(folder, new[] { "OllamaControl", "THIRD-PARTY-NOTICES.txt" }[index]), panel.Assets[index].Hash, cancellation);
    }

    await build.Web.Download($"https://raw.githubusercontent.com/{repository}/{panel.Tag}/LICENSE", Path.Combine(folder, "LICENSE"), null, cancellation);
    File.Copy("assets/ollama-control-panel.svg", Path.Combine(folder, "ollama-control-panel.svg"));
    await File.WriteAllTextAsync(Path.Combine(folder, "version.txt"), panel.Tag, cancellation);

    await build.Apt.Download(Path.Combine(build.Payload, "debs"), [], ["zstd", "libx11-6", "libxcursor1", "libxext6", "libxfixes3", "libxi6", "libxrandr2", "libice6", "libsm6", "libfontconfig1", "fontconfig", "pkexec"], cancellation);
    build.Component("ollama", version);
    build.Component("ollama-control-panel", panel.Tag);
});
