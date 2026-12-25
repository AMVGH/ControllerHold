using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

/// <summary>The controller picture, with every button clickable.</summary>
internal partial class MainWindow : Window
{
    private const double StrokeRoom = 2;
    private const string DefaultHint = "Select a button to set it up";

    private static readonly Brush Ready = new SolidColorBrush(Color.FromRgb(62, 124, 82));
    private static readonly Brush Off = new SolidColorBrush(Color.FromRgb(140, 147, 154));
    private static readonly Brush PressedFill = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255));

    private readonly List<Hotspot> _hotspots = [];
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Brush _accent;
    private readonly Engine _engine;
    private IReadOnlyList<Mapping> _mappings;

    public MainWindow()
    {
        InitializeComponent();
        _accent = (Brush)FindResource("Accent");
        _mappings = Settings.Load();
        foreach (var mapping in _mappings) AddHotspot(mapping.Source);

        _engine = new Engine(_mappings);
        ShowMappings();
        ShowPower();
        ShowStatus();

        _refresh.Tick += (_, _) => ShowStatus();
        _refresh.Start();
    }

    protected override void OnClosed(EventArgs e)
    {
        _refresh.Stop();
        _engine.Dispose();
        base.OnClosed(e);
    }

    private sealed record Hotspot(Ds4Button Source, Button Button, Path Shape, Ellipse Marker);

    private Mapping Find(Ds4Button source) => _mappings.First(m => m.Source == source);

    private void AddHotspot(Ds4Button source)
    {
        var geometry = ControllerMap.Shapes[source];
        var bounds = geometry.Bounds;

        // Move the outline to the button's corner, leaving room so its stroke is not clipped.
        var local = new GeometryGroup { Transform = new TranslateTransform(StrokeRoom - bounds.X, StrokeRoom - bounds.Y) };
        local.Children.Add(geometry);

        var shape = new Path { Data = local, Fill = Brushes.Transparent, StrokeThickness = 2.5 };
        var button = new Button
        {
            Style = (Style)FindResource("Hotspot"),
            Content = shape,
            Width = bounds.Width + 2 * StrokeRoom,
            Height = bounds.Height + 2 * StrokeRoom,
        };
        AutomationProperties.SetName(button, source.ToString());

        var marker = new Ellipse { Width = 13, Height = 13, Fill = _accent, Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
        Place(button, bounds.X - StrokeRoom, bounds.Y - StrokeRoom);
        Place(marker, bounds.Right - 11, bounds.Y - 2);

        button.Click += (_, _) => Edit(source);
        button.MouseEnter += (_, _) => Hint.Text = Describe(Find(source));
        button.MouseLeave += (_, _) => Hint.Text = DefaultHint;
        button.GotKeyboardFocus += (_, _) => Hint.Text = Describe(Find(source));
        _hotspots.Add(new Hotspot(source, button, shape, marker));
    }

    private void Place(UIElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        Pad.Children.Add(element);
    }

    private void Edit(Ds4Button source)
    {
        var dialog = new ButtonWindow(Find(source)) { Owner = this };
        if (dialog.ShowDialog() == true)
            Apply(_mappings.Select(m => m.Source == source ? dialog.Result : m).ToList());
        Hint.Text = DefaultHint;
    }

    private void Apply(IReadOnlyList<Mapping> mappings)
    {
        _mappings = mappings;
        _engine.SetMappings(mappings);
        ShowMappings();

        try
        {
            Settings.Save(mappings);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "The change works now, but could not be saved for next time.\n\n" + e.Message, Title);
        }
    }

    private void ShowMappings()
    {
        foreach (var spot in _hotspots)
            spot.Marker.Visibility = Find(spot.Source).Mode == HoldMode.Normal ? Visibility.Collapsed : Visibility.Visible;

        var holds = _mappings.Where(m => m.Mode != HoldMode.Normal)
            .Select(m => m.Mode == HoldMode.Fixed ? $"{m.Source} {m.DurationMs} ms" : $"{m.Source} toggle");
        Summary.Text = string.Join("   /   ", holds.DefaultIfEmpty("No holds set"));
        Hint.Text = DefaultHint;
    }

    private void ShowPower()
    {
        Power.Content = _engine.Enabled ? "Disable" : "Enable";
        Power.Style = (Style)FindResource(_engine.Enabled ? "Quiet.Button" : "Solid.Button");
        Pad.Opacity = _engine.Enabled ? 1 : 0.45;
    }

    private void ShowStatus()
    {
        var status = _engine.Status;
        ControllerDot.Fill = status.ControllerConnected ? Ready : _accent;
        ControllerText.Text = status.ControllerConnected ? "PS4 controller connected" : "Connect your PS4 controller";

        bool enabled = _engine.Enabled;
        OutputDot.Fill = !enabled ? Off : status.OutputReady ? Ready : _accent;
        OutputText.Text = !enabled ? "Disabled, virtual controller unplugged"
            : status.OutputReady ? "Virtual controller ready"
            : "Virtual controller unavailable, check the ViGEmBus driver";

        foreach (var (source, button, shape, _) in _hotspots)
        {
            bool selected = button.IsMouseOver || button.IsKeyboardFocused;
            shape.Fill = status.Active.HasFlag(source) && Find(source).Mode != HoldMode.Normal ? _accent
                : status.Pressed.HasFlag(source) ? PressedFill
                : Brushes.Transparent;
            shape.Stroke = selected ? Brushes.White : Brushes.Transparent;
        }
    }

    private static string Describe(Mapping m)
    {
        string output = m.Output == XboxButton.None ? "no output" : $"Xbox {m.Output}";
        return m.Mode switch
        {
            HoldMode.Fixed => $"{m.Source}: {output}, held for {m.DurationMs} ms",
            HoldMode.Toggle => $"{m.Source}: {output}, press to hold and again to release",
            _ => $"{m.Source}: {output}",
        };
    }

    private void OnPower(object sender, RoutedEventArgs e)
    {
        _engine.Enabled = !_engine.Enabled;
        ShowPower();
    }

    private void OnReset(object sender, RoutedEventArgs e) => Apply(Mapping.Defaults);

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
