namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// The entry point a build recipe calls.
/// </summary>
public static class RecipeHost
{
    /// <summary>
    /// Runs a build recipe for the command line Bundler passed.
    /// </summary>
    /// <param name="arguments">The command line of the recipe.</param>
    /// <param name="recipe">What the recipe does.</param>
    /// <returns>The exit code.</returns>
    public static Task<int> Run(IReadOnlyList<string> arguments, Func<IRecipeBuild, CancellationToken, Task> recipe)
        => new RecipeSession(new ScriptOutput(Console.Out)).Run(arguments, recipe);
}
