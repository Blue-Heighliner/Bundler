namespace BlueHeighliner.Bundler.Tests;

public sealed class KeysViewModelTests : IDisposable
{
    private readonly TempDirectory directory = new();
    private readonly Mock<IBundleSigning> signing = new();
    private readonly Mock<IDialogs> dialogs = new();
    private readonly Mock<ILog> log = new();
    private readonly List<TrustedKey> trusted = [new() { Name = "desk", Fingerprint = new string('a', 64), IsOwn = true }, new() { Name = "laptop", Fingerprint = new string('b', 64) }];
    private readonly KeysViewModel model;

    public KeysViewModelTests()
    {
        signing.Setup(s => s.Trusted()).Returns(() => [.. trusted]);
        dialogs.Setup(d => d.Confirm(It.IsAny<string>())).ReturnsAsync(true);
        model = new(signing.Object, dialogs.Object, log.Object);
        model.Load();
    }

    public void Dispose()
        => directory.Dispose();

    [Fact]
    public void Load_ListsTheTrustedKeys()
    {
        Assert.Equal(["desk", "laptop"], model.Keys.Select(key => key.Name));
        Assert.True(model.Keys[0].IsOwn);
        Assert.False(model.IsEmpty);
        Assert.Equal(string.Empty, model.Message);
    }

    [Fact]
    public void Load_WithoutKeys_IsEmpty()
    {
        trusted.Clear();

        model.Load();

        Assert.True(model.IsEmpty);
    }

    [Fact]
    public async Task Add_Confirmed_TrustsTheChosenKey()
    {
        dialogs.Setup(d => d.PickKeyFile()).ReturnsAsync(directory.Write("key.pem", "PUBLIC"));
        signing.Setup(s => s.Read("PUBLIC")).Returns(new TrustedKey { Name = "office", Fingerprint = "f1" });
        signing.Setup(s => s.Trust("PUBLIC", null)).Returns(new TrustedKey { Name = "office", Fingerprint = "f1" });

        await model.Add();

        dialogs.Verify(d => d.Confirm(It.Is<string>(question => question.Contains("office") && question.Contains("f1"))), Times.Once);
        signing.Verify(s => s.Trust("PUBLIC", null), Times.Once);
        Assert.Equal("Added the key office", model.Message);
    }

    [Fact]
    public async Task Add_Declined_TrustsNothing()
    {
        dialogs.Setup(d => d.PickKeyFile()).ReturnsAsync(directory.Write("key.pem", "PUBLIC"));
        dialogs.Setup(d => d.Confirm(It.IsAny<string>())).ReturnsAsync(false);
        signing.Setup(s => s.Read("PUBLIC")).Returns(new TrustedKey { Name = "office", Fingerprint = "f1" });

        await model.Add();

        signing.Verify(s => s.Trust(It.IsAny<string>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task Add_NothingChosen_DoesNothing()
    {
        await model.Add();

        signing.Verify(s => s.Read(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Add_AFileThatIsNoKey_SaysSo()
    {
        dialogs.Setup(d => d.PickKeyFile()).ReturnsAsync(directory.Write("key.pem", "junk"));
        signing.Setup(s => s.Read("junk")).Throws(new InvalidDataException("this is not a public key"));

        await model.Add();

        Assert.Equal("this is not a public key", model.Message);
        log.Verify(l => l.Write(LogLevel.Error, "this is not a public key"), Times.Once);
    }

    [Fact]
    public async Task AnAction_ClearsWhatTheLastOneSaid()
    {
        dialogs.Setup(d => d.PickKeyFile()).ReturnsAsync(directory.Write("key.pem", "junk"));
        signing.Setup(s => s.Read("junk")).Throws(new InvalidDataException("this is not a public key"));
        await model.Add();
        dialogs.Setup(d => d.PickKeyFile()).ReturnsAsync((string?)null);

        await model.Add();

        Assert.Equal(string.Empty, model.Message);
    }

    [Fact]
    public async Task Export_SuggestsTheKeyNameAndWritesTheKey()
    {
        signing.Setup(s => s.PublicKey()).Returns("PUBLIC");
        signing.Setup(s => s.Read("PUBLIC")).Returns(new TrustedKey { Name = "office desk", Fingerprint = "f1" });
        dialogs.Setup(d => d.SaveKeyFile("office-desk.pem")).ReturnsAsync(directory.Combine("out.pem"));

        await model.Export();

        Assert.Equal("PUBLIC", File.ReadAllText(directory.Combine("out.pem")));
        Assert.Contains("office desk", model.Message);
    }

    [Fact]
    public void Rename_SavesWhatWasTyped()
    {
        signing.Setup(s => s.Rename(trusted[1].Fingerprint, "travel")).Returns(true);
        model.Keys[1].Name = "travel";

        model.Rename(model.Keys[1]);

        signing.Verify(s => s.Rename(trusted[1].Fingerprint, "travel"), Times.Once);
        Assert.StartsWith("Saved the name", model.Message);
    }

    [Fact]
    public void Rename_ANameThatCannotBe_SaysSo()
    {
        signing.Setup(s => s.Rename(It.IsAny<string>(), It.IsAny<string>())).Throws(new ArgumentException("'' cannot be the name of a key"));
        model.Keys[1].Name = null!;

        model.Rename(model.Keys[1]);

        Assert.Equal("'' cannot be the name of a key", model.Message);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task Remove_AsksAndWarnsAboutItsOwnKey(int index, bool own)
    {
        KeyRowViewModel row = model.Keys[index];

        await model.Remove(row);

        dialogs.Verify(d => d.Confirm(It.Is<string>(question => question.Contains(row.Name) && question.Contains("own key") == own)), Times.Once);
        signing.Verify(s => s.Untrust(row.Fingerprint), Times.Once);
    }

    [Fact]
    public async Task Remove_Declined_KeepsTheKey()
    {
        dialogs.Setup(d => d.Confirm(It.IsAny<string>())).ReturnsAsync(false);

        await model.Remove(model.Keys[0]);

        signing.Verify(s => s.Untrust(It.IsAny<string>()), Times.Never);
    }
}
