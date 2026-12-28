using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

/// <summary>Something the sidebar can show.</summary>
interface IPage
{
    /// <summary>Called many times a second while the page is shown.</summary>
    void Refresh();
}

/// <summary>The sidebar and the page next to it.</summary>
internal partial class MainWindow : Window
{
    // The window must not take time from a game that is in front of it.
    private static readonly TimeSpan InFront = TimeSpan.FromMilliseconds(16);
    private static readonly TimeSpan Behind = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan Minimized = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan ProgramCheck = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan BetweenUpdateChecks = TimeSpan.FromHours(12);

    public static readonly Brush Ready = Paint(91, 184, 120);
    public static readonly Brush Off = Paint(118, 125, 132);

    private readonly Workspace _workspace;
    private readonly Action _controllersMayBeRead;
    private readonly DispatcherTimer _refresh = new() { Interval = InFront };
    private readonly DispatcherTimer _programs = new() { Interval = ProgramCheck };
    private readonly DispatcherTimer _updates = new() { Interval = BetweenUpdateChecks };
    private readonly Dictionary<string, (RadioButton Tab, Func<UserControl> Create)> _pages = [];
    private readonly Dictionary<string, UserControl> _made = [];

    private PadKind _connected = PadKind.None;
    private bool _fixingDriver;
    private bool _reconnecting;
    private SetupStep _setupStep;
    private bool _settingUp;
    private string? _setupResult;
    private (PadKind, bool, bool, string?)? _setupCheckedFor;
    private Version? _update;
    private Version? _updateForLater;

    /// <param name="controllersMayBeRead">Called once the drivers are as the user wants them.</param>
    public MainWindow(Workspace workspace, Action controllersMayBeRead)
    {
        InitializeComponent();
        _workspace = workspace;
        _controllersMayBeRead = controllersMayBeRead;

        AddPage("Home", "\uE80F", () => new HomePage(_workspace, Open));
        AddPage("Controller", "\uE7FC", () => new PadPage(_workspace, false));
        AddPage("Keyboard", "\uE765", () => new PadPage(_workspace, true));
        AddPage("Sticks", "\uE9E9", () => new SticksPage(_workspace));
        AddPage("Shot log", "\uE8FD", () => new LogPage());
        AddPage("Profiles", "\uE716", () => new ProfilesPage(_workspace));
        AddPage("Settings", "\uE713", () => new SettingsPage(_workspace, UseXboxDriver, CheckForUpdate));
        Open("Home");

        _workspace.Changed += ShowProfile;
        _workspace.NotSaved += reason => MessageBox.Show(this, "The change works now, but could not be saved for next time.\n\n" + reason, Title);
        ShowProfile();
        ShowPower();
        ShowStatus();

        _refresh.Tick += (_, _) => ShowStatus();
        _refresh.Start();
        _programs.Tick += (_, _) =>
        {
            // A profile that is being edited must not be swapped for another one.
            if (OwnedWindows.Count == 0) _workspace.Follow(Programs.InFront());
        };
        _programs.Start();
        _updates.Tick += async (_, _) => await CheckForUpdate(false);
        _updates.Start();
        Loaded += async (_, _) => await FixDriver();
        Loaded += async (_, _) => await CheckForUpdate(false);
    }

