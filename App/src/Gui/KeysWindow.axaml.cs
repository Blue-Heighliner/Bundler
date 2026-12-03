namespace BlueHeighliner.Bundler;

/// <summary>
/// The window of trusted keys: add, rename and remove them, and export this computer's.
/// </summary>
internal sealed partial class KeysWindow : Window
{
    private readonly IKeysViewModel model;

    /// <summary>
    /// Initializes a new instance of the <see cref="KeysWindow" /> class.
    /// </summary>
    /// <param name="model">What the window shows and does.</param>
    public KeysWindow(IKeysViewModel model)
    {
        this.model = model;
        model.Load();
        DataContext = model;
        InitializeComponent();
        this.FindControl<Button>("Add")!.Click += async (_, _) => await model.Add();
        this.FindControl<Button>("Export")!.Click += async (_, _) => await model.Export();
        this.FindControl<Button>("Done")!.Click += (_, _) => Close();
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="KeysWindow" /> class for the XAML previewer.
    /// </summary>
    public KeysWindow()
        => throw new NotSupportedException("the window needs its view model");

    private void OnRenameClick(object? sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: KeyRowViewModel key })
        {
            model.Rename(key);
        }
    }

    private async void OnRemoveClick(object? sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: KeyRowViewModel key })
        {
            await model.Remove(key);
        }
    }

    private void InitializeComponent()
        => AvaloniaXamlLoader.Load(this);
}
