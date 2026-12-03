namespace BlueHeighliner.Bundler.Tests;

public sealed class AptPackagesTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly Mock<ICommandRunner> runner = new();
    private readonly Mock<IScriptOutput> output = new();
    private readonly HashSet<string> installed = [];
    private readonly HashSet<string> removable = [];
    private readonly Dictionary<string, string[]> neededBy = [];
    private readonly List<string[]> removed = [];
    private readonly List<ScriptCommand> commands = [];
    private readonly AptPackages packages;

    public AptPackagesTests()
    {
        directory.Write("osrelease", "7.0.0-31-generic\n");
        runner.Setup(r => r.Run(It.IsAny<ScriptCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync((ScriptCommand command, CancellationToken _) =>
        {
            commands.Add(command);
            switch (command.FileName)
            {
                case "dpkg-query" when command.Arguments.Count == 4:
                    return new ScriptCommandResult(0, installed.Contains(command.Arguments[^1]) ? "installed 1.0\n" : "not-installed \n", string.Empty);
                case "dpkg-query":
                    return new ScriptCommandResult(0, string.Concat(installed.Select(name => name + "\n")), string.Empty);
                case "apt-get" when command.Arguments[0] == "-s" && command.Arguments.Contains("remove"):
                    string alone = command.Arguments[^1];
                    return new ScriptCommandResult(0, string.Concat(new[] { alone }.Concat(neededBy.GetValueOrDefault(alone, [])).Select(name => $"Remv {name} [1.0]\n")), string.Empty);
                case "apt-get" when command.Arguments[0] == "-s":
                    return new ScriptCommandResult(0, string.Concat(removable.Where(installed.Contains).Select(name => $"Remv {name} [1.0]\n")), string.Empty);
                case "apt-get" when command.Arguments[0] == "remove":
                    string[] names = [.. command.Arguments.Skip(3)];
                    removed.Add(names);
                    installed.ExceptWith(names);
                    return new ScriptCommandResult(0, string.Empty, string.Empty);
                case "apt-get" when command.Arguments.Contains("install") && !command.Arguments.Contains("-s"):
                    installed.UnionWith(command.Arguments.Skip(command.Arguments.ToList().IndexOf("Dpkg::Options::=--force-confold") + 1).Append("libdependency"));
                    return new ScriptCommandResult(0, string.Empty, string.Empty);
                default:
                    return new ScriptCommandResult(0, string.Empty, string.Empty);
            }
        });
        packages = new(runner.Object, new DebianVersions(), output.Object, directory.Combine("osrelease"), directory.Path);
    }

    private string Leftover => directory.Combine("apt-leftover");

    public void Dispose()
        => directory.Dispose();

    private ScriptRecords Records(string bundle)
        => new(directory.Combine(bundle));

    private string Repository()
    {
        directory.Write("debs/Packages", "Package: gimp\nVersion: 2.10.36-3\n\nPackage: libgegl\nVersion: 1:0.4.48\n\n");
        directory.Write("debs/top-level.txt", "gimp\n");
        directory.Write("debs/support.txt", "");
        return directory.Combine("debs");
    }

    [Fact]
    public async Task InstallRecorded_InstallsFromTheFolderOnlyWithoutRemovingAndRecordsWhatWasAdded()
    {
        ScriptRecords records = Records("tool@target");

        await packages.InstallRecorded(Repository(), records);

        ScriptCommand install = Assert.Single(commands, command => command.Arguments.Contains("install") && !command.Arguments.Contains("-s"));
        Assert.Contains("--no-remove", install.Arguments);
        Assert.Contains(install.Arguments, argument => argument.StartsWith("Dir::Etc::sourcelist=" + directory.Path, StringComparison.Ordinal));
        Assert.Equal(["gimp", "libdependency"], records.Lines("apt-new"));
    }

    [Fact]
    public async Task InstallRecorded_TheSameOrANewerVersionIsThere_InstallsNothing()
    {
        installed.Add("gimp");
        directory.Write("debs/Packages", "Package: gimp\nVersion: 0.9\n\n");
        directory.Write("debs/top-level.txt", "gimp\n");
        ScriptRecords records = Records("tool@target");

        await packages.InstallRecorded(directory.Combine("debs"), records);

        Assert.DoesNotContain(commands, command => command.FileName == "apt-get");
        Assert.Empty(records.Lines("apt-new"));
    }

    [Fact]
    public async Task RemoveAdded_RemovesWhatNothingElseNeeds()
    {
        installed.UnionWith(["liba", "libb"]);
        removable.UnionWith(["liba", "libb"]);
        ScriptRecords state = Records("blender");
        state.Add("apt-new", "liba");
        state.Add("apt-new", "libb");

        await packages.RemoveAdded(state);

        Assert.Equal(["liba", "libb"], Assert.Single(removed));
        Assert.Empty(installed);
        Assert.False(File.Exists(Leftover));
    }

    [Fact]
    public async Task RemoveAdded_KeepsWhatAnotherBundleStillNeedsAndRemembersIt()
    {
        installed.UnionWith(["liba", "libb", "another-bundles-package"]);
        removable.Add("liba");
        neededBy["libb"] = ["another-bundles-package"];
        ScriptRecords state = Records("blender");
        state.Add("apt-new", "liba");
        state.Add("apt-new", "libb");

        await packages.RemoveAdded(state);

        Assert.Equal(["liba"], Assert.Single(removed));
        Assert.Equal(["libb"], File.ReadAllLines(Leftover));
    }

    [Fact]
    public async Task RemoveAdded_APackageAptKeepsAsOneAlternativeOfADependencyButNothingNeeds_IsRemoved()
    {
        installed.UnionWith(["openbox", "libobt2v5:amd64"]);
        ScriptRecords state = Records("virtual-testing");
        state.Add("apt-new", "openbox");
        state.Add("apt-new", "libobt2v5:amd64");

        await packages.RemoveAdded(state);

        Assert.Equal(["libobt2v5:amd64", "openbox"], Assert.Single(removed));
        Assert.Empty(installed);
        Assert.False(File.Exists(Leftover));
    }

    [Fact]
    public async Task RemoveAdded_APackageWhoseRemovalWouldTakeOtherSoftwareWithIt_IsKept()
    {
        installed.UnionWith(["libneeded", "some-other-program"]);
        neededBy["libneeded"] = ["some-other-program"];
        ScriptRecords state = Records("bundle");
        state.Add("apt-new", "libneeded");

        await packages.RemoveAdded(state);

        Assert.Empty(removed);
        Assert.Contains("libneeded", installed);
        Assert.Equal(["libneeded"], File.ReadAllLines(Leftover));
    }

    [Fact]
    public async Task RemoveAdded_LaterUninstall_RemovesTheLeftoversOfAnEarlierOne()
    {
        installed.UnionWith(["libb", "gimp"]);
        ScriptRecords first = Records("blender");
        first.Add("apt-new", "libb");
        ScriptRecords second = Records("gimp");
        second.Add("apt-new", "gimp");
        neededBy["libb"] = ["gimp"];

        await packages.RemoveAdded(first);
        Assert.Equal(["libb"], File.ReadAllLines(Leftover));

        removable.UnionWith(["libb", "gimp"]);
        neededBy.Clear();
        await packages.RemoveAdded(second);

        Assert.Empty(installed);
        Assert.False(File.Exists(Leftover));
    }

    [Fact]
    public async Task RemoveAdded_NothingRecorded_DoesNothing()
    {
        await packages.RemoveAdded(Records("git"));

        Assert.Empty(removed);
        Assert.False(File.Exists(Leftover));
    }
}
