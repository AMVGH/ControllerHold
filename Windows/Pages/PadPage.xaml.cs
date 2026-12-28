using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

/// <summary>A picture of the controller or keyboard that moves with the real one. Every button can be clicked to set it up.</summary>
internal partial class PadPage : UserControl, IPage
{
    private const double StrokeRoom = 2;

    // How far parts move, on the picture's 1000 x 620 grid.
    private const double StickWay = 15, TriggerWay = 12, BumperWay = 5, KeyWay = 3;
    private const double PressedSize = 0.9;

    private static readonly Brush KeyFace = new LinearGradientBrush(Color.FromRgb(62, 66, 72), Color.FromRgb(43, 46, 51), 90);
    private static readonly Brush KeySide = new SolidColorBrush(Color.FromRgb(20, 21, 24));
    private static readonly Brush KeyEdge = new SolidColorBrush(Color.FromRgb(84, 89, 96));

    private readonly Workspace _workspace;
    private readonly bool _isKeyboard;
    private readonly List<Hotspot> _hotspots = [];
    private readonly Brush _accent;
    private readonly Brush _pressedFill;
    private readonly Brush _activeFill;
    private PadKind _shown = PadKind.None;

    public PadPage(Workspace workspace, bool isKeyboard)
    {
        InitializeComponent();
        _workspace = workspace;
        _isKeyboard = isKeyboard;
        _accent = (Brush)FindResource("Accent");
        _pressedFill = new SolidColorBrush(((SolidColorBrush)_accent).Color) { Opacity = 0.45 };
        _activeFill = new SolidColorBrush(((SolidColorBrush)_accent).Color) { Opacity = 0.75 };
        Heading.Text = isKeyboard ? "Keyboard" : "Controller";

        if (isKeyboard) DrawKeyboard();
        else DrawController(PadKind.PS4);
        workspace.Changed += ShowMappings;
        ShowMappings();
    }

    private Engine Engine => _workspace.Engine;

    private string DefaultHint => _isKeyboard ? "Select a key to set it up" : "Select a button to set it up";

    /// <summary>One button or key on the picture.</summary>
    /// <param name="Tint">What turns red. Usually the shape itself.</param>
    /// <param name="Fill">Its color while nothing happens.</param>
    /// <param name="Target">Where it should be now: how far it moved and how big it is.</param>
    private sealed record Hotspot(
        Button Button, Path Shape, Path Tint, Ellipse Marker, Brush Fill, Brush Edge, Mover Mover,
        Func<string> Name, Func<(HoldMode Mode, int Ms, string? Output)> Setting, Func<bool> IsPressed, Func<bool> IsActive, Func<(double X, double Y, double Size)> Target);

    /// <summary>Moves the picture of a part together with the outline that can be clicked.</summary>
    private sealed class Mover
    {
        private readonly List<(ScaleTransform Size, TranslateTransform Place)> _moved = [];
        private double _x, _y, _size = 1;

        public void Add(UIElement element, double centerX, double centerY)
        {
            var size = new ScaleTransform(1, 1, centerX, centerY);
            var place = new TranslateTransform();
            element.RenderTransform = new TransformGroup { Children = { size, place } };
            _moved.Add((size, place));
        }

        /// <summary>Goes most of the way at once, which looks smoother than jumping there.</summary>
        public void GoTo(double x, double y, double size)
        {
            const double part = 0.6, near = 0.05;
            if (Math.Abs(x - _x) < near && Math.Abs(y - _y) < near && Math.Abs(size - _size) < near / 10)
            {
                if ((x, y, size) == (_x, _y, _size)) return;
                (_x, _y, _size) = (x, y, size);
            }
            else (_x, _y, _size) = (_x + (x - _x) * part, _y + (y - _y) * part, _size + (size - _size) * part);

            foreach (var (scale, place) in _moved)
            {
                (scale.ScaleX, scale.ScaleY) = (_size, _size);
                (place.X, place.Y) = (_x, _y);
            }
        }
    }

    public void Refresh()
    {
        // Follow the controller in use, but leave the picture alone while a button is being set up.
        var kind = Engine.Status.Controller;
        if (!_isKeyboard && kind != PadKind.None && kind != _shown && Window.GetWindow(this)?.OwnedWindows.Count is null or 0)
        {
            DrawController(kind);
            ShowMappings();
        }

        Pad.Opacity = Engine.Enabled ? 1 : 0.45;
        foreach (var spot in _hotspots)
        {
            bool selected = spot.Button.IsMouseOver || spot.Button.IsKeyboardFocused;
            var fill = spot.IsActive() && spot.Setting().Mode != HoldMode.Normal ? _activeFill : spot.IsPressed() ? _pressedFill : spot.Fill;
            if (spot.Tint.Fill != fill) spot.Tint.Fill = fill;
            var edge = selected ? _accent : spot.Edge;
            if (spot.Shape.Stroke != edge) spot.Shape.Stroke = edge;
            var (x, y, size) = spot.Target();
            spot.Mover.GoTo(x, y, size);
        }
    }

