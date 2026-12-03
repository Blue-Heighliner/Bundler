namespace BlueHeighliner.Bundler;

/// <summary>
/// Asks the person in front of the window a question.
/// </summary>
internal interface IDialogs
{
    /// <summary>
    /// Gets or sets the window the dialogs open over.
    /// </summary>
    Window? Owner { get; set; }

    /// <summary>
    /// Asks a yes or no question.
    /// </summary>
    /// <param name="question">The question.</param>
    /// <returns><see langword="true" /> when the answer is yes.</returns>
    Task<bool> Confirm(string question);

    /// <summary>
    /// Shows a warning and asks whether to go ahead anyway. No is the default answer.
    /// </summary>
    /// <param name="question">The warning, ending in the question.</param>
    /// <returns><see langword="true" /> only when the person says yes.</returns>
    Task<bool> ConfirmRisk(string question);

    /// <summary>
    /// Shows the window of trusted keys until it is closed; the other dialogs open over it meanwhile.
    /// </summary>
    /// <param name="keys">What the window shows and does.</param>
    /// <returns>A task that completes when the window is closed.</returns>
    Task ShowKeys(IKeysViewModel keys);

    /// <summary>
    /// Asks which public key file to trust.
    /// </summary>
    /// <returns>The path, or <see langword="null" /> when none was chosen.</returns>
    Task<string?> PickKeyFile();

    /// <summary>
    /// Asks where to write this computer's public key.
    /// </summary>
    /// <param name="suggested">The file name to suggest.</param>
    /// <returns>The path, or <see langword="null" /> when none was chosen.</returns>
    Task<string?> SaveKeyFile(string suggested);

    /// <summary>
    /// Shows the full texts of licenses in one window with a tab for each.
    /// </summary>
    /// <param name="title">What the licenses belong to.</param>
    /// <param name="licenses">The short names of the licenses, one tab each.</param>
    /// <param name="selected">The license whose tab is shown first.</param>
    /// <param name="texts">The full texts of the bundle's licenses, by short name.</param>
    /// <returns>A task that completes when the window is closed.</returns>
    Task ShowLicenses(string title, IReadOnlyList<string> licenses, string selected, IReadOnlyDictionary<string, string> texts);
}

/// <inheritdoc />
internal sealed class Dialogs : IDialogs
{
    /// <inheritdoc />
    public Window? Owner { get; set; }

    /// <inheritdoc />
    public async Task<bool> Confirm(string question)
    {
        if (Owner is null)
        {
            return true;
        }

        ConfirmDialog dialog = new() { Question = question };
        return await dialog.ShowDialog<bool>(Owner);
    }

    /// <inheritdoc />
    public async Task<bool> ConfirmRisk(string question)
    {
        if (Owner is null)
        {
            return false;
        }

        ConfirmDialog dialog = new() { Question = question, Risky = true };
        return await dialog.ShowDialog<bool>(Owner);
    }

    /// <inheritdoc />
    public async Task ShowKeys(IKeysViewModel keys)
    {
        if (Owner is not Window below)
        {
            return;
        }

        KeysWindow window = new(keys);
        Owner = window;
        try
        {
            await window.ShowDialog(below);
        }
        finally
        {
            Owner = below;
        }
    }

    /// <inheritdoc />
    public async Task<string?> PickKeyFile()
    {
        if (Owner is null)
        {
            return null;
        }

        IReadOnlyList<IStorageFile> chosen = await Owner.StorageProvider.OpenFilePickerAsync(new() { Title = "Public key to trust", AllowMultiple = false });
        return chosen.Count == 0 ? null : chosen[0].TryGetLocalPath();
    }

    /// <inheritdoc />
    public async Task<string?> SaveKeyFile(string suggested)
    {
        if (Owner is null)
        {
            return null;
        }

        IStorageFile? chosen = await Owner.StorageProvider.SaveFilePickerAsync(new() { Title = "Write this computer's public key", SuggestedFileName = suggested });
        return chosen?.TryGetLocalPath();
    }

    /// <inheritdoc />
    public async Task ShowLicenses(string title, IReadOnlyList<string> licenses, string selected, IReadOnlyDictionary<string, string> texts)
    {
        if (Owner is null)
        {
            return;
        }

        LicenseWindow window = new(title, [.. licenses.Select(license => (license, texts.GetValueOrDefault(license) ?? $"The text of {license} is not included in this bundle."))], selected);
        await window.ShowDialog(Owner);
    }
}
