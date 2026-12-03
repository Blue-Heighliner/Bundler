namespace BlueHeighliner.Bundler.Tests;

public sealed class RecipeScriptTests : IDisposable
{
    private readonly TempDirectory directory = new();

    public void Dispose()
        => directory.Dispose();

    [Fact]
    public async Task TheGimpRecipe_CompilesAndItsInstallScriptRunsInsideBundlerWithoutItsSource()
    {
        string repository = Repository();
        string recipe = Path.Combine(repository, "Recipes", "gimp@ubuntu-24.04-amd64");
        Copy(Path.Combine(repository, "Kits"), directory.Combine("source", "Kits"));
        Copy(recipe, directory.Combine("source", "Recipes", "gimp@ubuntu-24.04-amd64"));
        File.WriteAllBytes(directory.Combine("source", "Recipes", "Directory.Build.props"), new Resources().Bytes("recipes/Directory.Build.props").ToArray());
        string configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        string bundler = Path.Combine(repository, "App", "bin", configuration, "net10.0", "linux-x64", "Bundler");

        await Run("dotnet", "build", directory.Combine("source", "Recipes", "gimp@ubuntu-24.04-amd64", "build.cs"), "-p:PublishAot=false", "-p:UseAppHost=false", "-o", directory.Combine("build"));
        await Run("dotnet", "build", directory.Combine("source", "Recipes", "gimp@ubuntu-24.04-amd64", "install.cs"), "-p:PublishAot=false", "-p:UseAppHost=false", "-c", "Release", "-o", directory.Combine("script"));
        Directory.Delete(directory.Combine("source"), recursive: true);
        string info = await Run(bundler, "run-script", directory.Combine("script", "install.dll"), "info");
        string uninstall = await Run(bundler, "run-script", directory.Combine("script", "install.dll"), "uninstall", "--records", directory.Combine("state", "gimp"));

        Assert.Contains("{\"type\":\"info\",\"protocol\":1}", info);
        Assert.Contains("\"success\":true", info);
        Assert.Contains("\"success\":true", uninstall);
    }

    private string Repository()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Bundler.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("the repository was not found above the test output");
    }

    private void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.EnumerateFiles(from))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }

        foreach (string folder in Directory.EnumerateDirectories(from).Where(folder => Path.GetFileName(folder) is not ("bin" or "obj")))
        {
            Copy(folder, Path.Combine(to, Path.GetFileName(folder)));
        }
    }

    private async Task<string> Run(string program, params string[] arguments)
    {
        ProcessStartInfo info = new(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = directory.Path };
        foreach (string argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(info)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        string text = await output + await error;
        Assert.True(process.ExitCode == 0, $"{program} {string.Join(' ', arguments)} exited with {process.ExitCode}: {text}");
        return text;
    }
}
