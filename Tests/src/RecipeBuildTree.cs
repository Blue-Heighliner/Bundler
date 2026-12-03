namespace BlueHeighliner.Bundler.Tests;

/// <summary>
/// The scratch folder a recipe build compiles in, with the kits and the <c>Directory.Build.props</c> that Bundler carries, shared by
/// the tests that compile the scripts of the repository's recipes.
/// </summary>
public sealed class RecipeBuildTree : IDisposable
{
    private readonly TempDirectory directory = new();

    /// <summary>
    /// Writes out the kits and the props file.
    /// </summary>
    public RecipeBuildTree()
    {
        Resources resources = new();
        foreach (string name in resources.Names("kits"))
        {
            Write(Path.Combine("Kits", name["kits/".Length..]), resources.Bytes(name).Span);
        }

        Write(Path.Combine("Recipes", "Directory.Build.props"), resources.Bytes("recipes/Directory.Build.props").Span);
    }

    /// <summary>
    /// Compiles one script of a recipe the way a build does, with warnings counted as errors. Nothing of the recipe runs.
    /// </summary>
    /// <param name="recipe">The recipe folder in the repository.</param>
    /// <param name="script">The file, <c>build.cs</c> or <c>install.cs</c>.</param>
    /// <param name="cancellation">Stops the compiler when cancelled.</param>
    /// <returns>The exit code of the compiler and what it wrote.</returns>
    public async Task<(int ExitCode, string Output)> Compile(string recipe, string script, CancellationToken cancellation = default)
    {
        string id = Path.GetFileName(recipe);
        string source = directory.Combine("Recipes", id);
        Directory.CreateDirectory(source);
        File.Copy(Path.Combine(recipe, script), Path.Combine(source, script), overwrite: true);

        ProcessStartInfo info = new("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = source };
        foreach (string argument in new[] { "build", script, "-p:PublishAot=false", "-p:UseAppHost=false", "-p:TreatWarningsAsErrors=true", "-c", "Release", "-o", directory.Combine("out", id, script) })
        {
            info.ArgumentList.Add(argument);
        }

        info.Environment["XDG_DATA_HOME"] = directory.Combine("data");
        info.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";
        info.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        using Process process = Process.Start(info)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync(cancellation);
        Task<string> error = process.StandardError.ReadToEndAsync(cancellation);
        await process.WaitForExitAsync(cancellation);
        return (process.ExitCode, await output + await error);
    }

    /// <inheritdoc />
    public void Dispose()
        => directory.Dispose();

    private void Write(string relative, ReadOnlySpan<byte> content)
    {
        string path = directory.Combine(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
    }
}
