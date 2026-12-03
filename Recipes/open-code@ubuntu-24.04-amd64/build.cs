return await RecipeHost.Run(args, async (build, cancellation) =>
{
    string repository = "anomalyco/opencode";
    RecipeRelease release = await build.GitHub.Newest(repository, @"^v(2\.\d+\.\d+)$", [@"^opencode-linux-x64-baseline\.tar\.gz$"], cancellation);
    string version = release.Tag.TrimStart('v');
    await build.Web.Download(release.Assets[0].Url, Path.Combine(build.Payload, $"opencode-{version}-linux-x64-baseline.tar.gz"), release.Assets[0].Hash, cancellation);
    await build.Web.Download($"https://raw.githubusercontent.com/{repository}/{release.Tag}/LICENSE", Path.Combine(build.Payload, "LICENSE"), null, cancellation);
    build.Component("open-code", version);
});
