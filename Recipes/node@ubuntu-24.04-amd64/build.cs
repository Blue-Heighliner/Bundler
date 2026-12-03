return await RecipeHost.Run(args, async (build, cancellation) =>
{
    JsonNode index = await build.Web.GetJson("https://nodejs.org/dist/index.json", cancellation);
    string version = index.AsArray()
        .Where(node => !node!["version"]!.GetValue<string>().Contains('-') && node["files"]!.AsArray().Any(file => file!.GetValue<string>() == "linux-x64"))
        .Select(node => node!["version"]!.GetValue<string>().TrimStart('v'))
        .OrderBy(found => Version.Parse(found))
        .LastOrDefault() ?? throw new InvalidOperationException("nodejs.org lists no stable Node.js release with a Linux x64 archive");

    string fileName = $"node-v{version}-linux-x64.tar.xz";
    string sums = await build.Web.GetString($"https://nodejs.org/dist/v{version}/SHASUMS256.txt", cancellation);
    string hash = sums.Split('\n')
        .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        .Where(fields => fields.Length == 2 && fields[1].Trim() == fileName)
        .Select(fields => fields[0])
        .FirstOrDefault() ?? throw new InvalidOperationException($"Node.js {version}: no checksum for {fileName}");

    await build.Web.Download($"https://nodejs.org/dist/v{version}/{fileName}", Path.Combine(build.Payload, fileName), $"sha256:{hash}", cancellation);
    build.Component("node", version);
});
