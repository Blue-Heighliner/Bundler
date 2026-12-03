namespace BlueHeighliner.Bundler.Tests;

public sealed class BundleSigningTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly BundleSigning build;
    private readonly BundleSigning target;

    public BundleSigningTests()
    {
        build = Computer("build");
        target = Computer("target");
    }

    public void Dispose()
        => directory.Dispose();

    private BundleSigning Computer(string name)
    {
        Mock<IPaths> paths = new();
        paths.SetupGet(p => p.Keys).Returns(directory.Combine(name, "keys"));
        return new(paths.Object);
    }

    [Fact]
    public void Sign_OnTheSameComputer_IsTrustedAndItsOwn()
    {
        string signature = build.Sign("abc  ./a\n");

        Assert.Null(build.Problem("abc  ./a\n", signature));
        Assert.True(build.IsOwn("abc  ./a\n", signature));
        Assert.Equal([build.Read(build.PublicKey()).Fingerprint], build.Trusted().Select(key => key.Fingerprint));
    }

    [Fact]
    public void Sign_MakesAPrivateKeyOnlyItsOwnerCanRead()
    {
        build.Sign("x");

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(directory.Combine("build", "keys", "signing.pem")));
    }

    [Fact]
    public void Sign_KeepsTheSameKey()
    {
        string key = build.PublicKey();
        build.Sign("x");

        Assert.Equal(key, Computer("build").PublicKey());
    }

    [Fact]
    public void Problem_ASignatureOfAnotherComputer_IsRefusedUntilItsKeyIsTrusted()
    {
        string signature = build.Sign("sums");
        string fingerprint = build.Read(build.PublicKey()).Fingerprint;

        string problem = target.Problem("sums", signature)!;

        Assert.Contains(fingerprint, problem);
        Assert.Contains("does not trust", problem);
        Assert.Equal(fingerprint, target.Trust(build.PublicKey()).Fingerprint);
        Assert.Null(target.Problem("sums", signature));
        Assert.False(target.IsOwn("sums", signature));
    }

    [Fact]
    public void Problem_ChangedChecksums_AreRefused()
    {
        string signature = build.Sign("sums");

        Assert.Contains("does not match", build.Problem("other sums", signature));
        Assert.False(build.IsOwn("other sums", signature));
    }

    [Fact]
    public void Problem_ASignatureByAKeyThatClaimsATrustedFingerprint_IsRefused()
    {
        string trusted = build.Read(build.PublicKey()).Fingerprint;
        target.Trust(build.PublicKey());
        string forged = Computer("attacker").Sign("sums").Split('\n')[1];

        Assert.Contains("does not match", target.Problem("sums", $"{trusted}\n{forged}\n"));
    }

    [Fact]
    public void Problem_NoSignature_SaysToBuildAgain()
        => Assert.Contains("not signed", target.Problem("sums", null));

    [Theory]
    [InlineData("")]
    [InlineData("../../etc/passwd\nAAAA\n")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000\nnot base64!\n")]
    public void Problem_AMalformedSignature_IsRefused(string signature)
        => Assert.Contains("cannot be read", target.Problem("sums", signature));

    [Fact]
    public void Trust_APrivateKey_IsRefused()
    {
        using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP384);

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => target.Trust(key.ExportPkcs8PrivateKeyPem()));

        Assert.Contains("private key", error.Message);
        Assert.Empty(target.Trusted());
    }

    [Fact]
    public void Trust_SomethingThatIsNotAKey_IsRefused()
        => Assert.Throws<InvalidDataException>(() => target.Trust("hello"));

    [Fact]
    public void Untrust_RemovesTheKey()
    {
        string fingerprint = target.Trust(build.PublicKey()).Fingerprint;

        Assert.True(target.Untrust(fingerprint));
        Assert.False(target.Untrust(fingerprint));
        Assert.False(target.Untrust("../signing"));
        Assert.Empty(target.Trusted());
    }

    [Fact]
    public void PublicKey_IsNamedAfterTheComputerAndKeptInAReadableFile()
    {
        string publicKey = build.PublicKey();
        TrustedKey key = build.Read(publicKey);

        Assert.True(key.IsOwn);
        Assert.StartsWith($"name: {key.Name}\n-----BEGIN PUBLIC KEY-----", publicKey);
        Assert.Contains(key.Name[..1], Environment.MachineName);
        Assert.Equal($"{key.Name.Replace(' ', '-')}.pem", Path.GetFileName(Assert.Single(Directory.EnumerateFiles(directory.Combine("build", "keys", "trusted")))));
    }

    [Fact]
    public void Trust_KeepsTheNameInTheFile()
    {
        build.PublicKey();
        build.Rename(build.Read(build.PublicKey()).Fingerprint, "Office desktop");

        TrustedKey trusted = target.Trust(build.PublicKey());

        Assert.Equal("Office desktop", trusted.Name);
        Assert.False(trusted.IsOwn);
        Assert.Equal(trusted, Assert.Single(target.Trusted()));
        Assert.Equal("Office-desktop.pem", Path.GetFileName(Assert.Single(Directory.EnumerateFiles(directory.Combine("target", "keys", "trusted")))));
    }

    [Fact]
    public void Trust_WithAName_UsesItInsteadOfTheOneInTheFile()
        => Assert.Equal("laptop", target.Trust(build.PublicKey(), "laptop").Name);

    [Fact]
    public void Trust_TheSameKeyTwice_KeepsOneFile()
    {
        target.Trust(build.PublicKey(), "first");
        target.Trust(build.PublicKey(), "second");

        Assert.Equal("second", Assert.Single(target.Trusted()).Name);
        Assert.Single(Directory.EnumerateFiles(directory.Combine("target", "keys", "trusted")));
    }

    [Fact]
    public void Trust_TwoKeysOfOneName_KeepsBoth()
    {
        string first = target.Trust(build.PublicKey(), "desk").Fingerprint;
        string second = target.Trust(Computer("other").PublicKey(), "desk").Fingerprint;

        Assert.Equal(new[] { first, second }.Order(StringComparer.Ordinal), target.Trusted().Select(key => key.Fingerprint));
        Assert.Equal(["desk-2.pem", "desk.pem"], Directory.EnumerateFiles(directory.Combine("target", "keys", "trusted")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("../../etc/passwd", "....etcpasswd")]
    [InlineData("a\nb", "ab")]
    [InlineData("  spaced out  ", "spaced out")]
    [InlineData("0123456789012345678901234567890123456789extra", "0123456789012345678901234567890123456789")]
    public void Rename_KeepsOnlyWhatIsSafeInAName(string typed, string kept)
    {
        string fingerprint = target.Trust(build.PublicKey()).Fingerprint;

        Assert.True(target.Rename(fingerprint, typed));

        Assert.Equal(kept, Assert.Single(target.Trusted()).Name);
        string file = Assert.Single(Directory.EnumerateFiles(directory.Combine("target", "keys"), "*.pem", SearchOption.AllDirectories));
        Assert.Equal(directory.Combine("target", "keys", "trusted"), Path.GetDirectoryName(file));
        Assert.False(Path.GetFileName(file).StartsWith('.'));
    }

    [Theory]
    [InlineData("")]
    [InlineData("///")]
    [InlineData("...")]
    public void Rename_ANameWithNothingLeft_IsRefused(string typed)
    {
        string fingerprint = target.Trust(build.PublicKey()).Fingerprint;

        Assert.Throws<ArgumentException>(() => target.Rename(fingerprint, typed));
    }

    [Fact]
    public void Rename_AnUnknownKey_DoesNothing()
        => Assert.False(target.Rename(new string('0', 64), "name"));

    [Fact]
    public void Rename_ItsOwnKey_IsKeptWhenTheKeyIsNoLongerTrusted()
    {
        string fingerprint = build.Read(build.PublicKey()).Fingerprint;
        build.Rename(fingerprint, "desk");
        build.Untrust(fingerprint);

        Assert.Equal("desk", build.Read(build.PublicKey()).Name);
    }

    [Fact]
    public void Trusted_AKeyFileWithoutAName_IsListedAsUnnamed()
    {
        string publicKey = build.PublicKey();
        directory.Write("target/keys/trusted/old.pem", publicKey[publicKey.IndexOf('-')..]);

        Assert.Equal("unnamed key", Assert.Single(target.Trusted()).Name);
        Assert.Null(target.Problem("sums", build.Sign("sums")));
    }
}

