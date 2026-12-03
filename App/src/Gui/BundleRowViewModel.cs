namespace BlueHeighliner.Bundler;

/// <summary>
/// One bundle in the window: a row of the list and the details shown for it.
/// </summary>
/// <param name="status">What the row shows.</param>
/// <param name="services">The services the bundle installs.</param>
/// <param name="isSelected">Whether the row starts out ticked.</param>
internal sealed class BundleRowViewModel(BundleStatus status, IReadOnlyList<ServiceRow> services, bool isSelected) : ViewModelBase
{
    private bool selected = isSelected;

    /// <summary>Gets the bundle name.</summary>
    public string Name => status.Name;

    /// <summary>Gets the description.</summary>
    public string Description => status.Description;

    /// <summary>Gets the system the bundle is made for, such as <c>Ubuntu 24.04</c>.</summary>
    public string Target => status.Target;

    /// <summary>Gets a value indicating whether the signature of the bundle file does not verify.</summary>
    public bool IsUnverified => status.SignatureWarning is not null;

    /// <summary>Gets the warning about a signature that does not verify, or empty.</summary>
    public string SignatureWarning => status.SignatureWarning is string problem ? $"No verified signature: {problem}. Nothing shows who made this bundle file or that it is unchanged, and installing it asks first." : string.Empty;

    /// <summary>Gets the bundles it needs, as text.</summary>
    public string Dependencies => status.Requires.Count == 0 ? "None" : string.Join(", ", status.Requires);

    /// <summary>Gets the services it installs.</summary>
    public IReadOnlyList<ServiceRow> Services { get; } = services;

    /// <summary>Gets the name of the badge kind (<c>Missing</c>, <c>Available</c>, <c>Installed</c> or <c>Outdated</c>), used to color it.</summary>
    public string Kind => status.State switch
    {
        BundleStanding.NotBuilt => "Missing",
        BundleStanding.Installed => "Installed",
        BundleStanding.Outdated => "Outdated",
        _ => "Available",
    };

    /// <summary>Gets the text of the badge: <c>missing</c> (no file in the Bundles folder), <c>available</c> (a file that is not installed yet), <c>installed</c> or <c>outdated</c> (installed, but the file is newer than the install).</summary>
    public string Badge => Kind.ToLowerInvariant();

    /// <summary>
    /// Gets when the bundle file in the Bundles folder was last changed, as date and time, with the number of parts when it is in
    /// parts and what is wrong when they are incomplete, or a note that there is no file.
    /// </summary>
    public string BundleFile
        => status.FileModified is DateTime time
            ? time.ToString("yyyy-MM-dd HH:mm") + (status.FileCount > 1 ? $", {status.FileCount} parts" : string.Empty) + (status.FileProblem is string problem ? $", incomplete: {problem}" : string.Empty)
            : "None in the Bundles folder";

    /// <summary>Gets or sets a value indicating whether the row is ticked.</summary>
    public bool IsSelected
    {
        get => selected;
        set => Set(ref selected, value);
    }
}
