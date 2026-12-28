using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

/// <summary>A table of what every press turned into.</summary>
internal partial class LogPage : UserControl, IPage
{
    private readonly ObservableCollection<Row> _rows = [];
    private readonly Brush _bad;
    private LogEntry? _newest;
    private int _version = -1;

    public LogPage()
    {
        InitializeComponent();
        _bad = (Brush)FindResource("Accent.Text");
        Rows.ItemsSource = _rows;
    }

    private sealed record Row(LogEntry Entry, string Time, string Input, string Mode, string Press, string Held, string Bar, string Result, Brush Color);

    /// <summary>Counts the timed shots, and how many of them were let go at the right moment.</summary>
    public static (int Hits, int Shots) Count(IEnumerable<LogEntry> entries)
    {
        var shots = entries.Where(IsShot).ToList();
        return (shots.Count(e => e.Result == LogResult.Hit), shots.Count);
    }

    private static bool IsShot(LogEntry entry) => entry.Result is LogResult.Hit or LogResult.Early or LogResult.Late;

    public void Refresh()
    {
        int version = SessionLog.Version;
        if (version == _version) return;
        _version = version;

        var entries = SessionLog.Newest();
        var (hits, shots) = Count(entries);
        Rate.Text = shots == 0 ? "No shots yet" : $"{100.0 * hits / shots:0}% on time";
        Totals.Text = shots == 0 ? "" : $"{hits} hit, {entries.Count(e => e.Result == LogResult.Early)} early, {entries.Count(e => e.Result == LogResult.Late)} late";

        // Only adds what is new, so that the table stays where it was scrolled to.
        var added = entries.TakeWhile(e => !ReferenceEquals(e, _newest)).ToList();
        if (added.Count == entries.Count) _rows.Clear();
        foreach (var entry in added.AsEnumerable().Reverse())
            if (ShotsOnly.IsChecked != true || IsShot(entry)) _rows.Insert(0, Describe(entry));
        while (_rows.Count > SessionLog.MaxEntries) _rows.RemoveAt(_rows.Count - 1);
        _newest = entries.FirstOrDefault();
        Empty.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private Row Describe(LogEntry e)
    {
        static string Ms(double? ms) => ms is { } value ? $"{value:0} ms" : "\u2013";
        var (result, color) = e.Result switch
        {
            LogResult.Hit => ("Hit", MainWindow.Ready),
            LogResult.Early => ("Early", _bad),
            LogResult.Late => ("Late", _bad),
            LogResult.NoBar => ("No bar", MainWindow.Off),
            LogResult.Unclear => ("Unclear", MainWindow.Off),
            LogResult.Replaced => ("Next press took over", MainWindow.Off),
            _ => ("\u2013", MainWindow.Off),
        };
        string mode = e.Mode == HoldMode.Fixed ? "Fixed time" : e.Mode == HoldMode.Rapid ? "Rapid fire" : e.Mode.ToString();
        return new Row(e, e.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture), e.Input, mode,
            Ms(e.PressMs), Ms(e.HeldMs), e.BarPercent is { } percent ? $"{percent:0}%" : "\u2013", result, color);
    }

    private void OnFilter(object sender, RoutedEventArgs e) => StartOver();

    private void OnClear(object sender, RoutedEventArgs e)
    {
        SessionLog.Clear();
        StartOver();
    }

    private void StartOver()
    {
        _rows.Clear();
        _newest = null;
        _version = -1;
        Refresh();
    }
}