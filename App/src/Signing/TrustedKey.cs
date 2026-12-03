namespace BlueHeighliner.Bundler;

/// <summary>
/// A public key as a person sees it.
/// </summary>
internal sealed record TrustedKey
{
    /// <summary>Gets the name a person gave the key. It is for people only: anyone can give a key any name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the fingerprint, the SHA-256 of the key, which is what identifies it.</summary>
    public required string Fingerprint { get; init; }

    /// <summary>Gets a value indicating whether it is the public half of this computer's signing key.</summary>
    public bool IsOwn { get; init; }
}
