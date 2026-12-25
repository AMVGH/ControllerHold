using System.IO;
using System.Windows;
using System.Windows.Controls;

/// <summary>Settings for the one bar that all Variable buttons share.</summary>
internal partial class BarSettingsWindow : Window
{
    private readonly Engine _engine;
    private Bar? _bar;

    /// <param name="usedBy">The names of the buttons set to Variable.</param>
    public BarSettingsWindow(Engine engine, IReadOnlyList<string> usedBy)
    {
        InitializeComponent();
        _engine = engine;
        _bar = engine.Bar;
        UsedBy.Text = usedBy.Count > 0
            ? $"Used by {string.Join(", ", usedBy)}"
            : "Not used yet. Select a button on the controller and choose Variable.";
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
        var dialog = new BarWindow(_engine) { Owner = this };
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

        var bar = _bar with { EarlyMs = early, NoBarMs = noBar };
        try
        {
            bar.Save();
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            ShowProblem("The bar could not be saved. " + x.Message);
            return;
        }
        _engine.Bar = bar;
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
