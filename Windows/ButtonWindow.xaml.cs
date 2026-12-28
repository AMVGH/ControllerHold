using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

/// <summary>Settings for one button or key.</summary>
internal partial class ButtonWindow : Window
{
    private const int StepMs = 50, RapidStepMs = 10;

    private readonly bool _barReady;
    private readonly List<Step> _steps = [];
    private Keyboard? _keyboard;
    private KeyCode _source;
    private KeyCode _output;
    private XboxButton _xboxOutput;
    private int _durationMs;
    private int _rapidMs;
    private HoldMode _shownMode;

    /// <summary>One step of a macro as it is being edited.</summary>
    /// <param name="Output">An XboxButton or a KeyCode.</param>
    private sealed record Step(object Output, string Name, TextBox Hold, TextBox Pause);

    private ButtonWindow(Window owner, string name, HoldMode mode, int durationMs, int rapidMs, bool barReady)
    {
        InitializeComponent();
        Owner = owner;
        _barReady = barReady;
        _durationMs = durationMs;
        _rapidMs = rapidMs;
        Heading.Text = name;
        Title = $"{name} settings";
        ChoiceFor(mode).IsChecked = true;
    }

    /// <summary>Lets the user change what a controller button does. Null if nothing was saved.</summary>
    public static Mapping? Edit(Window owner, Mapping mapping, PadKind kind, bool barReady)
    {
        var window = new ButtonWindow(owner, mapping.Source.Label(kind), mapping.Mode, mapping.DurationMs, mapping.RapidMs, barReady);
        window.ShowOutputs(mapping.Output);
        foreach (var step in mapping.Macro ?? []) window.AddStep(step.Output, step.Output.ToString(), step.HoldMs, step.PauseMs);
        if (window.ShowDialog() != true) return null;
        return new Mapping(mapping.Source, window._xboxOutput, window.Mode, window._durationMs, window._rapidMs, window.ReadSteps<XboxButton>());
    }

    /// <summary>Lets the user change what a key does. Null if nothing was saved.</summary>
    public static KeyMapping? Edit(Window owner, KeyMapping mapping, Keyboard keyboard, bool barReady)
    {
        var window = new ButtonWindow(owner, $"{mapping.Source.Label()} key", mapping.Mode, mapping.DurationMs, mapping.RapidMs, barReady)
        {
            _keyboard = keyboard,
            _source = mapping.Source,
            _output = mapping.Output,
        };
        window.ShowKey();
        window.ShowMode();
        foreach (var step in mapping.Macro ?? []) window.AddStep(step.Output, step.Output.Label(), step.HoldMs, step.PauseMs);
        return window.ShowDialog() == true
            ? new KeyMapping(mapping.Source, window._output, window.Mode, window._durationMs, window._rapidMs, window.ReadSteps<KeyCode>()) : null;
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
        if (await NextKey() is { } key) _output = key;
        ShowKey();
    }

    private async void OnAddKey(object sender, RoutedEventArgs e)
    {
        AddKey.Content = "Press a key";
        if (await NextKey() is { } key) AddStep(key, key.Label(), MacroStep<KeyCode>.DefaultHoldMs, MacroStep<KeyCode>.DefaultPauseMs);
        AddKey.Content = "Add a key";
    }

