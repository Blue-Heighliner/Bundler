namespace BlueHeighliner.Bundler;

/// <summary>
/// All the bundles this app knows how to build and install.
/// </summary>
internal interface IBundleCatalog
{
    /// <summary>Gets every bundle in list order.</summary>
    IReadOnlyList<IBundle> All { get; }

    /// <summary>
    /// Finds a bundle. An exact name always wins. A bundle name without what it needs (<c>gimp</c> for
    /// <c>gimp@ubuntu-24.04-x64</c>) means one of its variants: the one that is installed, else the one that fits this computer and
    /// needs the most of it.
    /// </summary>
    /// <param name="name">The bundle name or id.</param>
    /// <returns>The bundle.</returns>
    /// <exception cref="ArgumentException">There is no such bundle, no variant fits this computer, or several fit equally well.</exception>
    IBundle Get(string name);

    /// <summary>
    /// Finds the variants of a bundle name, wherever they fit.
    /// </summary>
    /// <param name="name">The bundle name without what it needs.</param>
    /// <returns>The variants, none when the name is not one.</returns>
    IReadOnlyList<IScriptedBundle> Variants(string name);
}

/// <inheritdoc />
internal sealed class BundleCatalog(IScriptedBundles scripted, IStateStore states) : IBundleCatalog
{
    /// <inheritdoc />
    public IReadOnlyList<IBundle> All
    {
        get
        {
            List<IBundle> found = [.. scripted.Find()];
            found.AddRange(states.Names().Where(name => !name.Contains('@') && (states.Get(name).IsInstalled || File.Exists(states.Get(name).PathOf("uninstall.sh")))).Select(name => new LegacyBundle(name)));
            return [.. found.OrderBy(bundle => bundle.Order).ThenBy(bundle => bundle.Name, StringComparer.Ordinal)];
        }
    }

    /// <inheritdoc />
    public IBundle Get(string name)
    {
        IReadOnlyList<IBundle> all = All;
        if (all.FirstOrDefault(bundle => bundle.Name == name) is IBundle exact)
        {
            return exact;
        }

        IReadOnlyList<IScriptedBundle> variants = [.. all.OfType<IScriptedBundle>().Where(bundle => bundle.BaseName == name)];
        if (variants.Count > 0)
        {
            return Choose(name, variants);
        }

        string known = all.Count > 0 ? $"the bundles are {string.Join(", ", all.Select(bundle => bundle.Name))}" : "there are none here: \"list\" says which files cannot be used";
        throw new ArgumentException($"unknown bundle '{name}' ({known})");
    }

    /// <inheritdoc />
    public IReadOnlyList<IScriptedBundle> Variants(string name)
        => [.. All.OfType<IScriptedBundle>().Where(bundle => bundle.BaseName == name)];

    private IBundle Choose(string name, IReadOnlyList<IScriptedBundle> variants)
    {
        IReadOnlyList<IScriptedBundle> installed = [.. variants.Where(variant => states.Get(variant.Name).IsInstalled)];
        if (installed.Count == 1)
        {
            return installed[0];
        }

        IReadOnlyList<IScriptedBundle> fitting = [.. variants.Where(variant => variant.Mismatch() is null)];
        if (fitting.Count == 0)
        {
            throw new ArgumentException($"no variant of {name} fits this computer: {string.Join("; ", variants.Select(variant => $"{variant.Name} ({variant.Mismatch()})"))}");
        }

        int most = fitting.Max(variant => variant.Specificity);
        IReadOnlyList<IScriptedBundle> best = [.. fitting.Where(variant => variant.Specificity == most)];
        return best.Count == 1 ? best[0] : throw new ArgumentException($"several variants of {name} fit this computer equally well, name one of them: {string.Join(", ", best.Select(variant => variant.Name))}");
    }
}
