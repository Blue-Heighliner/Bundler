namespace BlueHeighliner.Bundler;

/// <summary>
/// Signs the checksums of the bundles this computer builds and tells whether a signature comes from a key this computer trusts. The
/// keys are in the app data folder: this computer's own signing key, made at its first use, and the public keys it trusts. A key is
/// identified by its fingerprint, the SHA-256 of its public half, and has a name for people, which its public key file carries in a
/// <c>name:</c> line before the key.
/// </summary>
internal interface IBundleSigning
{
    /// <summary>
    /// Signs the checksums of a bundle with this computer's key, which is made (and trusted here) when there is none yet.
    /// </summary>
    /// <param name="checksums">The content of <c>SHA256SUMS</c>.</param>
    /// <returns>The content of the signature file: the fingerprint of the key and the signature, one line each.</returns>
    string Sign(string checksums);

    /// <summary>
    /// Tells why a signature does not verify.
    /// </summary>
    /// <param name="checksums">The content of <c>SHA256SUMS</c>.</param>
    /// <param name="signature">The content of the signature file, or <see langword="null" /> when there is none.</param>
    /// <returns><see langword="null" /> when a trusted key made the signature of exactly these checksums, else what is wrong.</returns>
    string? Problem(string checksums, string? signature);

    /// <summary>
    /// Tells whether this computer's own key signed these checksums, so a bundle need not be written again.
    /// </summary>
    /// <param name="checksums">The content of <c>SHA256SUMS</c>.</param>
    /// <param name="signature">The content of the signature file, or <see langword="null" /> when there is none.</param>
    /// <returns>Whether it did.</returns>
    bool IsOwn(string checksums, string? signature);

    /// <summary>
    /// Gives the public half of this computer's signing key, making the key when there is none yet.
    /// </summary>
    /// <returns>The public key file: the name and the key in PEM form, to carry to the computers that install what this one builds.</returns>
    string PublicKey();

    /// <summary>
    /// Reads a public key file without trusting it.
    /// </summary>
    /// <param name="publicKey">The content of the file.</param>
    /// <returns>Its name and fingerprint.</returns>
    /// <exception cref="InvalidDataException">It is not a public key of the kind bundles are signed with.</exception>
    TrustedKey Read(string publicKey);

    /// <summary>
    /// Trusts a public key: bundles it signed verify.
    /// </summary>
    /// <param name="publicKey">The content of the public key file.</param>
    /// <param name="name">The name to give it, or <see langword="null" /> for the name in the file.</param>
    /// <returns>The key as it is now trusted.</returns>
    /// <exception cref="InvalidDataException">It is not a public key of the kind bundles are signed with.</exception>
    TrustedKey Trust(string publicKey, string? name = null);

    /// <summary>Stops trusting a key.</summary>
    /// <param name="fingerprint">Its fingerprint.</param>
    /// <returns>Whether it was trusted.</returns>
    bool Untrust(string fingerprint);

    /// <summary>Gives a trusted key, or this computer's own, another name.</summary>
    /// <param name="fingerprint">Its fingerprint.</param>
    /// <param name="name">The new name. Characters other than letters, digits, spaces, dots, dashes and underscores are dropped.</param>
    /// <returns>Whether there is such a key.</returns>
    /// <exception cref="ArgumentException">Nothing of the name is left.</exception>
    bool Rename(string fingerprint, string name);

    /// <summary>Lists the keys this computer trusts.</summary>
    /// <returns>The keys by name.</returns>
    IReadOnlyList<TrustedKey> Trusted();
}

/// <inheritdoc />
internal sealed partial class BundleSigning(IPaths paths) : IBundleSigning
{
    private readonly string nameLine = "name:";

    private readonly string unnamed = "unnamed key";

    private readonly int longestName = 40;

    private string SigningKey => Path.Combine(paths.Keys, "signing.pem");

    private string SigningName => Path.Combine(paths.Keys, "signing.name");

    private string TrustedFolder => Path.Combine(paths.Keys, "trusted");

    /// <inheritdoc />
    public string Sign(string checksums)
    {
        using ECDsa key = OwnKey();
        byte[] signature = key.SignData(Encoding.UTF8.GetBytes(checksums), HashAlgorithmName.SHA384);
        return $"{Fingerprint(key)}\n{Convert.ToBase64String(signature)}\n";
    }

