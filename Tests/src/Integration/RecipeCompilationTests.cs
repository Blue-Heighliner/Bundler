namespace BlueHeighliner.Bundler.Tests;

public sealed class RecipeCompilationTests(RecipeBuildTree tree) : IClassFixture<RecipeBuildTree>
{
    public static TheoryData<string, string> Scripts()
    {
        TheoryData<string, string> data = [];
        foreach (string folder in Directory.EnumerateDirectories(Recipes()).Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileName(folder), "build.cs");
            data.Add(Path.GetFileName(folder), "install.cs");
        }

        return data;
    }

    private static string Recipes()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Bundler.slnx")))
        {
            folder = folder.Parent;
        }

        return Path.Combine(folder?.FullName ?? throw new InvalidOperationException("the repository was not found above the test output"), "Recipes");
    }

    [Theory]
    [MemberData(nameof(Scripts))]
    public async Task ARecipesScript_CompilesAsABuildCompilesIt(string recipe, string script)
    {
        (int exitCode, string output) = await tree.Compile(Path.Combine(Recipes(), recipe), script);

        Assert.True(exitCode == 0, $"{recipe}/{script} does not compile:\n{output}");
    }
}
