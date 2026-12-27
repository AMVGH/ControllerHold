using System.Windows;
using System.Windows.Controls;

/// <summary>Settings for one button or key.</summary>
internal partial class ButtonWindow : Window
{
    private const int StepMs = 50;

    private readonly bool _barReady;
    private Keyboard? _keyboard;
    private KeyCode _source;
    private KeyCode _output;
    private int _durationMs;

    private ButtonWindow(Window owner, string name, HoldMode mode, int durationMs, bool barReady)
    {
        InitializeComponent();
        Owner = owner;
        _barReady = barReady;
        _durationMs = durationMs;
        Heading.Text = name;
        Title = $"{name} settings";
        Duration.Text = durationMs.ToString();

        var choice = mode switch
        {
            HoldMode.Fixed => Fixed,
            HoldMode.Toggle => Toggle,
            HoldMode.Variable => Variable,
            _ => Normal,
        };
        choice.IsChecked = true;
    }

    /// <summary>Lets the user change what a controller button does. Null if nothing was saved.</summary>
    public static Mapping? Edit(Window owner, Mapping mapping, PadKind kind, bool barReady)
    {
        var window = new ButtonWindow(owner, mapping.Source.Label(kind), mapping.Mode, mapping.DurationMs, barReady);
        window.ShowOutputs(mapping.Output);
        if (window.ShowDialog() != true) return null;
        var output = window.Outputs.Children.OfType<RadioButton>().First(b => b.IsChecked == true);
        return new Mapping(mapping.Source, (XboxButton)output.Tag, window.Mode, window._durationMs);
    }

    /// <summary>Lets the user change what a key does. Null if nothing was saved.</summary>
    public static KeyMapping? Edit(Window owner, KeyMapping mapping, Keyboard keyboard, bool barReady)
    {
        var window = new ButtonWindow(owner, $"{mapping.Source.Label()} key", mapping.Mode, mapping.DurationMs, barReady)
        {
            _keyboard = keyboard,
            _source = mapping.Source,
            _output = mapping.Output,
        };
        window.OutputHeading.Text = "Presses";
        window.Outputs.Visibility = Visibility.Collapsed;
        window.KeyRow.Visibility = Visibility.Visible;
        window.ShowKey();
        return window.ShowDialog() == true ? new KeyMapping(mapping.Source, window._output, window.Mode, window._durationMs) : null;
    }

    protected override void OnClosed(EventArgs e)
    {
        _keyboard?.CancelCapture();
        base.OnClosed(e);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        // The next key is then meant for another program.
        _keyboard?.CancelCapture();
        base.OnDeactivated(e);
    }

    private void ShowKey()
    {
        KeyButton.Content = _output.Label();
        SameKey.IsEnabled = _output != _source;
    }

    private async void OnKeyChange(object sender, RoutedEventArgs e)
    {
        KeyButton.Content = "Press a key";
        try
        {
            _output = await _keyboard!.CaptureNext();
        }
        catch (OperationCanceledException)
        {
            // The old key stays.
        }
        ShowKey();
    }

    private void OnSameKey(object sender, RoutedEventArgs e)
    {
        _keyboard!.CancelCapture();
        _output = _source;
        ShowKey();
    }

    private void ShowOutputs(XboxButton selected)
    {
        foreach (var output in Enum.GetValues<XboxButton>())
        {
            Outputs.Children.Add(new RadioButton
            {
                Content = output.ToString(),
                Tag = output,
                GroupName = "Output",
                IsChecked = output == selected,
                Style = (Style)FindResource("Choice"),
            });
        }
    }

    private HoldMode Mode =>
        Fixed.IsChecked == true ? HoldMode.Fixed
        : Toggle.IsChecked == true ? HoldMode.Toggle
        : Variable.IsChecked == true ? HoldMode.Variable
        : HoldMode.Normal;

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        Explanation.Text = Mode switch
        {
            HoldMode.Fixed => "Every press lasts the same time.",
            HoldMode.Toggle => "Press once to hold, press again to release.",
            HoldMode.Variable when _barReady => "Lets go when the bar on your screen is full.",
            HoldMode.Variable => "Lets go when the bar on your screen is full. After saving, set the bar up once with Variable bar in the main window.",
            _ => "Follows your finger.",
        };
        TimeRow.Visibility = Mode == HoldMode.Fixed ? Visibility.Visible : Visibility.Collapsed;
        Problem.Visibility = Visibility.Collapsed;
    }

    private void OnLess(object sender, RoutedEventArgs e) => Step(-StepMs);

    private void OnMore(object sender, RoutedEventArgs e) => Step(StepMs);

    private void Step(int change)
    {
        int current = int.TryParse(Duration.Text, out int ms) ? ms : _durationMs;
        Duration.Text = Math.Clamp(current + change, Mapping.MinDurationMs, Mapping.MaxDurationMs).ToString();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        int duration = _durationMs;
        if (Mode == HoldMode.Fixed
            && (!int.TryParse(Duration.Text, out duration) || duration is < Mapping.MinDurationMs or > Mapping.MaxDurationMs))
        {
            Problem.Text = $"Enter a time from {Mapping.MinDurationMs} to {Mapping.MaxDurationMs} ms.";
            Problem.Visibility = Visibility.Visible;
            Duration.Focus();
            Duration.SelectAll();
            return;
        }

        _durationMs = duration;
        DialogResult = true;
    }
}
