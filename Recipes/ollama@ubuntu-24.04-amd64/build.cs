return await RecipeHost.Run(args, async (build, cancellation) =>
{
    RecipeRelease release = await build.GitHub.Newest("ollama/ollama", @"^v(\d+\.\d+\.\d+)$", [@"^ollama-linux-amd64\.tar\.zst$"], cancellation);
    string version = release.Tag.TrimStart('v');
    await build.Web.Download(release.Assets[0].Url, Path.Combine(build.Payload, $"ollama-{version}-linux-amd64.tar.zst"), release.Assets[0].Hash, cancellation);
    await build.Apt.Download(Path.Combine(build.Payload, "debs"), [], ["zstd"], cancellation);
    build.Component("ollama", version);
});
