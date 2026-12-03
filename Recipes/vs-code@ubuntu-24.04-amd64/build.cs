return await RecipeHost.Run(args, async (build, cancellation) =>
{
    JsonNode release = await build.Web.GetJson("https://update.code.visualstudio.com/api/update/linux-deb-x64/stable/latest", cancellation);
    string version = release["productVersion"]!.GetValue<string>();
    string deb = Path.Combine(build.Payload, "code-deb", $"code_{version}_amd64.deb");
    await build.Web.Download(release["url"]!.GetValue<string>(), deb, "sha256:" + release["sha256hash"]!.GetValue<string>().ToLowerInvariant(), cancellation);

    build.Output.Step("VS Code extensions");
    IReadOnlyList<RecipeExtension> extensions = await build.Marketplace.Fetch(Path.Combine(build.Payload, "extensions"), ["ms-dotnettools.csharp", "ms-dotnettools.vscode-dotnet-runtime", "mhutchie.git-graph", "saoudrizwan.claude-dev"], cancellation);

    await build.Apt.Download(Path.Combine(build.Payload, "debs"), [deb], ["ca-certificates", "xdg-utils"], cancellation);
    File.Delete(deb);
    Directory.Delete(Path.GetDirectoryName(deb)!);
    File.Copy("assets/vscode-settings.json", Path.Combine(build.Payload, "vscode-settings.json"));
    File.Copy("assets/offline-dotnet.md", Path.Combine(build.Payload, "offline-dotnet.md"));

    build.Component("vs-code", version);
    foreach (RecipeExtension extension in extensions)
    {
        build.Component(extension.Id, extension.Version);
    }
});