    private Mapping Find(PadButton source) => _workspace.Current.Buttons.First(m => m.Source == source);

    private KeyMapping Find(KeyCode source) => _workspace.Current.Keys.FirstOrDefault(m => m.Source == source) ?? KeyMapping.Plain(source);

    private void DrawController(PadKind kind)
    {
        if (kind == _shown) return;
        _shown = kind;
        _hotspots.Clear();
        Pad.Children.Clear();
        Pad.Height = 620;

        BitmapImage Picture(string layer)
        {
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.UriSource = new Uri($"pack://application:,,,/Assets/{kind.ToString().ToLowerInvariant()}-{layer}.png");
            picture.DecodePixelWidth = 1400;
            picture.EndInit();
            picture.Freeze();
            return picture;
        }

        var map = ControllerMap.For(kind);
        var movers = map.Keys.ToDictionary(k => k, _ => new Mover());
        Image Add(BitmapImage picture, Geometry? clip)
        {
            var image = new Image { Width = 1000, Height = 620, Source = picture, Clip = clip, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            Pad.Children.Add(image);
            return image;
        }
        void AddPart(BitmapImage picture, Geometry clip, PadButton button)
        {
            var bounds = map[button].Bounds;
            movers[button].Add(Add(picture, clip), bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        }

        // Triggers and bumpers turn red right on top of their own picture, so that whatever is in front still covers them.
        var tints = new Dictionary<PadButton, Path>();
        void AddShoulder(BitmapImage picture, Geometry clip, PadButton button)
        {
            AddPart(picture, clip, button);
            var tint = tints[button] = new Path { Data = map[button], Fill = Brushes.Transparent, IsHitTestVisible = false };
            Pad.Children.Add(tint);
            movers[button].Add(tint, 0, 0);
        }

        // From back to front: the triggers go down behind the bumpers, and both behind the body.
        var leftHalf = new RectangleGeometry(new Rect(0, 0, 500, 620));
        var rightHalf = new RectangleGeometry(new Rect(500, 0, 500, 620));
        var (triggers, bumpers, buttons, sticks) = (Picture("triggers"), Picture("bumpers"), Picture("buttons"), Picture("sticks"));
        AddShoulder(triggers, leftHalf, PadButton.L2);
        AddShoulder(triggers, rightHalf, PadButton.R2);
        AddShoulder(bumpers, leftHalf, PadButton.L1);
        AddShoulder(bumpers, rightHalf, PadButton.R1);
        Add(Picture("body"), null);
        foreach (var (button, geometry) in map)
        {
            if (button is PadButton.L1 or PadButton.R1 or PadButton.L2 or PadButton.R2) continue;
            var outline = Geometry.Combine(geometry, geometry.GetWidenedPathGeometry(new Pen(Brushes.Black, 3)), GeometryCombineMode.Union, null);
            AddPart(button is PadButton.L3 or PadButton.R3 ? sticks : buttons, outline, button);
        }

        foreach (var (source, geometry) in map)
        {
            // The outlines of triggers and bumpers stay, or they would cover the part in front of them.
            AddHotspot(geometry, null, Brushes.Transparent, Brushes.Transparent, 13, movers[source], tints.GetValueOrDefault(source),
                () => source.Label(kind),
                () => Find(source) is var m ? (m.Mode, m.Mode == HoldMode.Rapid ? m.RapidMs : m.DurationMs, m.Output == XboxButton.None ? "no output" : $"Xbox {m.Output}") : default,
                () => Engine.Status.Pressed.HasFlag(source),
                () => Engine.Status.Active.HasFlag(source),
                () => Target(source),
                () => Edit(source));
        }
    }

    private (double X, double Y, double Size) Target(PadButton button)
    {
        var real = Engine.Status.Real;
        bool pressed = real.Buttons.HasFlag(button);
        double Way(short value) => (double)value / short.MaxValue * StickWay;
        double Pull(byte value) => Math.Max(value / 255.0, pressed && value == 0 ? 1 : 0) * TriggerWay;
        double size = pressed ? PressedSize : 1;
        return button switch
        {
            PadButton.L3 => (Way(real.LeftX), -Way(real.LeftY), size),
            PadButton.R3 => (Way(real.RightX), -Way(real.RightY), size),
            PadButton.L2 => (0, Pull(real.L2), 1),
            PadButton.R2 => (0, Pull(real.R2), 1),
            PadButton.L1 or PadButton.R1 => (0, pressed ? BumperWay : 0, 1),
            PadButton.Touchpad => (0, 0, pressed ? 0.98 : 1),
            _ => (0, 0, size),
        };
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
            Fill = new LinearGradientBrush(Color.FromRgb(38, 40, 45), Color.FromRgb(23, 24, 27), 90),
            Stroke = KeyEdge,
            StrokeThickness = 1.5,
            Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 8, Direction = 270, Opacity = 0.45 },
        };
        Place(board, KeyboardMap.Board.X, KeyboardMap.Board.Y);

        foreach (var (key, place) in KeyboardMap.Keys())
        {
            // The side of the key stays, and the cap goes down onto it.
            var side = new Rectangle { Width = place.Width, Height = place.Height, RadiusX = 5, RadiusY = 5, Fill = KeySide, IsHitTestVisible = false };
            Place(side, place.X, place.Y + KeyWay);
            AddHotspot(new RectangleGeometry(place, 5, 5), KeyboardMap.Cap(key), KeyFace, KeyEdge, 10, new Mover(), null,
                () => key.Label(),
                () => Find(key) is var m && m.Output == key ? (m.Mode, m.Mode == HoldMode.Rapid ? m.RapidMs : m.DurationMs, null) : (m.Mode, m.Mode == HoldMode.Rapid ? m.RapidMs : m.DurationMs, $"presses {m.Output.Label()}"),
                () => Engine.Keyboard.Pressed.Contains(key),
                () => Engine.Keyboard.Active.Contains(key),
                () => (0, Engine.Keyboard.Pressed.Contains(key) ? KeyWay : 0, 1),
                () => Edit(key));
        }
    }

