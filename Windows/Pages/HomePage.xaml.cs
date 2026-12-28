using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

/// <summary>What is going on at a glance.</summary>
internal partial class HomePage : UserControl, IPage
{
    private readonly Workspace _workspace;
    private readonly Dictionary<Button, (TextBlock Title, TextBlock Text)> _cards = [];

    /// <param name="open">Opens the page with the given name.</param>
    public HomePage(Workspace workspace, Action<string> open)
    {
        InitializeComponent();
        _workspace = workspace;
        Make(ControllerCard, "\uE7FC", () => open("Controller"));
        Make(ProfileCard, "\uE716", () => open("Profiles"));
        Make(LogCard, "\uE8FD", () => open("Shot log"));
        Make(SticksCard, "\uE9E9", () => open("Sticks"));
    }

    public void Refresh()
    {
        var status = _workspace.Engine.Status;
        bool connected = status.Controller != PadKind.None;
        Set(ControllerCard, connected ? $"{status.Controller.Label()} controller" : "No controller",
            !_workspace.Engine.Enabled ? "Disabled. Everything works as usual."
            : !connected ? "Connect one and press a button on it. The keyboard works without."
            : status.OutputReady ? "Connected, and games see the virtual controller."
            : status.OutputMissing ? "The virtual controller is not installed yet."
            : "The virtual controller is not available. The reason is in errors.log.");

        var profile = _workspace.Current;
        int holds = profile.Buttons.Count(m => m.Mode != HoldMode.Normal) + profile.Keys.Count;
        Set(ProfileCard, profile.Name, $"{(holds == 1 ? "1 button or key" : $"{holds} buttons and keys")} set up. "
            + (profile.Program is null ? "Used whenever no other profile fits." : $"Used for {profile.Program}."));

        var (hits, shots) = LogPage.Count(SessionLog.Newest());
        Set(LogCard, shots == 0 ? "No timed shots yet" : $"{hits} of {shots} on time", shots == 0 ? "Variable holds show up in the shot log." : $"{100.0 * hits / shots:0}% since you opened Inputsmith.");
        Set(SticksCard, "Sticks and triggers", profile.Tuning == PadTuning.Plain ? "No deadzones set. They react as they come." : "Tuned with your deadzones and curves.");
    }

    private void Make(Button card, string icon, Action open)
    {
        var title = new TextBlock { FontSize = 20, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var text = new TextBlock { Margin = new Thickness(0, 7, 0, 0), TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Quiet") };
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = icon, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 24, Margin = new Thickness(0, 0, 0, 18), Foreground = (Brush)FindResource("Accent.Text") });
        content.Children.Add(title);
        content.Children.Add(text);
        card.Content = content;
        card.Click += (_, _) => open();
        _cards[card] = (title, text);
    }

    private void Set(Button card, string title, string text)
    {
        _cards[card].Title.Text = title;
        _cards[card].Text.Text = text;
    }
}