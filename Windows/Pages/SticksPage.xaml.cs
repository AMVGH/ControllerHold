using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

/// <summary>Deadzones and curves, next to what the real sticks and triggers do right now.</summary>
internal partial class SticksPage : UserControl, IPage
{
    // Dragging a slider changes the value many times a second, and the file is only written afterward.
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(300);

    private readonly Workspace _workspace;
    private readonly DispatcherTimer _save = new() { Interval = SaveDelay };
    private readonly List<Action> _showValues = [];
    private readonly StickView _left = new(), _right = new();
    private readonly PullView _leftPull = new(), _rightPull = new();
    private string _editing;
    private PadTuning _tuning;
    private bool _showing;

    public SticksPage(Workspace workspace)
    {
        InitializeComponent();
        _workspace = workspace;
        _editing = workspace.Current.Name;
        _tuning = workspace.Current.Tuning;
        AddStick("Left stick", _left, t => t.LeftStick, (t, s) => t with { LeftStick = s });
        AddStick("Right stick", _right, t => t.RightStick, (t, s) => t with { RightStick = s });
        AddTrigger("Left trigger", _leftPull, t => t.LeftTrigger, (t, s) => t with { LeftTrigger = s });
        AddTrigger("Right trigger", _rightPull, t => t.RightTrigger, (t, s) => t with { RightTrigger = s });
        ShowValues();

        _save.Tick += (_, _) => Save();
        Unloaded += (_, _) => Save();
        workspace.Changed += () =>
        {
            if (_save.IsEnabled && workspace.Current.Name == _editing) return;
            _save.Stop();
            _editing = workspace.Current.Name;
            _tuning = workspace.Current.Tuning;
            ShowValues();
        };
    }

    public void Refresh()
    {
        var real = _workspace.Engine.Status.Real;
        _left.Show(real.LeftX, real.LeftY, _tuning.LeftStick);
        _right.Show(real.RightX, real.RightY, _tuning.RightStick);
        _leftPull.Show(real.L2, _tuning.LeftTrigger);
        _rightPull.Show(real.R2, _tuning.RightTrigger);
    }

    private void Save()
    {
        if (!_save.IsEnabled) return;
        _save.Stop();
        if (_workspace.Current.Name == _editing) _workspace.Change(p => p with { Tuning = _tuning });
    }

    private void ShowValues()
    {
        _showing = true;
        _showValues.ForEach(show => show());
        _showing = false;
    }

    private void Change(PadTuning tuning)
    {
        _tuning = tuning;
        _save.Stop();
        _save.Start();
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        Change(PadTuning.Plain);
        ShowValues();
    }

    private void AddStick(string name, StickView view, Func<PadTuning, StickTuning> get, Func<PadTuning, StickTuning, PadTuning> set)
    {
        (view.Width, view.Height, view.Margin) = (150, 150, new Thickness(0, 10, 0, 2));
        AddPart(name, view,
            AddSlider(name, "Deadzone", 0, StickTuning.MaxDeadPercent, 1, () => get(_tuning).DeadPercent, v => set(_tuning, get(_tuning) with { DeadPercent = (int)v }), v => $"{v:0}%"),
            AddSlider(name, "Full at", StickTuning.MinFullPercent, 100, 1, () => get(_tuning).FullPercent, v => set(_tuning, get(_tuning) with { FullPercent = (int)v }), v => $"{v:0}%"),
            AddSlider(name, "Curve", StickTuning.MinCurve, StickTuning.MaxCurve, 0.1, () => get(_tuning).Curve, v => set(_tuning, get(_tuning) with { Curve = Math.Round(v, 1) }),
                v => Math.Abs(v - 1) < 0.05 ? "Even" : v > 1 ? $"Finer {v:0.0}" : $"Faster {v:0.0}"));
    }

    private void AddTrigger(string name, PullView view, Func<PadTuning, TriggerTuning> get, Func<PadTuning, TriggerTuning, PadTuning> set)
    {
        (view.Height, view.Margin) = (22, new Thickness(0, 14, 0, 6));
        AddPart(name, view,
            AddSlider(name, "Deadzone", 0, TriggerTuning.MaxDeadPercent, 1, () => get(_tuning).DeadPercent, v => set(_tuning, get(_tuning) with { DeadPercent = (int)v }), v => $"{v:0}%"),
            AddSlider(name, "Full at", TriggerTuning.MinFullPercent, 100, 1, () => get(_tuning).FullPercent, v => set(_tuning, get(_tuning) with { FullPercent = (int)v }), v => $"{v:0}%"));
    }

