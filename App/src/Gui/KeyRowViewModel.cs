namespace BlueHeighliner.Bundler;

/// <summary>
/// One trusted key in the window of keys.
/// </summary>
/// <param name="key">What the row shows.</param>
internal sealed class KeyRowViewModel(TrustedKey key) : ViewModelBase
{
    private string name = key.Name;

    /// <summary>Gets the fingerprint.</summary>
    public string Fingerprint => key.Fingerprint;

    /// <summary>Gets a value indicating whether it is this computer's own key.</summary>
    public bool IsOwn => key.IsOwn;

    /// <summary>Gets or sets the name as typed.</summary>
    public string Name
    {
        get => name;
        set => Set(ref name, value ?? string.Empty);
    }
}
