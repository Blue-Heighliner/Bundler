namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// A Python wheel a bundle carries.
/// </summary>
/// <param name="Name">The package name.</param>
/// <param name="Version">The version.</param>
/// <param name="FileName">The wheel file.</param>
/// <param name="License">The license as the wheel states it, or the reviewed one.</param>
/// <param name="NeedsReview">Whether the license is not on the permissive list and was not read and allowed by a person.</param>
public sealed record RecipeWheel(string Name, string Version, string FileName, string License, bool NeedsReview);

/// <summary>
/// Downloads Python packages as wheels for the Python of the target computer, with the licenses they state.
/// </summary>
public interface IRecipePython
{
    /// <summary>
    /// Downloads wheels for a Python version on Linux x86-64 with everything they need, with the Python and pip of the build computer.
    /// </summary>
    /// <param name="directory">The folder for the wheels.</param>
    /// <param name="requirements">The packages, as pip names them.</param>
    /// <param name="pythonVersion">The Python version of the target computer, such as <c>3.12</c>.</param>
    /// <param name="reviewed">Packages whose license a person read and allowed: lower case name and the license.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The wheels, by name.</returns>
    /// <exception cref="InvalidOperationException">pip is not available, or a package has no wheel for the target.</exception>
    Task<IReadOnlyList<RecipeWheel>> Download(string directory, IReadOnlyList<string> requirements, string pythonVersion, IReadOnlyDictionary<string, string>? reviewed = null, CancellationToken cancellation = default);

    /// <summary>Lists wheels as the lines of a licenses file: name, version, <c>OK</c> or <c>REVIEW</c>, license.</summary>
    /// <param name="wheels">The wheels.</param>
    /// <returns>The text.</returns>
    string Format(IEnumerable<RecipeWheel> wheels);
}

/// <inheritdoc />
internal sealed class RecipePython(ICommandRunner runner, IScriptOutput output, IRecipeLicenses licenses) : IRecipePython
{
    private readonly string[] platforms = [.. Enumerable.Range(17, 23).Select(minor => $"manylinux_2_{minor}_x86_64"), "manylinux2014_x86_64", "manylinux2010_x86_64", "manylinux1_x86_64", "linux_x86_64"];

    private readonly Dictionary<string, string> spdx = new(StringComparer.OrdinalIgnoreCase)
    {
        ["apache 2.0"] = "Apache-2.0",
        ["apache-2.0"] = "Apache-2.0",
        ["apache license, version 2.0"] = "Apache-2.0",
        ["apache license version 2.0"] = "Apache-2.0",
        ["apache software license"] = "Apache-2.0",
        ["mit"] = "MIT",
        ["mit license"] = "MIT",
        ["bsd license"] = "BSD-3-Clause",
        ["3-clause bsd license"] = "BSD-3-Clause",
        ["isc license"] = "ISC",
        ["isc license (iscl)"] = "ISC",
        ["python software foundation license"] = "PSF-2.0",
        ["mozilla public license 2.0 (mpl 2.0)"] = "MPL-2.0",
    };

    /// <inheritdoc />
    public async Task<IReadOnlyList<RecipeWheel>> Download(string directory, IReadOnlyList<string> requirements, string pythonVersion, IReadOnlyDictionary<string, string>? reviewed = null, CancellationToken cancellation = default)
    {
        if (!(await runner.Run(new() { FileName = "python3", Arguments = ["-m", "pip", "--version"], Check = false }, cancellation)).Success)
        {
            throw new InvalidOperationException("pip is not available on this computer: install the python3-pip package to build this bundle");
        }

        Directory.CreateDirectory(directory);
        List<string> arguments = ["-m", "pip", "download", "--only-binary=:all:", "--disable-pip-version-check", "--python-version", pythonVersion, "--implementation", "cp", "--abi", "cp" + pythonVersion.Replace(".", string.Empty), "--abi", "abi3", "--abi", "none"];
        foreach (string platform in platforms)
        {
            arguments.AddRange(["--platform", platform]);
        }

        arguments.AddRange(["-d", directory, .. requirements]);
        output.Step($"Downloading {string.Join(' ', requirements)} and what it needs as wheels for Python {pythonVersion}");
        await runner.Run(new() { FileName = "python3", Arguments = arguments }, cancellation);

        List<RecipeWheel> wheels = [.. Directory.EnumerateFiles(directory, "*.whl").Select(path => Read(path, reviewed ?? new Dictionary<string, string>()))];
        output.Info($"{wheels.Count} wheels");
        return [.. wheels.OrderBy(wheel => wheel.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <inheritdoc />
    public string Format(IEnumerable<RecipeWheel> wheels)
        => string.Concat(wheels.Select(wheel => $"{wheel.Name}\t{wheel.Version}\t{(wheel.NeedsReview ? "REVIEW" : "OK")}\t{wheel.License}\n"));

    private RecipeWheel Read(string path, IReadOnlyDictionary<string, string> reviewed)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        ZipArchiveEntry entry = zip.Entries.First(item => item.FullName.EndsWith(".dist-info/METADATA", StringComparison.Ordinal));
        using StreamReader reader = new(entry.Open());
        List<string> headers = [];
        for (string? line = reader.ReadLine(); !string.IsNullOrEmpty(line); line = reader.ReadLine())
        {
            headers.Add(line);
        }

        string Header(string name)
            => headers.FirstOrDefault(line => line.StartsWith(name + ": ", StringComparison.Ordinal))?[(name.Length + 2)..].Trim() ?? string.Empty;

        string name = Header("Name");
        string expression = Header("License-Expression");
        string license = Header("License");
        string classifier = string.Join(" AND ", headers.Where(line => line.StartsWith("Classifier: License :: ", StringComparison.Ordinal)).Select(line => line.Split("::").Last().Trim()).Select(Normalize).Distinct());
        string result = expression.Length > 0 ? expression : license.Length > 0 && !license.Contains('\n') ? Normalize(license) : classifier.Length > 0 ? classifier : "unknown";
        bool allowed = licenses.IsPermissive(result);
        bool isReviewed = !allowed && reviewed.ContainsKey(name.ToLowerInvariant());
        return new(name, Header("Version"), Path.GetFileName(path), isReviewed ? reviewed[name.ToLowerInvariant()] + " (reviewed)" : result, !allowed && !isReviewed);
    }

    private string Normalize(string text)
    {
        string first = text.Split('\n')[0].Trim();
        return spdx.TryGetValue(first, out string? known) ? known : first;
    }
}