    private void AddPart(string name, FrameworkElement view, params UIElement[] sliders)
    {
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = name, FontSize = 18, FontWeight = FontWeights.SemiBold });
        content.Children.Add(view);
        foreach (var slider in sliders) content.Children.Add(slider);
        Parts.Children.Add(new Border { Style = (Style)FindResource("Box"), Child = content });
    }

    private UIElement AddSlider(string part, string name, double min, double max, double step, Func<double> get, Func<double, PadTuning> set, Func<double, string> format)
    {
        var row = new Grid { Margin = new Thickness(0, 9, 0, 0) };
        foreach (double width in new[] { 76.0, 0, 80 })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(width) });
        var label = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("Quiet") };
        var slider = new Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step * 5, TickFrequency = step, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center };
        var value = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
        AutomationProperties.SetName(slider, $"{part}, {name}");
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(value, 2);
        row.Children.Add(label);
        row.Children.Add(slider);
        row.Children.Add(value);
        slider.ValueChanged += (_, _) =>
        {
            value.Text = format(slider.Value);
            if (!_showing) Change(set(slider.Value));
        };
        _showValues.Add(() =>
        {
            slider.Value = get();
            value.Text = format(slider.Value);
        });
        return row;
    }
}

/// <summary>A stick from above: where it really is, and what games get.</summary>
sealed class StickView : FrameworkElement
{
    private (short X, short Y, StickTuning Tuning)? _shown;

    public void Show(short x, short y, StickTuning tuning)
    {
        if (_shown == (x, y, tuning)) return;
        _shown = (x, y, tuning);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext d)
    {
        if (_shown is not var (x, y, tuning)) return;
        const double room = 8;
        double radius = ActualWidth / 2 - room;
        var middle = new Point(ActualWidth / 2, ActualHeight / 2);
        Brush Find(string name) => (Brush)FindResource(name);
        var line = new Pen(Find("Line"), 1);

        d.DrawEllipse(Find("Backdrop"), new Pen(Find("Line"), 1.5), middle, radius, radius);
        d.DrawLine(line, middle with { X = middle.X - radius }, middle with { X = middle.X + radius });
        d.DrawLine(line, middle with { Y = middle.Y - radius }, middle with { Y = middle.Y + radius });
        if (tuning.DeadPercent > 0)
        {
            double dead = radius * tuning.DeadPercent / 100;
            d.PushOpacity(0.25);
            d.DrawEllipse(Find("Accent"), null, middle, dead, dead);
            d.Pop();
        }
        if (tuning.FullPercent < 100)
        {
            double full = radius * tuning.FullPercent / 100;
            d.DrawEllipse(null, new Pen(Find("Quiet"), 1) { DashStyle = DashStyles.Dash }, middle, full, full);
        }

        Point At(short px, short py) => new(middle.X + radius * px / short.MaxValue, middle.Y - radius * py / short.MaxValue);
        d.DrawEllipse(Find("Quiet"), null, At(x, y), 5, 5);
        var (tunedX, tunedY) = tuning.Apply(x, y);
        d.DrawEllipse(Find("Accent"), new Pen(Brushes.White, 1.5), At(tunedX, tunedY), 6, 6);
    }
}

/// <summary>A trigger as a bar: how far it is really pulled, and what games get.</summary>
sealed class PullView : FrameworkElement
{
    private (byte Pull, TriggerTuning Tuning)? _shown;

    public void Show(byte pull, TriggerTuning tuning)
    {
        if (_shown == (pull, tuning)) return;
        _shown = (pull, tuning);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext d)
    {
        if (_shown is not var (pull, tuning)) return;
        Brush Find(string name) => (Brush)FindResource(name);
        double half = ActualHeight / 2;
        d.DrawRoundedRectangle(Find("Backdrop"), new Pen(Find("Line"), 1), new Rect(0, 0, ActualWidth, ActualHeight), 4, 4);
        d.DrawRectangle(Find("Quiet"), null, new Rect(0, 1, ActualWidth * pull / 255, half - 1));
        d.DrawRectangle(Find("Accent"), null, new Rect(0, half, ActualWidth * tuning.Apply(pull) / 255, half - 1));
        foreach (int percent in new[] { tuning.DeadPercent, tuning.FullPercent })
            if (percent is > 0 and < 100) d.DrawRectangle(Find("Ink"), null, new Rect(ActualWidth * percent / 100 - 1, 0, 2, ActualHeight));
    }
}