    private void AddHotspot(
        Geometry geometry, string? cap, Brush fill, Brush edge, double markerSize, Mover mover, Path? tint, Func<string> name,
        Func<(HoldMode, int, string?)> setting, Func<bool> isPressed, Func<bool> isActive, Func<(double, double, double)> target, Action edit)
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
        if (tint is null) mover.Add(button, button.Width / 2, button.Height / 2);

        var marker = new Ellipse { Width = markerSize, Height = markerSize, Fill = _accent, Stroke = Brushes.White, StrokeThickness = markerSize / 6.5, IsHitTestVisible = false };
        Place(button, bounds.X - StrokeRoom, bounds.Y - StrokeRoom);
        Place(marker, bounds.Right - markerSize * 0.8, bounds.Y - markerSize * 0.2);

        var spot = new Hotspot(button, shape, tint ?? shape, marker, fill, edge, mover, name, setting, isPressed, isActive, target);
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
        if (ButtonWindow.Edit(Window.GetWindow(this)!, Find(source), _shown, Engine.Bar is not null) is { } result)
            _workspace.Change(p => p with { Buttons = p.Buttons.Select(m => m.Source == source ? result : m).ToList() });
        Hint.Text = DefaultHint;
    }

    private void Edit(KeyCode source)
    {
        if (ButtonWindow.Edit(Window.GetWindow(this)!, Find(source), Engine.Keyboard, Engine.Bar is not null) is { } result)
            _workspace.Change(p => p with { Keys = p.Keys.Where(m => m.Source != source).Append(result).Where(m => !m.IsPlain).ToList() });
        Hint.Text = DefaultHint;
    }

    private void ShowMappings()
    {
        var changes = new List<string>();
        foreach (var spot in _hotspots)
        {
            var (mode, ms, output) = spot.Setting();
            bool changed = mode != HoldMode.Normal || _isKeyboard && output is not null;
            spot.Marker.Visibility = changed ? Visibility.Visible : Visibility.Collapsed;
            if (!changed) continue;

            changes.Add(spot.Name() + mode switch
            {
                HoldMode.Fixed => $" {ms} ms",
                HoldMode.Variable => " variable",
                HoldMode.Toggle => " toggle",
                HoldMode.Rapid => $" every {ms} ms",
                HoldMode.Macro => " macro",
                _ => $" {output}",
            });
        }
        Summary.Text = string.Join("   /   ", changes.DefaultIfEmpty("Everything works as usual"));
        Hint.Text = DefaultHint;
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
            HoldMode.Rapid => $"{start}{separator}pressed every {ms} ms while held",
            HoldMode.Macro => $"{spot.Name()}: plays a macro",
            _ => output is null ? $"{start}: works as usual" : start,
        };
    }
}