namespace BlueHeighliner.Bundler.Tests;

public sealed class RecipeNuGetTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly Mock<IRecipeWeb> web = new();
    private readonly Mock<IRecipeDotNet> dotnet = new();
    private readonly Mock<IScriptOutput> output = new();
    private readonly List<(string Channel, List<(string Id, string Version)> Packages)> restored = [];
    private readonly List<(string Id, string Version)> fetched = [];
    private readonly Dictionary<string, string[]> flat = new()
    {
        ["microsoft.extensions.hosting"] = ["9.0.0", "10.0.14", "10.0.15", "11.0.0-preview.1", "11.0.0"],
        ["xunit.v3"] = ["3.0.0", "4.0.2", "4.1.0-pre.1"],
        ["old.package"] = ["10.2.0"],
    };

    private readonly RecipeNuGet nuget;

    public RecipeNuGetTests()
    {
        RecipeDotNetRelease[] releases = [Release("10.0", "10.0.404", "10.0.15"), Release("11.0", "11.0.100", "11.0.0")];
        dotnet.Setup(d => d.Releases(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(releases);
        dotnet.Setup(d => d.Run(It.IsAny<RecipeDotNetRelease>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string>?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((RecipeDotNetRelease release, IReadOnlyList<string> arguments, string _, IReadOnlyDictionary<string, string>? environment, bool _, CancellationToken _) =>
            {
                if (arguments[0] == "restore" && arguments[1].EndsWith("Mirror.csproj"))
                {
                    List<(string, string)> packages = [.. Regex.Matches(File.ReadAllText(arguments[1]), "Include=\"(?<id>[^\"]+)\" Version=\"(?<version>[^\"]+)\"").Select(match => (match.Groups["id"].Value, match.Groups["version"].Value))];
                    restored.Add((release.Channel, packages));
                    Package(environment!["NUGET_PACKAGES"], "Dependency.Of.All", "1.0.0");
                }

                return new ScriptCommandResult(0, string.Empty, string.Empty);
            });
        web.Setup(w => w.GetJson(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string url, CancellationToken _) =>
        {
            string id = url.Split('/')[^2];
            return flat.TryGetValue(id, out string[]? versions)
                ? new JsonObject { ["versions"] = new JsonArray([.. versions.Select(version => (JsonNode)version)]) }
                : throw new HttpRequestException("not found", null, System.Net.HttpStatusCode.NotFound);
        });
        web.Setup(w => w.Download(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).Returns((string url, string destination, string? _, CancellationToken _) =>
        {
            string[] parts = url.Split('/');
            fetched.Add((parts[^3], parts[^2]));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.WriteAllBytes(destination, Nupkg(parts[^3], parts[^2]));
            return Task.CompletedTask;
        });
        nuget = new(web.Object, dotnet.Object, new RecipeNuGetPackages(), new RecipeNuGetLayout(), new RecipeTemplatePatcher(), new RecipeNuGetLicenses(new RecipeLicenses()), output.Object, directory.Combine("cache"));
    }

    public void Dispose()
        => directory.Dispose();

    private static RecipeDotNetRelease Release(string channel, string version, string runtime)
        => new(channel, version, runtime, "https://example.com/" + version, "sha512:aa", $"dotnet-sdk-{version}-linux-x64.tar.gz");

    private static byte[] Nupkg(string id, string version)
    {
        using MemoryStream memory = new();
        using (ZipArchive zip = new(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            using StreamWriter writer = new(zip.CreateEntry($"{id}.nuspec").Open());
            writer.Write($"<package xmlns=\"http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd\"><metadata><id>{id}</id><version>{version}</version><license type=\"expression\">MIT</license></metadata></package>");
        }

        return memory.ToArray();
    }

    private static void Package(string feed, string id, string version)
    {
        string folder = Path.Combine(feed, id.ToLowerInvariant(), version);
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, $"{id.ToLowerInvariant()}.{version}.nupkg"), Nupkg(id, version));
    }

    private Task<RecipeNuGetResult> Mirror(string list)
        => nuget.Mirror(new() { PackageList = list, Channels = ["10.0", "11.0"] }, directory.Combine("payload"));

    [Fact]
    public async Task Latest_IsTheNewestStableVersionInTheRange_AndNullWhenThePackageIsUnknown()
    {
        Assert.Equal("10.0.15", await nuget.Latest("Microsoft.Extensions.Hosting", "10.*"));
        Assert.Equal("11.0.0", await nuget.Latest("Microsoft.Extensions.Hosting", "11.*"));
        Assert.Equal("4.0.2", await nuget.Latest("xunit.v3"));
        Assert.Null(await nuget.Latest("Nothing.Here"));
    }

    [Fact]
    public async Task Mirror_RestoresOncePerChannelAndFetchesTheVersionThatGoesWithEachOne()
    {
        await Mirror("Microsoft.Extensions.Hosting@dotnet\nxunit.v3\n");

        Assert.Equal(["10.0", "11.0"], restored.Select(item => item.Channel));
        Assert.Equal("10.*", restored[0].Packages.Single(package => package.Id == "Microsoft.Extensions.Hosting").Version);
        Assert.Equal("11.*", restored[1].Packages.Single(package => package.Id == "Microsoft.Extensions.Hosting").Version);
        Assert.All(restored, item => Assert.Equal("*", item.Packages.Single(package => package.Id == "xunit.v3").Version));
        Assert.Equal(
            [("microsoft.extensions.hosting", "10.0.15"), ("xunit.v3", "4.0.2"), ("microsoft.extensions.hosting", "11.0.0"), ("xunit.v3", "4.0.2")],
            fetched);
    }

    [Fact]
    public async Task Mirror_APinnedVersion_IsUsedForEveryChannel()
    {
        await Mirror("Some.Package@4.1.0\n");

        Assert.Equal([("some.package", "4.1.0"), ("some.package", "4.1.0")], fetched);
        Assert.All(restored, item => Assert.Equal("4.1.0", Assert.Single(item.Packages).Version));
    }

    [Fact]
    public async Task Mirror_APackageWithNoVersionForOneChannel_IsLeftOutOfThatRestore()
    {
        await Mirror("Old.Package@dotnet\nxunit.v3\n");

        Assert.Contains(restored[0].Packages, package => package.Id == "Old.Package");
        Assert.DoesNotContain(restored[1].Packages, package => package.Id == "Old.Package");
        Assert.Contains(("old.package", "10.2.0"), fetched);
    }

    [Fact]
    public async Task Mirror_APackageWithNoStableVersionAtAll_Throws()
    {
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => Mirror("Missing.Package\n"));

        Assert.Contains("Missing.Package", error.Message);
    }

    [Fact]
    public async Task Mirror_AnOptionalPackageWithNoStableVersion_IsSkipped()
    {
        await Mirror("?Missing.Package\nxunit.v3\n");

        Assert.DoesNotContain(fetched, item => item.Id.Contains("missing"));
    }

    [Fact]
    public async Task Mirror_WritesTheFeedAndTheLicenses_AndListsEachVersionOfAPackage()
    {
        RecipeNuGetResult result = await Mirror("Microsoft.Extensions.Hosting@dotnet\nxunit.v3\n");

        Assert.Equal(["10.0.15", "11.0.0"], result.Versions["Microsoft.Extensions.Hosting"]);
        Assert.Equal(["4.0.2"], result.Versions["xunit.v3"]);
        Assert.True(File.Exists(directory.Combine("payload", "nuget", "dependency.of.all", "1.0.0", "dependency.of.all.1.0.0.nupkg")));
        Assert.Equal(result.Total, Directory.EnumerateFiles(directory.Combine("payload", "nuget"), "*.nupkg", SearchOption.AllDirectories).Count());
        Assert.Contains("xunit.v3\t4.0.2\tOK\tMIT", File.ReadAllText(directory.Combine("payload", "nuget-licenses.tsv")));
    }

    [Fact]
    public async Task Mirror_APackageWithAnUnreviewedLicense_IsWarnedAbout()
    {
        await nuget.Mirror(new() { PackageList = "xunit.v3\n", Channels = ["10.0"] }, directory.Combine("payload"));
        output.Verify(o => o.Warn(It.IsAny<string>()), Times.Never);

        flat["gpl.package"] = ["1.0.0"];
        web.Setup(w => w.Download(It.Is<string>(url => url.Contains("gpl.package")), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).Returns((string _, string destination, string? _, CancellationToken _) =>
        {
            using MemoryStream memory = new();
            using (ZipArchive zip = new(memory, ZipArchiveMode.Create, leaveOpen: true))
            {
                using StreamWriter writer = new(zip.CreateEntry("gpl.package.nuspec").Open());
                writer.Write("<package xmlns=\"http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd\"><metadata><id>gpl.package</id><version>1.0.0</version><license type=\"expression\">GPL-3.0-only</license></metadata></package>");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.WriteAllBytes(destination, memory.ToArray());
            return Task.CompletedTask;
        });

        await nuget.Mirror(new() { PackageList = "gpl.package\n", Channels = ["10.0"] }, directory.Combine("payload2"));

        output.Verify(o => o.Warn(It.Is<string>(text => text.Contains("gpl.package 1.0.0"))), Times.Once);
    }
}
