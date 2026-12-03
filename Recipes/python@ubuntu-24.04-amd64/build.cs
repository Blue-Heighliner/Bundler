return await RecipeHost.Run(args, async (build, cancellation) =>
{
    JsonNode release = await build.Web.GetJson("https://api.github.com/repos/astral-sh/python-build-standalone/releases/latest", cancellation);
    Regex pattern = new(@"^cpython-(?<version>[0-9]+\.[0-9]+\.[0-9]+)\+[0-9]+-x86_64-unknown-linux-gnu-install_only\.tar\.gz$");
    JsonNode newest = release["assets"]!.AsArray()
        .Where(node => pattern.IsMatch(node!["name"]!.GetValue<string>()))
        .OrderBy(node => Version.Parse(pattern.Match(node!["name"]!.GetValue<string>()).Groups["version"].Value))
        .LastOrDefault() ?? throw new InvalidOperationException("python-build-standalone: the latest release has no stable CPython archive for Linux x64");

    string name = newest["name"]!.GetValue<string>();
    string hash = newest["digest"]?.GetValue<string>() ?? throw new InvalidOperationException($"python-build-standalone: GitHub states no checksum for {name}");
    await build.Web.Download(newest["browser_download_url"]!.GetValue<string>(), Path.Combine(build.Payload, name), hash, cancellation);
    build.Component("python", pattern.Match(name).Groups["version"].Value);
});
