namespace BlueHeighliner.Bundler;

/// <summary>
/// The folders the app reads and writes. The bundle files are in <c>Bundles</c> next to the executable unless told otherwise;
/// the cache and install records are in root's app data folder, because the app always runs as root.
/// </summary>
internal interface IPaths
{
    /// <summary>Gets the folder the app keeps its cache and install records in.</summary>
    string Data { get; }

    /// <summary>Gets the folder with the built bundle files.</summary>
    string Bundles { get; }

    /// <summary>Gets the folder with the bundle recipes, <c>Recipes</c> next to the executable unless another was given. Only a build uses it, and it may not exist.</summary>
    string Recipes { get; }

    /// <summary>Gets the build cache: downloads, the .NET SDKs used to mirror NuGet packages, apt state.</summary>
    string Cache { get; }

    /// <summary>Gets the folder a bundle is assembled in before it is packed into its file.</summary>
    string Staging { get; }

    /// <summary>Gets the folder a bundle is unpacked in while it installs.</summary>
    string Unpack { get; }

    /// <summary>Gets the folder that records what is installed.</summary>
    string State { get; }

    /// <summary>Gets the folder with this computer's signing key and the public keys it trusts.</summary>
    string Keys { get; }
}

/// <inheritdoc />
internal sealed class Paths(IMachine machine, string? bundles = null, string? recipes = null) : IPaths
{
    /// <inheritdoc />
    public string Data { get; } = machine.DataDirectory;

    /// <inheritdoc />
    public string Bundles { get; } = Path.GetFullPath(bundles ?? Path.Combine(machine.ApplicationDirectory, "Bundles"));

    /// <inheritdoc />
    public string Recipes { get; } = Path.GetFullPath(recipes ?? Path.Combine(machine.ApplicationDirectory, "Recipes"));

    /// <inheritdoc />
    public string Cache => Path.Combine(Data, "cache");

    /// <inheritdoc />
    public string Staging => Path.Combine(Cache, "build");

    /// <inheritdoc />
    public string Unpack => "/var/tmp";

    /// <inheritdoc />
    public string State => Path.Combine(Data, "state");

    /// <inheritdoc />
    public string Keys => Path.Combine(Data, "keys");
}