    private async Task<KeyCode?> NextKey()
    {
        try
        {
            return await _keyboard!.CaptureNext();
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private void OnSameKey(object sender, RoutedEventArgs e)
    {
        _keyboard!.CancelCapture();
        _output = _source;
        ShowKey();
    }

    private void ShowOutputs(XboxButton selected)
    {
        _xboxOutput = selected;
        foreach (var output in Enum.GetValues<XboxButton>())
        {
            var choice = new RadioButton
            {
                Content = output.ToString(),
                Tag = output,
                GroupName = "Output",
                IsChecked = output == selected && Mode != HoldMode.Macro,
                Style = (Style)FindResource("Choice"),
            };

            // For a macro, every click adds a step instead, and the output stays as it was.
            choice.Click += (_, _) =>
            {
                if (Mode != HoldMode.Macro)
                {
                    _xboxOutput = output;
                    return;
                }
                choice.IsChecked = false;
                if (output != XboxButton.None) AddStep(output, output.ToString(), MacroStep<XboxButton>.DefaultHoldMs, MacroStep<XboxButton>.DefaultPauseMs);
            };
            Outputs.Children.Add(choice);
        }
    }

    private RadioButton ChoiceFor(HoldMode mode) => mode switch
    {
        HoldMode.Fixed => Fixed,
        HoldMode.Toggle => Toggle,
        HoldMode.Variable => Variable,
        HoldMode.Rapid => Rapid,
        HoldMode.Macro => Macro,
        _ => Normal,
    };

    private HoldMode Mode => Enum.GetValues<HoldMode>().First(m => ChoiceFor(m).IsChecked == true);

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        KeepTime();
        _shownMode = Mode;
        ShowMode();
    }

    /// <summary>Fixed time and Rapid fire share one box, so what was typed for one is kept when switching to the other.</summary>
    private void KeepTime()
    {
        if (!int.TryParse(Duration.Text, out int ms)) return;
        if (_shownMode == HoldMode.Fixed && IsInRange(HoldMode.Fixed, ms)) _durationMs = ms;
        if (_shownMode == HoldMode.Rapid && IsInRange(HoldMode.Rapid, ms)) _rapidMs = ms;
    }

    private void ShowMode()
    {
        var mode = Mode;
        bool isKey = _keyboard is not null;
        Explanation.Text = mode switch
        {
            HoldMode.Fixed => "Every press lasts the same time.",
            HoldMode.Toggle => "Press once to hold, press again to release.",
            HoldMode.Variable when _barReady => "Lets go when the bar on your screen is full.",
            HoldMode.Variable => "Lets go when the bar on your screen is full. After saving, set the bar up once under Settings.",
            HoldMode.Rapid => "Presses again and again while you hold it.",
            HoldMode.Macro when isKey => "One press plays these keys in order.",
            HoldMode.Macro => "One press plays these buttons in order. Select buttons below to add them.",
            _ => "Follows your finger.",
        };
        TimeRow.Visibility = mode is HoldMode.Fixed or HoldMode.Rapid ? Visibility.Visible : Visibility.Collapsed;
        TimeText.Text = mode == HoldMode.Rapid ? "ms from one press to the next" : "milliseconds";
        Duration.Text = (mode == HoldMode.Rapid ? _rapidMs : _durationMs).ToString();
        MacroRow.Visibility = mode == HoldMode.Macro ? Visibility.Visible : Visibility.Collapsed;
        AddKey.Visibility = isKey ? Visibility.Visible : Visibility.Collapsed;
        OutputHeading.Text = mode == HoldMode.Macro ? "Add a step" : isKey ? "Presses" : "Xbox output";
        OutputHeading.Visibility = isKey && mode == HoldMode.Macro ? Visibility.Collapsed : Visibility.Visible;
        Outputs.Visibility = isKey ? Visibility.Collapsed : Visibility.Visible;
        foreach (var choice in Outputs.Children.OfType<RadioButton>()) choice.IsChecked = mode != HoldMode.Macro && (XboxButton)choice.Tag == _xboxOutput;
        KeyRow.Visibility = isKey && mode != HoldMode.Macro ? Visibility.Visible : Visibility.Collapsed;
        Problem.Visibility = Visibility.Collapsed;
    }

    private void AddStep(object output, string name, int holdMs, int pauseMs)
    {
        if (_steps.Count >= MacroStep<KeyCode>.MaxSteps)
        {
            ShowProblem($"A macro can have up to {MacroStep<KeyCode>.MaxSteps} steps.");
            return;
        }

        TextBox Box(int ms, string what)
        {
            var box = new TextBox { Text = ms.ToString(), MaxLength = 5, Width = 76, Height = 32, TextAlignment = TextAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, BorderBrush = (Brush)FindResource("Line") };
            AutomationProperties.SetName(box, $"{name}, {what}, in milliseconds");
            return box;
        }
        _steps.Add(new Step(output, name, Box(holdMs, "hold"), Box(pauseMs, "then wait")));
        ShowSteps();
        StepScroll.ScrollToEnd();
    }

    private void ShowSteps()
    {
        foreach (var row in Steps.Children.OfType<Grid>()) row.Children.Clear();
        Steps.Children.Clear();
        for (int i = 0; i < _steps.Count; i++)
        {
            var step = _steps[i];
            int at = i;
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            foreach (var width in new[] { new GridLength(1, GridUnitType.Star), new GridLength(88), new GridLength(88), new GridLength(35), new GridLength(35) })
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            void Put(UIElement element, int column)
            {
                Grid.SetColumn(element, column);
                row.Children.Add(element);
            }
            Button Small(string icon, string what, Action click, bool enabled = true)
            {
                var button = new Button { Content = icon, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, Width = 32, Height = 32, Padding = new Thickness(0), ToolTip = what, IsEnabled = enabled, Style = (Style)FindResource("Quiet.Button") };
                AutomationProperties.SetName(button, $"{what}, step {at + 1}");
                button.Click += (_, _) => click();
                return button;
            }

            Put(new TextBlock { Text = $"{i + 1}.  {step.Name}", FontSize = 16, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }, 0);
            Put(step.Hold, 1);
            Put(step.Pause, 2);
            Put(Small("\uE70E", "Earlier", () => { (_steps[at - 1], _steps[at]) = (_steps[at], _steps[at - 1]); ShowSteps(); }, i > 0), 3);
            Put(Small("\uE711", "Remove", () => { _steps.RemoveAt(at); ShowSteps(); }), 4);
            Steps.Children.Add(row);
        }
    }

    /// <summary>The steps as they were typed. Only called after they were checked, or when they are not used.</summary>
    private List<MacroStep<T>>? ReadSteps<T>() where T : struct, Enum
    {
        var steps = _steps.Select(s => new MacroStep<T>((T)s.Output,
            int.TryParse(s.Hold.Text, out int hold) ? hold : MacroStep<T>.DefaultHoldMs,
            int.TryParse(s.Pause.Text, out int pause) ? pause : MacroStep<T>.DefaultPauseMs)).ToList();
        return steps.Count > 0 && MacroStep<T>.IsValid(steps) ? steps : null;
    }

    private void OnLess(object sender, RoutedEventArgs e) => ChangeTime(-1);

    private void OnMore(object sender, RoutedEventArgs e) => ChangeTime(1);

    private void ChangeTime(int direction)
    {
        bool rapid = Mode == HoldMode.Rapid;
        int current = int.TryParse(Duration.Text, out int ms) ? ms : rapid ? _rapidMs : _durationMs;
        var (min, max) = Range(Mode);
        Duration.Text = Math.Clamp(current + direction * (rapid ? RapidStepMs : StepMs), min, max).ToString();
    }

    private static (int Min, int Max) Range(HoldMode mode) =>
        mode == HoldMode.Rapid ? (Mapping.MinRapidMs, Mapping.MaxRapidMs) : (Mapping.MinDurationMs, Mapping.MaxDurationMs);

    private static bool IsInRange(HoldMode mode, int ms) => Range(mode) is var (min, max) && ms >= min && ms <= max;

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var mode = Mode;
        if (mode is HoldMode.Fixed or HoldMode.Rapid && !(int.TryParse(Duration.Text, out int time) && IsInRange(mode, time)))
        {
            var (min, max) = Range(mode);
            ShowProblem($"Enter a time from {min} to {max} ms.");
            Select(Duration);
            return;
        }
        if (mode == HoldMode.Macro)
        {
            if (_steps.Count == 0)
            {
                ShowProblem(_keyboard is null ? "Select at least one button below." : "Add at least one key.");
                return;
            }
            foreach (var step in _steps)
            {
                if (!IsMs(step.Hold, MacroStep<KeyCode>.MinHoldMs) || !IsMs(step.Pause, 0)) return;
            }
        }

        KeepTime();
        DialogResult = true;
    }

    private bool IsMs(TextBox box, int min)
    {
        if (int.TryParse(box.Text, out int ms) && ms >= min && ms <= MacroStep<KeyCode>.MaxMs) return true;
        ShowProblem($"Enter a time from {min} to {MacroStep<KeyCode>.MaxMs} ms.");
        Select(box);
        return false;
    }

    private static void Select(TextBox box)
    {
        box.Focus();
        box.SelectAll();
    }

    private void ShowProblem(string text)
    {
        Problem.Text = text;
        Problem.Visibility = Visibility.Visible;
    }
}