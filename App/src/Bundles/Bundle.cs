namespace BlueHeighliner.Bundler;

/// <summary>
/// A bundle the catalog knows: one that comes from a recipe, from a bundle file, or from the records of an install.
/// </summary>
internal interface IBundle
{
    /// <summary>Gets the name, which for a bundle of a recipe is its id (<c>name@system</c>).</summary>
    string Name { get; }

    /// <summary>Gets what the bundle is for, in a sentence.</summary>
    string Description { get; }

    /// <summary>Gets the system the bundle is made for, in words.</summary>
    string Target { get; }

    /// <summary>Gets the place in the list of bundles.</summary>
    int Order { get; }

    /// <summary>Gets the names of the bundles that have to be installed first.</summary>
    IReadOnlyList<string> Requires { get; }
}
