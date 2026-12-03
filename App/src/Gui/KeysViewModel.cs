namespace BlueHeighliner.Bundler;

/// <summary>
/// What the window of trusted keys shows and does.
/// </summary>
internal interface IKeysViewModel : INotifyPropertyChanged
{
    /// <summary>Gets the trusted keys.</summary>
    ObservableCollection<KeyRowViewModel> Keys { get; }

    /// <summary>Gets what the last action did or why it failed, or empty.</summary>
    string Message { get; }

    /// <summary>Gets a value indicating whether no key is trusted.</summary>
    bool IsEmpty { get; }

    /// <summary>Reads the trusted keys again and clears the message.</summary>
    void Load();

    /// <summary>
    /// Asks for a public key file and, after showing its name and fingerprint, trusts it.
    /// </summary>
    /// <returns>A task that completes when the key is trusted or the question was declined.</returns>
    Task Add();

    /// <summary>
    /// Writes this computer's public key to a file that is asked for.
    /// </summary>
    /// <returns>A task that completes when the file is written.</returns>
    Task Export();

    /// <summary>Saves the name typed for a key.</summary>
    /// <param name="key">The row.</param>
    void Rename(KeyRowViewModel key);

    /// <summary>
    /// Stops trusting a key, after asking.
    /// </summary>
    /// <param name="key">The row.</param>
    /// <returns>A task that completes when the key is removed or the question was declined.</returns>
    Task Remove(KeyRowViewModel key);
}

/// <inheritdoc cref="IKeysViewModel" />
internal sealed class KeysViewModel(IBundleSigning signing, IDialogs dialogs, ILog log) : ViewModelBase, IKeysViewModel
{
    private string message = string.Empty;

    /// <inheritdoc />
    public ObservableCollection<KeyRowViewModel> Keys { get; } = [];

    /// <inheritdoc />
    public string Message
    {
        get => message;
        private set => Set(ref message, value);
    }

    /// <inheritdoc />
    public bool IsEmpty => Keys.Count == 0;

    /// <inheritdoc />
    public void Load()
    {
        Message = string.Empty;
        Fill();
    }

    /// <inheritdoc />
    public Task Add()
        => Try(async () =>
        {
            if (await dialogs.PickKeyFile() is not string file)
            {
                return;
            }

            string publicKey = await File.ReadAllTextAsync(file);
            TrustedKey offered = signing.Read(publicKey);
            if (await dialogs.Confirm($"Trust the bundles signed with the key \"{offered.Name}\"? Anyone can give a key any name: compare the fingerprint with the one the build computer shows: {offered.Fingerprint}"))
            {
                Done($"Added the key {signing.Trust(publicKey).Name}");
            }
        });

    /// <inheritdoc />
    public Task Export()
        => Try(async () =>
        {
            string publicKey = signing.PublicKey();
            TrustedKey own = signing.Read(publicKey);
            Fill();
            if (await dialogs.SaveKeyFile($"{own.Name.Replace(' ', '-')}.pem") is string file)
            {
                await File.WriteAllTextAsync(file, publicKey);
                Done($"Wrote the public key of {own.Name} to {file}, fingerprint {own.Fingerprint}");
            }
        });

    /// <inheritdoc />
    public void Rename(KeyRowViewModel key)
    {
        Message = string.Empty;
        try
        {
            if (signing.Rename(key.Fingerprint, key.Name))
            {
                Done($"Saved the name of the key {key.Fingerprint[..8]}");
            }
        }
        catch (Exception exception) when (Expected(exception))
        {
            Report(exception);
        }
    }

    /// <inheritdoc />
    public Task Remove(KeyRowViewModel key)
        => Try(async () =>
        {
            string own = key.IsOwn ? " It is this computer's own key, so the bundles built here will no longer verify here." : string.Empty;
            if (await dialogs.Confirm($"Remove the trusted key \"{key.Name}\"? Bundles signed with it will no longer verify on this computer.{own}"))
            {
                signing.Untrust(key.Fingerprint);
                Done($"Removed the key {key.Name}");
            }
        });

    private void Done(string what)
    {
        Fill();
        Message = what;
        log.Step(what);
    }

    private void Fill()
    {
        Keys.Clear();
        foreach (TrustedKey key in signing.Trusted())
        {
            Keys.Add(new(key));
        }

        Raise(nameof(IsEmpty));
    }

    private async Task Try(Func<Task> work)
    {
        Message = string.Empty;
        try
        {
            await work();
        }
        catch (Exception exception) when (Expected(exception))
        {
            Report(exception);
        }
    }

    private bool Expected(Exception exception)
        => exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException;

    private void Report(Exception exception)
    {
        Message = exception.Message;
        log.Error(exception.Message);
    }
}
