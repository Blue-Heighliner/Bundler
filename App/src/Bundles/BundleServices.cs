namespace BlueHeighliner.Bundler;

/// <summary>
/// The services each bundle installs, from the services table of its recipe, so the window shows exactly what the recipe says.
/// </summary>
internal interface IBundleServices
{
    /// <summary>
    /// Gets the rows of a bundle's services table.
    /// </summary>
    /// <param name="bundle">The bundle id.</param>
    /// <returns>The rows in the order of the recipe, none when the bundle is not one of a recipe.</returns>
    IReadOnlyList<ServiceRow> For(string bundle);
}

/// <inheritdoc />
internal sealed class BundleServices(IScriptedBundles scripted) : IBundleServices
{
    /// <inheritdoc />
    public IReadOnlyList<ServiceRow> For(string bundle)
    {
        if (scripted.Find().FirstOrDefault(found => found.Name == bundle) is not IScriptedBundle recipeBundle)
        {
            return [];
        }

        IReadOnlyDictionary<string, string> texts = recipeBundle.Licenses;
        return [.. recipeBundle.Services.Select(service => new ServiceRow(service.Service, service.Version, service.Description, service.Licenses, service.Usage, texts))];
    }
}
