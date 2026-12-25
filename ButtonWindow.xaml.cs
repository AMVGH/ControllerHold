using System.Windows;
using System.Windows.Controls;

/// <summary>Settings for one button.</summary>
internal partial class ButtonWindow : Window
{
    private const int StepMs = 50;

    private readonly PadButton _source;
    private readonly bool _barReady;

    public ButtonWindow(Mapping mapping, PadKind kind, bool barReady)
    {
        InitializeComponent();
        _source = mapping.Source;
        _barReady = barReady;
        Result = mapping;
        Heading.Text = mapping.Source.Label(kind);
        Title = $"{Heading.Text} settings";
        Duration.Text = mapping.DurationMs.ToString();

        foreach (var output in Enum.GetValues<XboxButton>())
        {
            Outputs.Children.Add(new RadioButton
            {
                Content = output.ToString(),
                Tag = output,
                GroupName = "Output",
                IsChecked = output == mapping.Output,
                Style = (Style)FindResource("Choice"),
            });
        }

        var choice = mapping.Mode switch
        {
            HoldMode.Fixed => Fixed,
            HoldMode.Toggle => Toggle,
            HoldMode.Variable => Variable,
            _ => Normal,
        };
        choice.IsChecked = true;
    }

    /// <summary>The new mapping, once the window has been saved.</summary>
    public Mapping Result { get; private set; }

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
        int current = int.TryParse(Duration.Text, out int ms) ? ms : Result.DurationMs;
        Duration.Text = Math.Clamp(current + change, Mapping.MinDurationMs, Mapping.MaxDurationMs).ToString();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        int duration = Result.DurationMs;
        if (Mode == HoldMode.Fixed
            && (!int.TryParse(Duration.Text, out duration) || duration is < Mapping.MinDurationMs or > Mapping.MaxDurationMs))
        {
            Problem.Text = $"Enter a time from {Mapping.MinDurationMs} to {Mapping.MaxDurationMs} ms.";
            Problem.Visibility = Visibility.Visible;
            Duration.Focus();
            Duration.SelectAll();
            return;
        }

        var output = Outputs.Children.OfType<RadioButton>().First(b => b.IsChecked == true);
        Result = new Mapping(_source, (XboxButton)output.Tag, Mode, duration);
        DialogResult = true;
    }
}
