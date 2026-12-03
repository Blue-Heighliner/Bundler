namespace BlueHeighliner.Bundler;

/// <summary>
/// The facts about the machine and process the app runs in. Kept behind an interface so everything that depends on
/// them can be tested without touching the real environment.
/// </summary>
internal interface IMachine
{
    /// <summary>Gets a value indicating whether the app runs on Linux, the only platform bundles can be built and installed on.</summary>
    bool IsLinux { get; }

    /// <summary>Gets a value indicating whether the process runs with administrator (root) rights.</summary>
    bool IsPrivileged { get; }

    /// <summary>Gets the name of the user running the process.</summary>
    string UserName { get; }

    /// <summary>Gets the full path of the running executable, or <see langword="null" /> when it is unknown.</summary>
    string? ProcessPath { get; }

    /// <summary>Gets the words that start this application again: the executable, or <c>dotnet</c> and the assembly when run through the SDK.</summary>
    IReadOnlyList<string> SelfCommand { get; }

    /// <summary>Gets the folder the application lives in.</summary>
    string ApplicationDirectory { get; }

    /// <summary>Gets the processor architecture by its dpkg name, such as <c>amd64</c>.</summary>
    string Architecture { get; }

    /// <summary>
    /// Tells why Bundler cannot work on this computer: it works on Debian-based Linux only, which is a system whose <c>os-release</c>
    /// says it is Debian or based on it, with <c>dpkg</c> and <c>apt-get</c> installed.
    /// </summary>
    /// <returns><see langword="null" /> when it can, otherwise the reason.</returns>
    string? DebianProblem { get; }

    /// <summary>Gets what this computer is, to compare with what a bundle needs.</summary>
    SystemFacts Facts { get; }

    /// <summary>Gets the folder the app keeps its cache and install records in: <c>BlueHeighliner.Bundler</c> inside root's app data folder, because the app always runs as root.</summary>
    string DataDirectory { get; }

    /// <summary>Gets the variables a graphical program needs to reach the user's display (<c>DISPLAY</c>, <c>XAUTHORITY</c> and so on) that are set, so a copy of the app started as root can show its window.</summary>
    IReadOnlyDictionary<string, string> DisplayEnvironment { get; }

    /// <summary>
    /// Finds a program on the PATH.
    /// </summary>
    /// <param name="name">The program name.</param>
    /// <returns>The full path with symbolic links resolved, or <see langword="null" /> when it is not found.</returns>
    string? FindExecutable(string name);
}

/// <inheritdoc />
internal sealed class Machine : IMachine
{
    /// <inheritdoc />
    public bool IsLinux => OperatingSystem.IsLinux();

    /// <inheritdoc />
    public bool IsPrivileged => Environment.IsPrivilegedProcess;

    /// <inheritdoc />
    public string UserName => Environment.UserName;

    /// <inheritdoc />
    public string? ProcessPath => Environment.ProcessPath;

    /// <inheritdoc />
    public IReadOnlyList<string> SelfCommand
        => Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet"
            ? [Environment.ProcessPath!, Environment.GetCommandLineArgs()[0]]
            : [Environment.ProcessPath ?? Environment.GetCommandLineArgs()[0]];

    /// <inheritdoc />
    public string Architecture
        => System.Runtime.InteropServices.RuntimeInformation.OSArchitecture switch
        {
            System.Runtime.InteropServices.Architecture.X64 => "amd64",
            System.Runtime.InteropServices.Architecture.Arm64 => "arm64",
            System.Runtime.InteropServices.Architecture other => other.ToString().ToLowerInvariant(),
        };

    /// <inheritdoc />
    public string? DebianProblem
        => !IsLinux
            ? "this is not Linux"
            : !Facts.Lineage.Contains("debian") ? $"this computer runs {(Facts.Distribution ?? "an unknown distribution")}, which is not Debian or based on it"
            : FindExecutable("dpkg") is null || FindExecutable("apt-get") is null ? "dpkg or apt-get was not found" : null;

    /// <inheritdoc />
    public SystemFacts Facts
        => SystemOf(File.Exists("/etc/os-release") ? File.ReadAllText("/etc/os-release") : string.Empty, File.Exists("/proc/sys/kernel/osrelease") ? File.ReadAllText("/proc/sys/kernel/osrelease").Trim() : null);

    /// <inheritdoc />
    public string ApplicationDirectory => AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);

    /// <inheritdoc />
    public string DataDirectory
        => OperatingSystem.IsLinux()
            ? Path.Combine(RootHome(), ".config", "BlueHeighliner.Bundler")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BlueHeighliner.Bundler");

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> DisplayEnvironment { get; } = new[] { "DISPLAY", "XAUTHORITY", "WAYLAND_DISPLAY", "XDG_RUNTIME_DIR" }
        .Select(name => (Name: name, Value: Environment.GetEnvironmentVariable(name)))
        .Where(pair => !string.IsNullOrEmpty(pair.Value))
        .ToDictionary(pair => pair.Name, pair => pair.Value!);

    /// <summary>
    /// Works out what a computer is from its <c>os-release</c> file and its kernel.
    /// </summary>
    /// <param name="osRelease">The text of <c>/etc/os-release</c>, or empty when there is none.</param>
    /// <param name="kernel">The running kernel, or <see langword="null" /> when unknown.</param>
    /// <returns>The facts.</returns>
    public SystemFacts SystemOf(string osRelease, string? kernel)
    {
        Dictionary<string, string> fields = osRelease.Split('\n').Select(line => line.Split('=', 2)).Where(parts => parts.Length == 2).ToDictionary(parts => parts[0].Trim(), parts => parts[1].Trim().Trim('"'), StringComparer.Ordinal);
        string? version = fields.GetValueOrDefault("VERSION")?.Split(' ', 2)[0];
        string? distribution = fields.GetValueOrDefault("ID")?.ToLowerInvariant();
        return new()
        {
            Architecture = Architecture,
            Distribution = distribution,
            Lineage = [.. new[] { distribution }.Concat((fields.GetValueOrDefault("ID_LIKE") ?? string.Empty).ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries)).OfType<string>().Distinct()],
            Release = version is { Length: > 0 } && char.IsDigit(version[0]) ? version : fields.GetValueOrDefault("VERSION_ID"),
            Kernel = kernel,
        };
    }

    /// <inheritdoc />
    public string? FindExecutable(string name)
    {
        foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = Path.Combine(folder, name);
            if (File.Exists(candidate))
            {
                return File.ResolveLinkTarget(candidate, returnFinalTarget: true)?.FullName ?? candidate;
            }
        }

        return null;
    }

    private string RootHome()
    {
        string? line = File.Exists("/etc/passwd") ? File.ReadLines("/etc/passwd").FirstOrDefault(entry => entry.StartsWith("root:", StringComparison.Ordinal)) : null;
        string[]? fields = line?.Split(':');
        return fields is { Length: >= 6 } && fields[5].Length > 0 ? fields[5] : "/root";
    }
}