    /// <inheritdoc />
    public string? Problem(string checksums, string? signature)
    {
        if (signature is null)
        {
            return "it is not signed";
        }

        if (Parse(signature) is not (string fingerprint, byte[] bytes))
        {
            return "its signature cannot be read";
        }

        if (Entries().FirstOrDefault(entry => entry.Fingerprint == fingerprint) is not (string file, _, _))
        {
            return $"it is signed by a key this computer does not trust ({fingerprint}); if you have the build computer's public key, add that first";
        }

        using ECDsa key = Load(File.ReadAllText(file));
        return key.VerifyData(Encoding.UTF8.GetBytes(checksums), bytes, HashAlgorithmName.SHA384) ? null : "its signature does not match its content: it was changed or damaged after it was built";
    }

    /// <inheritdoc />
    public bool IsOwn(string checksums, string? signature)
    {
        if (!File.Exists(SigningKey) || signature is null || Parse(signature) is not (string fingerprint, byte[] bytes))
        {
            return false;
        }

        using ECDsa key = OwnKey();
        return fingerprint == Fingerprint(key) && key.VerifyData(Encoding.UTF8.GetBytes(checksums), bytes, HashAlgorithmName.SHA384);
    }

    /// <inheritdoc />
    public string PublicKey()
    {
        using ECDsa key = OwnKey();
        return Format(OwnName(), key);
    }

    /// <inheritdoc />
    public TrustedKey Read(string publicKey)
    {
        using ECDsa key = Load(publicKey);
        string fingerprint = Fingerprint(key);
        bool own = fingerprint == OwnFingerprint();
        return new() { Name = own ? OwnName() : NameIn(publicKey), Fingerprint = fingerprint, IsOwn = own };
    }

    /// <inheritdoc />
    public TrustedKey Trust(string publicKey, string? name = null)
    {
        TrustedKey offered = Read(publicKey);
        TrustedKey trusted = offered with { Name = name is null ? offered.Name : Clean(name) ?? throw new ArgumentException($"'{name}' cannot be the name of a key") };
        using ECDsa key = Load(publicKey);
        if (trusted.IsOwn)
        {
            File.WriteAllText(SigningName, trusted.Name + "\n");
        }

        Remove(trusted.Fingerprint);
        Write(trusted, key);
        return trusted;
    }

    /// <inheritdoc />
    public bool Untrust(string fingerprint)
        => Remove(fingerprint);

    /// <inheritdoc />
    public bool Rename(string fingerprint, string name)
    {
        string cleaned = Clean(name) ?? throw new ArgumentException($"'{name}' cannot be the name of a key");
        bool own = fingerprint == OwnFingerprint();
        if (own)
        {
            File.WriteAllText(SigningName, cleaned + "\n");
        }

        if (Entries().FirstOrDefault(entry => entry.Fingerprint == fingerprint) is not (string file, _, _))
        {
            return own;
        }

        using ECDsa key = Load(File.ReadAllText(file));
        Remove(fingerprint);
        Write(new() { Name = cleaned, Fingerprint = fingerprint, IsOwn = own }, key);
        return true;
    }

