using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

/// <summary>A picture of the controller or keyboard in use, with every button clickable.</summary>
internal partial class MainWindow : Window
{
    private const double StrokeRoom = 2;

    private static readonly Brush Ready = Paint(91, 184, 120);
    private static readonly Brush Off = Paint(118, 125, 132);
    private static readonly Brush KeyFace = new LinearGradientBrush(Color.FromRgb(62, 66, 72), Color.FromRgb(43, 46, 51), 90);
    private static readonly Brush KeyEdge = Paint(84, 89, 96);

    private readonly List<Hotspot> _hotspots = [];
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Brush _accent;
    private readonly Brush _pressedFill;
    private readonly Engine _engine;
    private IReadOnlyList<Mapping> _mappings;
    private IReadOnlyList<KeyMapping> _keys;

    // PadKind.None stands for the keyboard.
    private PadKind? _shown;
    private PadKind _lastController = PadKind.PS4;
    private PadKind _connected = PadKind.None;
    private string? _notice;
    private bool _fixingDriver;
    private bool _reconnecting;
    private SetupStep _setupStep;
    private bool _settingUp;
    private string? _setupResult;
    private (PadKind, bool, bool, string?)? _setupCheckedFor;

    public MainWindow()
    {
        InitializeComponent();
        _accent = (Brush)FindResource("Accent");
        _pressedFill = new SolidColorBrush(((SolidColorBrush)_accent).Color) { Opacity = 0.4 };
        _mappings = Settings.Load();
        _keys = Settings.LoadKeys();

        _engine = new Engine(_mappings, _keys, Bar.Load(), FixDriver());
        Show(PadKind.None);
        ShowPower();
        ShowStatus();

        _refresh.Tick += (_, _) => ShowStatus();
        _refresh.Start();
    }

    private static Brush Paint(byte r, byte g, byte b) => new SolidColorBrush(Color.FromRgb(r, g, b));

    private bool ShowsKeyboard => _shown == PadKind.None;

    /// <summary>What the hint line says while nothing is selected.</summary>
    private string DefaultHint => _notice ?? (ShowsKeyboard ? "Select a key to set it up" : "Select a button to set it up");

    protected override void OnClosed(EventArgs e)
    {
        _refresh.Stop();
        _engine.Dispose();
        base.OnClosed(e);
    }

    /// <summary>Offers to switch a leaking controller's driver. Completes once controllers may be read.</summary>
    private async Task FixDriver()
    {
        if (!DriverFix.IsNeeded()) return;

        // Lets the window appear first.
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        if (!DriverFix.IsWanted(this)) return;

        _fixingDriver = true;
        ShowNotice("Changing the controller's driver. Choose Yes when Windows asks");
        await ChangeDriver(false);
        _fixingDriver = false;
    }

    private async Task ChangeDriver(bool undo)
    {
        var window = new WindowInteropHelper(this).EnsureHandle();
        string? problem = await Task.Run(() => DriverFix.Run(window, undo));
        _reconnecting = problem is null;
        ShowNotice(problem ?? "Driver changed. If the controller does not connect, plug it in again");
    }

    private void ShowNotice(string? notice)
    {
        _notice = notice;
        Hint.Text = DefaultHint;
    }

    /// <summary>One button or key on the picture.</summary>
    /// <param name="Fill">Its color while nothing happens.</param>
    private sealed record Hotspot(
        Button Button, Path Shape, Ellipse Marker, Brush Fill, Brush Edge,
        Func<string> Name, Func<(HoldMode Mode, int Ms, string? Output)> Setting, Func<bool> IsPressed, Func<bool> IsActive);

    private Mapping Find(PadButton source) => _mappings.First(m => m.Source == source);

    private KeyMapping Find(KeyCode source) => _keys.FirstOrDefault(m => m.Source == source) ?? KeyMapping.Plain(source);

    /// <summary>Swaps the picture to the given controller, or to the keyboard for None.</summary>
    private void Show(PadKind kind)
    {
        if (kind == _shown) return;
        _shown = kind;
        _hotspots.Clear();
        Pad.Children.Clear();

        if (kind == PadKind.None) DrawKeyboard();
        else DrawController(kind);

        KeyboardTab.IsChecked = kind == PadKind.None;
        ControllerTab.IsChecked = kind != PadKind.None;
        ShowMappings();
    }

