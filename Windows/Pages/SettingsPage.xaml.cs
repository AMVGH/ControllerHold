using System.IO;
using System.Windows;
using System.Windows.Controls;

/// <summary>What is not about a single button.</summary>
internal partial class SettingsPage : UserControl, IPage
{
    private readonly Workspace _workspace;
    private readonly Action _useXboxDriver;
    private readonly Func<bool, Task<string>> _checkForUpdate;

    /// <param name="useXboxDriver">Gives the controller its usual driver back.</param>
    /// <param name="checkForUpdate">Looks for a newer version and says what came out of it.</param>
    public SettingsPage(Workspace workspace, Action useXboxDriver, Func<bool, Task<string>> checkForUpdate)
    {
        InitializeComponent();
        _workspace = workspace;
        _useXboxDriver = useXboxDriver;
        _checkForUpdate = checkForUpdate;
        DebugBox.Visibility = DebugMode.IsAvailable ? Visibility.Visible : Visibility.Collapsed;
        Version.Text = $"Inputsmith {UpdateCheck.Installed}";
        ShowDebug();
    }

    public void Refresh()
    {
        XboxDriver.Visibility = _workspace.Engine.Status.OnWinUsb ? Visibility.Visible : Visibility.Collapsed;
        BarText.Text = _workspace.Engine.Bar is { } bar
            ? $"Ready, {bar.Width} by {bar.Height} pixels. Variable holds let go {bar.EarlyMs} ms before it is full."
            : "Not set up in this profile. Buttons and keys set to Variable need it.";
    }

    private void OnBar(object sender, RoutedEventArgs e)
    {
        var kind = _workspace.Engine.Status.Controller is var c && c != PadKind.None ? c : PadKind.PS4;
        var usedBy = _workspace.Current.Buttons.Where(m => m.Mode == HoldMode.Variable).Select(m => m.Source.Label(kind))
            .Concat(_workspace.Current.Keys.Where(m => m.Mode == HoldMode.Variable).Select(m => $"{m.Source.Label()} key")).ToList();
        new BarSettingsWindow(_workspace, usedBy) { Owner = Window.GetWindow(this) }.ShowDialog();
    }

    private void OnResetButtons(object sender, RoutedEventArgs e)
    {
        if (IsSure("all controller buttons")) _workspace.Change(p => p with { Buttons = Mapping.Defaults });
    }

    private void OnResetKeys(object sender, RoutedEventArgs e)
    {
        if (IsSure("all keys")) _workspace.Change(p => p with { Keys = [] });
    }

    private bool IsSure(string what) =>
        MessageBox.Show(Window.GetWindow(this)!, $"Set {what} of {_workspace.Current.Name} back to normal?", "Inputsmith", MessageBoxButton.OKCancel) == MessageBoxResult.OK;

    private void OnXboxDriver(object sender, RoutedEventArgs e) => _useXboxDriver();

    private async void OnUpdateCheck(object sender, RoutedEventArgs e)
    {
        UpdateButton.IsEnabled = false;
        UpdateText.Text = "Checking...";
        UpdateText.Text = await _checkForUpdate(true);
        UpdateButton.IsEnabled = true;
    }

    private void OnDebug(object sender, RoutedEventArgs e) => SetDebug(() => DebugMode.Set(Debug.IsChecked == true));

    private void OnDefense(object sender, RoutedEventArgs e) => SetDebug(() => DebugMode.SetRecordsDefense(Defense.IsChecked == true));

    private void SetDebug(Action set)
    {
        try
        {
            set();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(Window.GetWindow(this)!, "This works now, but could not be saved for next time.\n\n" + e.Message, "Inputsmith");
        }
        ShowDebug();
    }

    private void ShowDebug()
    {
        Debug.IsChecked = DebugMode.IsOn;
        Defense.IsChecked = DebugMode.RecordsDefense;
        Defense.IsEnabled = DebugMode.IsOn;
    }
}