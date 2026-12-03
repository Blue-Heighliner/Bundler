namespace BlueHeighliner.Bundler.RecipeKit;

/// <summary>
/// What a build resolves Debian packages against: the package list of one system and the apt repositories its packages come from, read
/// from the <c>baseline</c> of the recipe's <c>recipe.json</c>. It is an input of the build. What a bundle needs of the computer it is
/// installed on is its <c>system</c>.
/// </summary>
public sealed record RecipeBaseline
{
    /// <summary>Gets the id of the baseline.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the architecture of the baseline system by its dpkg name, such as <c>amd64</c>: that of the recipe's system.</summary>
    public required string Architecture { get; init; }

    /// <summary>Gets the apt repositories the packages come from.</summary>
    public required IReadOnlyList<RecipeSource> Sources { get; init; }

    /// <summary>Gets the path of the public keys that those repositories are signed with (a binary OpenPGP keyring): the recipe's <c>repository-keys.gpg</c>.</summary>
    public required string RepositoryKeys { get; init; }

    /// <summary>Gets the path of the list of packages the baseline system has, in the format of <c>/var/lib/dpkg/status</c>: the recipe's <c>installed-packages.txt</c>.</summary>
    public required string InstalledPackages { get; init; }
}