    private void DrawController(PadKind kind)
    {
        Pad.Height = 620;
        var picture = new Image { Width = 1000, Height = 620, Source = new BitmapImage(new Uri($"pack://application:,,,/Assets/controller-{kind.ToString().ToLowerInvariant()}.png")) };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        Pad.Children.Add(picture);

        foreach (var (source, geometry) in ControllerMap.For(kind))
        {
            AddHotspot(geometry, null, Brushes.Transparent, Brushes.Transparent, 13,
                () => source.Label(kind),
                () => Find(source) is var m && m.Output == XboxButton.None ? (m.Mode, m.DurationMs, "no output") : (m.Mode, m.DurationMs, $"Xbox {m.Output}"),
                () => _engine.Status.Pressed.HasFlag(source),
                () => _engine.Status.Active.HasFlag(source),
                () => Edit(source));
        }
    }

    private void DrawKeyboard()
    {
        Pad.Height = KeyboardMap.Height;
        var board = new Rectangle
        {
            Width = KeyboardMap.Board.Width,
            Height = KeyboardMap.Board.Height,
            RadiusX = 14,
            RadiusY = 14,
            Fill = new LinearGradientBrush(Color.FromRgb(33, 35, 39), Color.FromRgb(23, 24, 27), 90),
            Stroke = KeyEdge,
            StrokeThickness = 1.5,
            Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 8, Direction = 270, Opacity = 0.45 },
        };
        Place(board, KeyboardMap.Board.X, KeyboardMap.Board.Y);

