namespace BlueHeighliner.Bundler;

/// <summary>
/// Computes file checksums.
/// </summary>
internal interface IHashing
{
    /// <summary>
    /// Computes the SHA-256 of a file.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="cancellation">Stops the work when cancelled.</param>
    /// <returns>The hash in lower case hexadecimal.</returns>
    Task<string> Sha256(string path, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Hashing : IHashing
{
    /// <inheritdoc />
    public async Task<string> Sha256(string path, CancellationToken cancellation = default)
    {
        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, useAsync: true);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellation));
    }
}