    private static SolidColorBrush Paint(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    protected override void OnClosed(EventArgs e)
    {
        _refresh.Stop();
        _programs.Stop();
        _updates.Stop();
        base.OnClosed(e);
    }

    private void AddPage(string name, string icon, Func<UserControl> create)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock { Text = icon, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16, Width = 30, VerticalAlignment = VerticalAlignment.Center });
        content.Children.Add(new TextBlock { Text = name, FontSize = 15, VerticalAlignment = VerticalAlignment.Center });
        var tab = new RadioButton { GroupName = "Pages", Content = content, Style = (Style)FindResource("Nav") };
        AutomationProperties.SetName(tab, name);
        tab.Checked += (_, _) => Show(name);
        Nav.Children.Add(tab);
        _pages[name] = (tab, create);
    }

    private void Open(string name) => _pages[name].Tab.IsChecked = true;

    private void Show(string name)
    {
        if (!_made.TryGetValue(name, out var page)) page = _made[name] = _pages[name].Create();
        Host.Content = page;
        ((IPage)page).Refresh();
        page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
    }

    private void ShowProfile() => ProfileName.Text = _workspace.Current.Name;

    private void ShowPower()
    {
        bool enabled = _workspace.Engine.Enabled;
        Power.Content = enabled ? "Disable" : "Enable";
        Power.Style = (Style)FindResource(enabled ? "Quiet.Button" : "Solid.Button");
    }

    private void OnPower(object sender, RoutedEventArgs e)
    {
        _workspace.Engine.Enabled = !_workspace.Engine.Enabled;
        ShowPower();
    }

    private void ShowStatus()
    {
        var wanted = WindowState == WindowState.Minimized ? Minimized : IsActive ? InFront : Behind;
        if (_refresh.Interval != wanted) _refresh.Interval = wanted;

        var status = _workspace.Engine.Status;
        if (status.Controller != _connected)
        {
            _connected = status.Controller;
            if (_reconnecting && _connected == PadKind.Xbox)
            {
                _reconnecting = false;
                ShowNotice(null);
            }
        }

        bool connected = status.Controller != PadKind.None, enabled = _workspace.Engine.Enabled;
        InputDot.Fill = connected ? Ready : Off;
        InputText.Text = connected ? $"{status.Controller.Label()} controller" : "No controller";
        OutputDot.Fill = !enabled || !status.OutputReady ? Off : Ready;
        OutputText.Text = !enabled ? "Disabled" : status.OutputReady ? "Virtual pad ready" : "Keyboard only";

        ShowSetup(status);
        ShowUpdate();
        if (WindowState != WindowState.Minimized) (Host.Content as IPage)?.Refresh();
    }

    private void ShowNotice(string? notice)
    {
        Notice.Text = notice ?? "";
        Notice.Visibility = notice is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Offers to switch a leaking controller's driver, before controllers may be read.</summary>
    private async Task FixDriver()
    {
        // Lets the window appear first.
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        if (await Task.Run(DriverFix.IsNeeded) && DriverFix.IsWanted(this))
        {
            _fixingDriver = true;
            ShowNotice("Changing the controller's driver. Choose Yes when Windows asks");
            await ChangeDriver(false);
            _fixingDriver = false;
        }
        _controllersMayBeRead();
    }

    private async void UseXboxDriver()
    {
        ShowNotice("Changing the controller's driver. Choose Yes when Windows asks");
        await ChangeDriver(true);
    }

    private async Task ChangeDriver(bool undo)
    {
        var window = new WindowInteropHelper(this).EnsureHandle();
        string? problem = await Task.Run(() => DriverFix.Run(window, undo));
        _reconnecting = problem is null;
        ShowNotice(problem ?? "Driver changed. If the controller does not connect, plug it in again");
    }

    private void ShowSetup(EngineStatus status)
    {
        CheckSetup(status);
        string? text = _setupResult ?? _setupStep switch
        {
            SetupStep.InstallOutput => "Games need the free ViGEmBus driver to see your holds. Inputsmith downloads it from its maker and starts the installer.",
            SetupStep.InstallHiding => "Games can still see your real presses. The free HidHide driver prevents that. Inputsmith downloads it from its maker and starts the installer.",
            SetupStep.HideController => "Games can still see the real presses of this controller. Hide them, so only what you set up gets through.",
            _ => null,
        };
        SetupBar.Visibility = text is not null && !_fixingDriver ? Visibility.Visible : Visibility.Collapsed;
        SetupText.Text = _settingUp ? "Setting up. Follow the installer if one opens" : text ?? "";
        SetupButton.IsEnabled = !_settingUp;
        SetupButton.Content = _setupResult is not null ? "OK" : _setupStep == SetupStep.HideController ? "Hide" : "Install";
    }

    /// <summary>Looks once for a missing step whenever something about the controller changes.</summary>
    private async void CheckSetup(EngineStatus status)
    {
        var now = (status.Controller, status.OutputMissing, status.OutputReady, status.HidPath);
        if (_settingUp || !_workspace.Engine.Enabled || now == _setupCheckedFor) return;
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
        string result = await Setup.Run(_setupStep, _workspace.Engine.Status);
        _settingUp = false;
        _setupStep = SetupStep.None;
        _setupResult = result;
        _setupCheckedFor = null;
    }

    /// <summary>Asks GitHub for a newer version and offers it.</summary>
    /// <param name="askedFor">Whether the user asked, so that a version they put off is offered again.</param>
    /// <returns>What came out of it, for the user to read.</returns>
    private async Task<string> CheckForUpdate(bool askedFor)
    {
        if (await UpdateCheck.Newest() is not { } newest) return "Could not reach GitHub. Try again later.";
        if (askedFor) _updateForLater = null;
        _update = newest > UpdateCheck.Installed ? newest : null;
        ShowUpdate();
        return _update is null ? "You have the newest version." : $"Version {newest} is available.";
    }

    /// <summary>One bar at a time: whatever keeps the controller from working comes first.</summary>
    private void ShowUpdate()
    {
        bool isShown = _update is not null && _update != _updateForLater
            && SetupBar.Visibility != Visibility.Visible && Notice.Visibility != Visibility.Visible;
        UpdateBar.Visibility = isShown ? Visibility.Visible : Visibility.Collapsed;
        if (isShown) UpdateText.Text = $"Inputsmith {_update} is available. You have {UpdateCheck.Installed}.";
    }

    private void OnUpdateLater(object sender, RoutedEventArgs e)
    {
        _updateForLater = _update;
        ShowUpdate();
    }

    private void OnUpdate(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(UpdateCheck.Page) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception)
        {
            MessageBox.Show(this, "The browser could not be opened. The download is here:\n\n" + UpdateCheck.Page, Title);
        }
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}