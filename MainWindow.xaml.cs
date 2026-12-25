using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

/// <summary>The controller picture, with every button clickable.</summary>
internal partial class MainWindow : Window
{
    private const double StrokeRoom = 2;

    private static readonly Brush Ready = new SolidColorBrush(Color.FromRgb(62, 124, 82));
    private static readonly Brush Off = new SolidColorBrush(Color.FromRgb(140, 147, 154));
    private static readonly Brush PressedFill = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255));

    private readonly List<Hotspot> _hotspots = [];
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Brush _accent;
    private readonly Engine _engine;
    private IReadOnlyList<Mapping> _mappings;
    private PadKind _shown = PadKind.None;
    private string? _notice;
    private bool _fixingDriver;
    private bool _reconnecting;

    public MainWindow()
    {
        InitializeComponent();
        _accent = (Brush)FindResource("Accent");
        _mappings = Settings.Load();

        _engine = new Engine(_mappings, Bar.Load(), FixDriver());
        ShowController(PadKind.PS4);
        ShowPower();
        ShowStatus();

        _refresh.Tick += (_, _) => ShowStatus();
        _refresh.Start();
    }

    /// <summary>What the hint line says while no button is selected.</summary>
    private string DefaultHint => _notice ?? "Select a button to set it up";

    protected override void OnClosed(EventArgs e)
    {
        _refresh.Stop();
        _engine.Dispose();
        base.OnClosed(e);
    }

    /// <summary>Switches a leaking controller's driver. Completes once controllers may be read.</summary>
    private async Task FixDriver()
    {
        if (!DriverFix.IsNeeded()) return;

        _fixingDriver = true;
        ShowNotice("Your controller's driver lets games see real presses. Choose Yes to change it");
        var window = new WindowInteropHelper(this).EnsureHandle();
        string? problem = await Task.Run(() => DriverFix.Run(window));
        _fixingDriver = false;
        _reconnecting = problem is null;
        ShowNotice(problem ?? "Driver changed. If the controller does not connect, plug it in again");
    }

    private void ShowNotice(string? notice)
    {
        _notice = notice;
        Hint.Text = DefaultHint;
    }

    private sealed record Hotspot(PadButton Source, Button Button, Path Shape, Ellipse Marker);

    private Mapping Find(PadButton source) => _mappings.First(m => m.Source == source);

    /// <summary>Swaps the picture and its clickable buttons to the given controller.</summary>
    private void ShowController(PadKind kind)
    {
        if (kind == _shown) return;
        _shown = kind;

        foreach (var spot in _hotspots)
        {
            Pad.Children.Remove(spot.Button);
            Pad.Children.Remove(spot.Marker);
        }
        _hotspots.Clear();

        string name = kind == PadKind.Xbox ? "controller-xbox.png" : "controller-ps4.png";
        Picture.Source = new BitmapImage(new Uri($"pack://application:,,,/Assets/{name}"));
        foreach (var (source, geometry) in ControllerMap.For(kind)) AddHotspot(source, geometry);
        ShowMappings();
    }

    private void AddHotspot(PadButton source, Geometry geometry)
    {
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
        AutomationProperties.SetName(button, source.Label(_shown));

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

    private void Edit(PadButton source)
    {
        var dialog = new ButtonWindow(Find(source), _shown, _engine.Bar is not null) { Owner = this };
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

        var holds = _hotspots.Select(spot => Find(spot.Source)).Where(m => m.Mode != HoldMode.Normal)
            .Select(m => m.Source.Label(_shown) + m.Mode switch
            {
                HoldMode.Fixed => $" {m.DurationMs} ms",
                HoldMode.Variable => " variable",
                _ => " toggle",
            });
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
        bool connected = status.Controller != PadKind.None;
        if (connected) ShowController(status.Controller);
        if (_reconnecting && status.Controller == PadKind.Xbox)
        {
            _reconnecting = false;
            ShowNotice(null);
        }
        ControllerDot.Fill = connected ? Ready : _accent;
        ControllerText.Text = connected ? $"{status.Controller} controller connected" : "Connect a PS4 or Xbox controller";

        bool enabled = _engine.Enabled;
        OutputDot.Fill = !enabled || _fixingDriver ? Off : status.OutputReady ? Ready : _accent;
        OutputText.Text = !enabled ? "Disabled, virtual controller unplugged"
            : _fixingDriver ? "Virtual controller waiting for the driver change"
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

    private string Describe(Mapping m)
    {
        string source = m.Source.Label(_shown);
        string output = m.Output == XboxButton.None ? "no output" : $"Xbox {m.Output}";
        return m.Mode switch
        {
            HoldMode.Fixed => $"{source}: {output}, held for {m.DurationMs} ms",
            HoldMode.Variable => $"{source}: {output}, held until the bar is full",
            HoldMode.Toggle => $"{source}: {output}, press to hold and again to release",
            _ => $"{source}: {output}",
        };
    }

    private void OnPower(object sender, RoutedEventArgs e)
    {
        _engine.Enabled = !_engine.Enabled;
        ShowPower();
    }

    private void OnBar(object sender, RoutedEventArgs e)
    {
        var usedBy = _hotspots.Select(spot => Find(spot.Source)).Where(m => m.Mode == HoldMode.Variable)
            .Select(m => m.Source.Label(_shown)).ToList();
        new BarSettingsWindow(_engine, usedBy) { Owner = this }.ShowDialog();
    }

    private void OnReset(object sender, RoutedEventArgs e) => Apply(Mapping.Defaults);

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