        foreach (var (key, place) in KeyboardMap.Keys())
        {
            AddHotspot(new RectangleGeometry(place, 5, 5), KeyboardMap.Cap(key), KeyFace, KeyEdge, 10,
                () => key.Label(),
                () => Find(key) is var m && m.Output == key ? (m.Mode, m.DurationMs, null) : (m.Mode, m.DurationMs, $"presses {m.Output.Label()}"),
                () => _engine.Keyboard.Pressed.Contains(key),
                () => _engine.Keyboard.Active.Contains(key),
                () => Edit(key));
        }
    }

    private void AddHotspot(
        Geometry geometry, string? cap, Brush fill, Brush edge, double markerSize, Func<string> name,
        Func<(HoldMode, int, string?)> setting, Func<bool> isPressed, Func<bool> isActive, Action edit)
    {
        var bounds = geometry.Bounds;

        // Move the outline to the button's corner, leaving room so its stroke is not clipped.
        var local = new GeometryGroup { Transform = new TranslateTransform(StrokeRoom - bounds.X, StrokeRoom - bounds.Y) };
        local.Children.Add(geometry);

        var shape = new Path { Data = local, Fill = fill, StrokeThickness = cap is null ? 2.5 : 1.5 };
        var content = new Grid();
        content.Children.Add(shape);
        if (cap is not null)
        {
            content.Children.Add(new TextBlock
            {
                Text = cap,
                Foreground = (Brush)FindResource("Ink"),
                FontSize = cap.Length == 1 ? 15 : 11.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
            });
        }

        var button = new Button
        {
            Style = (Style)FindResource("Hotspot"),
            Content = content,
            Width = bounds.Width + 2 * StrokeRoom,
            Height = bounds.Height + 2 * StrokeRoom,
        };
        AutomationProperties.SetName(button, name());

        var marker = new Ellipse { Width = markerSize, Height = markerSize, Fill = _accent, Stroke = Brushes.White, StrokeThickness = markerSize / 6.5, IsHitTestVisible = false };
        Place(button, bounds.X - StrokeRoom, bounds.Y - StrokeRoom);
        Place(marker, bounds.Right - markerSize * 0.8, bounds.Y - markerSize * 0.2);

        var spot = new Hotspot(button, shape, marker, fill, edge, name, setting, isPressed, isActive);
        button.Click += (_, _) => edit();
        button.MouseEnter += (_, _) => Hint.Text = Describe(spot);
        button.MouseLeave += (_, _) => Hint.Text = DefaultHint;
        button.GotKeyboardFocus += (_, _) => Hint.Text = Describe(spot);
        _hotspots.Add(spot);
    }

    private void Place(UIElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        Pad.Children.Add(element);
    }

    private void Edit(PadButton source)
    {
        if (ButtonWindow.Edit(this, Find(source), _shown!.Value, _engine.Bar is not null) is { } result)
            Apply(_mappings.Select(m => m.Source == source ? result : m).ToList());
        Hint.Text = DefaultHint;
    }

    private void Edit(KeyCode source)
    {
        if (ButtonWindow.Edit(this, Find(source), _engine.Keyboard, _engine.Bar is not null) is { } result)
            Apply(_keys.Where(m => m.Source != source).Append(result).Where(m => !m.IsPlain).ToList());
        Hint.Text = DefaultHint;
    }

    private void Apply(IReadOnlyList<Mapping> mappings)
    {
        _mappings = mappings;
        _engine.SetMappings(mappings);
        ShowMappings();
        Save(() => Settings.Save(mappings));
    }

    private void Apply(IReadOnlyList<KeyMapping> keys)
    {
        _keys = keys;
        _engine.Keyboard.SetMappings(keys);
        ShowMappings();
        Save(() => Settings.SaveKeys(keys));
    }

    private void Save(Action save)
    {
        try
        {
            save();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "The change works now, but could not be saved for next time.\n\n" + e.Message, Title);
        }
    }

    private void ShowMappings()
    {
        var changes = new List<string>();
        foreach (var spot in _hotspots)
        {
            var (mode, ms, output) = spot.Setting();
            bool changed = mode != HoldMode.Normal || ShowsKeyboard && output is not null;
            spot.Marker.Visibility = changed ? Visibility.Visible : Visibility.Collapsed;
            if (!changed) continue;

            changes.Add(spot.Name() + mode switch
            {
                HoldMode.Fixed => $" {ms} ms",
                HoldMode.Variable => " variable",
                HoldMode.Toggle => " toggle",
                _ => $" {output}",
            });
        }
        Summary.Text = string.Join("   /   ", changes.DefaultIfEmpty("No holds set"));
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
        if (status.Controller != PadKind.None) _lastController = status.Controller;

        // Follow what is in use, but leave the picture alone while a button is being set up.
        if (status.Controller != _connected && OwnedWindows.Count == 0)
        {
            _connected = status.Controller;
            Show(_connected);
        }
        if (_reconnecting && status.Controller == PadKind.Xbox)
        {
            _reconnecting = false;
            ShowNotice(null);
        }

        if (ShowsKeyboard) ShowKeyboardStatus();
        else ShowControllerStatus(status);
        ShowSetup(status);

        foreach (var spot in _hotspots)
        {
            bool selected = spot.Button.IsMouseOver || spot.Button.IsKeyboardFocused;
            spot.Shape.Fill = spot.IsActive() && spot.Setting().Mode != HoldMode.Normal ? _accent
                : spot.IsPressed() ? _pressedFill
                : spot.Fill;
            spot.Shape.Stroke = selected ? _accent : spot.Edge;
        }
    }

    private void ShowKeyboardStatus()
    {
        bool ready = _engine.Keyboard.IsReady;
        InputDot.Fill = ready ? Ready : _accent;
        InputText.Text = ready ? "Keyboard ready" : "Windows does not let Controller Hold read the keyboard";
        OutputDot.Fill = _engine.Enabled ? Ready : Off;
        OutputText.Text = _engine.Enabled ? "Keys are held as set up" : "Disabled, keys work as usual";
    }

    private void ShowControllerStatus(EngineStatus status)
    {
        bool connected = status.Controller != PadKind.None;
        bool enabled = _engine.Enabled;
        InputDot.Fill = connected ? Ready : Off;
        InputText.Text = connected ? $"{status.Controller.Label()} controller connected" : "Connect a controller and press a button on it";
        OutputDot.Fill = !enabled || _fixingDriver || !connected && !status.OutputReady ? Off : status.OutputReady ? Ready : _accent;
        OutputText.Text = !enabled ? "Disabled, virtual controller unplugged"
            : _fixingDriver ? "Waiting for the driver change"
            : status.OutputReady ? "Virtual controller ready"
            : !connected ? "Virtual controller starts with the first controller"
            : status.OutputMissing ? "Virtual controller not installed"
            : "Virtual controller unavailable, see errors.log";
    }

    private void ShowSetup(EngineStatus status)
    {
        XboxDriver.Visibility = status.OnWinUsb && !ShowsKeyboard ? Visibility.Visible : Visibility.Collapsed;
        CheckSetup(status);

        string? text = _setupResult ?? _setupStep switch
        {
            SetupStep.InstallOutput => "Games need the free ViGEmBus driver to see your holds. Controller Hold downloads it from its maker and starts the installer.",
            SetupStep.InstallHiding => "Games can still see your real presses. The free HidHide driver prevents that. Controller Hold downloads it from its maker and starts the installer.",
            SetupStep.HideController => "Games can still see the real presses of this controller. Hide them, so only the holds get through.",
            _ => null,
        };
        SetupBar.Visibility = text is not null && !ShowsKeyboard ? Visibility.Visible : Visibility.Collapsed;
        SetupText.Text = _settingUp ? "Setting up. Follow the installer if one opens" : text ?? "";
        SetupButton.IsEnabled = !_settingUp;
        SetupButton.Content = _setupResult is not null ? "OK" : _setupStep == SetupStep.HideController ? "Hide" : "Install";
    }

    /// <summary>Looks once for a missing step whenever something about the controller changes.</summary>
    private async void CheckSetup(EngineStatus status)
    {
        var now = (status.Controller, status.OutputMissing, status.OutputReady, status.HidPath);
        if (_settingUp || !_engine.Enabled || now == _setupCheckedFor) return;
        _setupCheckedFor = now;
        var step = await Task.Run(() => Setup.Next(status));
        if (_setupCheckedFor == now) _setupStep = step;
    }

    private async void OnSetup(object sender, RoutedEventArgs e)
    {
        if (_setupResult is not null)
        {
            _setupResult = null;
            return;
        }

        _settingUp = true;
        var status = _engine.Status;
        string result = await Setup.Run(_setupStep, status);
        _settingUp = false;
        _setupStep = SetupStep.None;
        _setupResult = result;
        _setupCheckedFor = null;
    }

    private static string Describe(Hotspot spot)
    {
        var (mode, ms, output) = spot.Setting();
        string start = output is null ? spot.Name() : $"{spot.Name()}: {output}";
        string separator = output is null ? ": " : ", ";
        return mode switch
        {
            HoldMode.Fixed => $"{start}{separator}held for {ms} ms",
            HoldMode.Variable => $"{start}{separator}held until the bar is full",
            HoldMode.Toggle => $"{start}{separator}press to hold and again to release",
            _ => output is null ? $"{start}: works as usual" : start,
        };
    }

    private void OnView(object sender, RoutedEventArgs e) =>
        Show(sender == KeyboardTab ? PadKind.None : _engine.Status.Controller is var c && c != PadKind.None ? c : _lastController);

    private void OnPower(object sender, RoutedEventArgs e)
    {
        _engine.Enabled = !_engine.Enabled;
        ShowPower();
    }

    private void OnBar(object sender, RoutedEventArgs e)
    {
        var kind = ShowsKeyboard ? _lastController : _shown!.Value;
        var usedBy = _mappings.Where(m => m.Mode == HoldMode.Variable).Select(m => m.Source.Label(kind))
            .Concat(_keys.Where(m => m.Mode == HoldMode.Variable).Select(m => $"{m.Source.Label()} key")).ToList();
        new BarSettingsWindow(_engine, usedBy) { Owner = this }.ShowDialog();
    }

    private async void OnXboxDriver(object sender, RoutedEventArgs e)
    {
        ShowNotice("Changing the controller's driver. Choose Yes when Windows asks");
        await ChangeDriver(true);
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        string what = ShowsKeyboard ? "all keys" : "all controller buttons";
        if (MessageBox.Show(this, $"Set {what} back to normal?", Title, MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        if (ShowsKeyboard) Apply((IReadOnlyList<KeyMapping>)[]);
        else Apply(Mapping.Defaults);
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
