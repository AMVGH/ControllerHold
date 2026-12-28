using System.Windows;
using System.Windows.Controls;

/// <summary>Settings for the one bar that all Variable buttons of a profile share.</summary>
internal partial class BarSettingsWindow : Window
{
    private readonly Workspace _workspace;
    private Bar? _bar;

    /// <param name="usedBy">The names of the buttons and keys set to Variable.</param>
    public BarSettingsWindow(Workspace workspace, IReadOnlyList<string> usedBy)
    {
        InitializeComponent();
        _workspace = workspace;
        _bar = workspace.Current.Bar;
        UsedBy.Text = usedBy.Count > 0
            ? $"Used by {string.Join(", ", usedBy)}"
            : "Not used yet. Select a button or key and choose Variable.";
        Early.Text = (_bar?.EarlyMs ?? Bar.DefaultEarlyMs).ToString();
        NoBar.Text = (_bar?.NoBarMs ?? Bar.DefaultNoBarMs).ToString();
        ShowBar();
    }

    private void ShowBar()
    {
        SetUp.Content = _bar is null ? "Set up bar" : "Set up again";
        BarText.Text = _bar is null ? "Not set up yet" : $"Ready, {_bar.Width} by {_bar.Height} pixels";
    }

    private void OnSetUp(object sender, RoutedEventArgs e)
    {
        var dialog = new BarWindow(_workspace.Engine) { Owner = this };
        if (dialog.ShowDialog() == true) _bar = dialog.Result;
        Problem.Visibility = Visibility.Collapsed;
        ShowBar();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (_bar is null)
        {
            ShowProblem("Set up the bar first.");
            return;
        }
        if (Read(Early, 0, Bar.MaxEarlyMs, "how early to let go") is not { } early) return;
        if (Read(NoBar, Bar.MinNoBarMs, Bar.MaxNoBarMs, "how long to hold without a bar") is not { } noBar) return;

        _workspace.Change(p => p with { Bar = _bar with { EarlyMs = early, NoBarMs = noBar } });
        DialogResult = true;
    }

    private int? Read(TextBox box, int min, int max, string what)
    {
        if (int.TryParse(box.Text, out int value) && value >= min && value <= max) return value;
        ShowProblem($"Enter {what}, from {min} to {max} ms.");
        box.Focus();
        box.SelectAll();
        return null;
    }

    private void ShowProblem(string text)
    {
        Problem.Text = text;
        Problem.Visibility = Visibility.Visible;
    }
}
