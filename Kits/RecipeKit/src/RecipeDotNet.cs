namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// A .NET SDK release.
/// </summary>
/// <param name="Channel">The channel, such as <c>10.0</c>.</param>
/// <param name="Version">The SDK version.</param>
/// <param name="Runtime">The runtime version that comes with it.</param>
/// <param name="Url">Where the Linux x64 tarball is.</param>
/// <param name="Hash">The checksum Microsoft states, as <c>sha512:HEX</c>.</param>
/// <param name="FileName">The name the tarball gets in a bundle.</param>
public sealed record RecipeDotNetRelease(string Channel, string Version, string Runtime, string Url, string Hash, string FileName);

/// <summary>
/// Finds .NET SDKs and runs them on the build computer.
/// </summary>
public interface IRecipeDotNet
{
    /// <summary>Finds the newest SDK of each channel.</summary>
    /// <param name="channels">The channels, such as <c>10.0</c> and <c>11.0</c>.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>One release per channel, in the order asked for.</returns>
    /// <exception cref="InvalidOperationException">A channel is not in active or maintenance support or has no Linux x64 SDK.</exception>
    Task<IReadOnlyList<RecipeDotNetRelease>> Releases(IReadOnlyList<string> channels, CancellationToken cancellation = default);

    /// <summary>Downloads the tarball of a release.</summary>
    /// <param name="release">The release.</param>
    /// <param name="destination">The file to make.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>A task that completes when the file is there.</returns>
    Task Download(RecipeDotNetRelease release, string destination, CancellationToken cancellation = default);

    /// <summary>Runs the <c>dotnet</c> command of a release, which is unpacked on the build computer first.</summary>
    /// <param name="release">The release.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="workingDirectory">The folder to run in.</param>
    /// <param name="environment">More environment variables.</param>
    /// <param name="check">Whether a failure throws.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The result.</returns>
    Task<ScriptCommandResult> Run(RecipeDotNetRelease release, IReadOnlyList<string> arguments, string workingDirectory, IReadOnlyDictionary<string, string>? environment = null, bool check = true, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class RecipeDotNet(IRecipeWeb web, ICommandRunner runner, IScriptOutput output, string cache) : IRecipeDotNet
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<RecipeDotNetRelease>> Releases(IReadOnlyList<string> channels, CancellationToken cancellation = default)
    {
        JsonNode index = await web.GetJson("https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json", cancellation);
        List<RecipeDotNetRelease> found = [];
        foreach (string channel in channels)
        {
            JsonNode selected = index["releases-index"]!.AsArray()
                .FirstOrDefault(node => node!["support-phase"]!.GetValue<string>() is "active" or "maintenance" && node["channel-version"]!.GetValue<string>() == channel)
                ?? throw new InvalidOperationException($".NET channel {channel} is not in active or maintenance support");
            JsonNode releases = await web.GetJson(selected["releases.json"]!.GetValue<string>(), cancellation);
            string sdkVersion = releases["latest-sdk"]!.GetValue<string>();
            found.Add(Find(channel, sdkVersion, releases));
        }

        return found;
    }

    /// <inheritdoc />
    public Task Download(RecipeDotNetRelease release, string destination, CancellationToken cancellation = default)
        => web.Download(release.Url, destination, release.Hash, cancellation);

    /// <inheritdoc />
    public async Task<ScriptCommandResult> Run(RecipeDotNetRelease release, IReadOnlyList<string> arguments, string workingDirectory, IReadOnlyDictionary<string, string>? environment = null, bool check = true, CancellationToken cancellation = default)
    {
        string directory = await Prepare(release, cancellation);
        Dictionary<string, string> variables = new()
        {
            ["DOTNET_ROOT"] = directory,
            ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1",
            ["DOTNET_NOLOGO"] = "1",
            ["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1",
            ["DOTNET_MULTILEVEL_LOOKUP"] = "0",
            ["DOTNET_GENERATE_ASPNET_CERTIFICATE"] = "false",
            ["PATH"] = directory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
        };

        foreach ((string name, string value) in environment ?? new Dictionary<string, string>())
        {
            variables[name] = value;
        }

        return await runner.Run(new() { FileName = Path.Combine(directory, "dotnet"), Arguments = arguments, WorkingDirectory = workingDirectory, Environment = variables, Check = check }, cancellation);
    }

    private RecipeDotNetRelease Find(string channel, string sdkVersion, JsonNode releases)
    {
        foreach (JsonNode? release in releases["releases"]!.AsArray())
        {
            List<JsonNode?> sdks = [release!["sdk"], .. release["sdks"]?.AsArray() ?? []];
            foreach (JsonNode? sdk in sdks.Where(sdk => sdk?["version"]?.GetValue<string>() == sdkVersion))
            {
                foreach (JsonNode? file in sdk!["files"]?.AsArray() ?? [])
                {
                    if (file!["name"]!.GetValue<string>() == "dotnet-sdk-linux-x64.tar.gz")
                    {
                        return new(channel, sdkVersion, release["release-version"]!.GetValue<string>(), file["url"]!.GetValue<string>(), "sha512:" + file["hash"]!.GetValue<string>().ToLowerInvariant(), $"dotnet-sdk-{sdkVersion}-linux-x64.tar.gz");
                    }
                }
            }
        }

        throw new InvalidOperationException($".NET {channel}: no Linux x64 tarball for the SDK {sdkVersion}");
    }

    private async Task<string> Prepare(RecipeDotNetRelease release, CancellationToken cancellation)
    {
        string directory = Path.Combine(cache, "sdk", release.Version);
        if (File.Exists(Path.Combine(directory, "dotnet")))
        {
            return directory;
        }

        string tarball = Path.Combine(cache, "sdk", release.FileName);
        await web.Download(release.Url, tarball, release.Hash, cancellation);
        output.Step($"Unpacking .NET SDK {release.Version} for the build");
        string temporary = directory + ".tmp";
        if (Directory.Exists(temporary))
        {
            Directory.Delete(temporary, recursive: true);
        }

        Directory.CreateDirectory(temporary);
        await runner.Run(new() { FileName = "tar", Arguments = ["-xzf", tarball, "-C", temporary] }, cancellation);
        Directory.Move(temporary, directory);
        return directory;
    }
}