    /// <inheritdoc />
    public IReadOnlyList<TrustedKey> Trusted()
    {
        string? own = OwnFingerprint();
        return [.. Entries()
            .DistinctBy(entry => entry.Fingerprint)
            .Select(entry => new TrustedKey { Name = entry.Fingerprint == own ? OwnName() : entry.Name, Fingerprint = entry.Fingerprint, IsOwn = entry.Fingerprint == own })
            .OrderBy(key => key.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(key => key.Fingerprint, StringComparer.Ordinal)];
    }

    [GeneratedRegex(@"^[0-9a-f]{64}\z")]
    private static partial Regex FingerprintPattern();

    [GeneratedRegex(@"[^\p{L}\p{N} ._-]")]
    private static partial Regex NotInAName();

    private List<(string File, string Fingerprint, string Name)> Entries()
    {
        List<(string, string, string)> entries = [];
        if (!Directory.Exists(TrustedFolder))
        {
            return entries;
        }

        foreach (string file in Directory.EnumerateFiles(TrustedFolder, "*.pem").Order(StringComparer.Ordinal))
        {
            try
            {
                string text = File.ReadAllText(file);
                using ECDsa key = Load(text);
                entries.Add((file, Fingerprint(key), NameIn(text)));
            }
            catch (InvalidDataException)
            {
            }
        }

        return entries;
    }

    private bool Remove(string fingerprint)
    {
        List<(string File, string Fingerprint, string Name)> found = [.. Entries().Where(entry => entry.Fingerprint == fingerprint)];
        foreach ((string file, _, _) in found)
        {
            File.Delete(file);
        }

        return found.Count > 0;
    }

    private void Write(TrustedKey trusted, ECDsa key)
    {
        Directory.CreateDirectory(TrustedFolder);
        string readable = trusted.Name.Replace(' ', '-').TrimStart('.', '-');
        string file = Path.Combine(TrustedFolder, $"{readable}.pem");
        for (int number = 2; File.Exists(file); number++)
        {
            file = Path.Combine(TrustedFolder, $"{readable}-{number}.pem");
        }

        File.WriteAllText(file, Format(trusted.Name, key));
    }

    private string Format(string name, ECDsa key)
        => $"{nameLine} {name}\n{key.ExportSubjectPublicKeyInfoPem()}\n";

    private string NameIn(string publicKey)
        => publicKey.Split('\n').TakeWhile(line => !line.StartsWith("-----", StringComparison.Ordinal)).FirstOrDefault(line => line.StartsWith(nameLine, StringComparison.Ordinal)) is string line
            ? Clean(line[nameLine.Length..]) ?? unnamed
            : unnamed;

    private string? Clean(string name)
    {
        string kept = NotInAName().Replace(name, string.Empty).Trim();
        kept = kept[..Math.Min(kept.Length, longestName)].Trim();
        return kept.Any(char.IsLetterOrDigit) ? kept : null;
    }

    private string OwnName()
        => (File.Exists(SigningName) ? Clean(File.ReadAllText(SigningName)) : null) ?? Clean(Environment.MachineName) ?? unnamed;

    private string? OwnFingerprint()
    {
        if (!File.Exists(SigningKey))
        {
            return null;
        }

        using ECDsa key = OwnKey();
        return Fingerprint(key);
    }

    private (string Fingerprint, byte[] Signature)? Parse(string signature)
    {
        string[] lines = signature.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length != 2 || !FingerprintPattern().IsMatch(lines[0]))
        {
            return null;
        }

        byte[] bytes = new byte[lines[1].Length];
        return Convert.TryFromBase64String(lines[1], bytes, out int length) ? (lines[0], bytes[..length]) : null;
    }

    private ECDsa OwnKey()
    {
        if (File.Exists(SigningKey))
        {
            ECDsa existing = ECDsa.Create();
            existing.ImportFromPem(File.ReadAllText(SigningKey));
            return existing;
        }

        ECDsa made = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        Directory.CreateDirectory(paths.Keys);
        FileStreamOptions options = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using (StreamWriter writer = new(SigningKey, options))
        {
            writer.Write(made.ExportPkcs8PrivateKeyPem() + "\n");
        }

        Write(new() { Name = OwnName(), Fingerprint = Fingerprint(made), IsOwn = true }, made);
        return made;
    }

    private ECDsa Load(string publicKey)
    {
        if (publicKey.Contains("PRIVATE KEY-----", StringComparison.Ordinal))
        {
            throw new InvalidDataException("this is a private key, which stays on the build computer: use the public key that \"Bundler key export FILE\" writes");
        }

        ECDsa key = ECDsa.Create();
        try
        {
            key.ImportFromPem(publicKey);
            _ = key.ExportSubjectPublicKeyInfo();
            return key;
        }
        catch (Exception exception) when (exception is ArgumentException or CryptographicException)
        {
            key.Dispose();
            throw new InvalidDataException("this is not a public key that bundles are signed with", exception);
        }
    }

    private string Fingerprint(ECDsa key)
        => Convert.ToHexStringLower(SHA256.HashData(key.ExportSubjectPublicKeyInfo()));
}
