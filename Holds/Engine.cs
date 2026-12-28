using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

/// <summary>What the window shows. Replaced as a whole, never edited.</summary>
/// <param name="OutputMissing">Whether the driver for the virtual controller is not installed.</param>
/// <param name="OnWinUsb">Whether the controller is read directly over USB.</param>
/// <param name="HidPath">The controller's device path, if it is read as a plain HID device.</param>
/// <param name="Real">What the real controller shows, before any tuning.</param>
sealed record EngineStatus(
    PadKind Controller, bool OutputReady, bool OutputMissing, bool OnWinUsb, string? HidPath, PadState Real, PadButton Active)
{
    public static readonly EngineStatus Nothing = new(PadKind.None, false, false, false, null, PadState.Neutral, PadButton.None);

    public PadButton Pressed => Real.Buttons;
}

/// <summary>Something held down on a controller or on the keyboard.</summary>
readonly record struct Input(PadButton Button, KeyCode Key);

/// <summary>Reads the real controller on its own thread and drives the virtual one.</summary>
sealed class Engine : IDisposable
{
    private const int OutputRetryMs = 3000;
    private const int PollMs = 4;

    private readonly CancellationTokenSource _stop = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly BarWatcher _watcher;
    private readonly Mapper _mapper;
    private readonly DefenseRecorder? _defense;
    private readonly SonyPad _sony = new();
    private readonly XboxPad _xbox = new();
    private readonly UsbXboxPad _usbXbox = new();
    private readonly StandardPad _standard = new();
    private readonly Thread _thread;
    private readonly Task _ready;

    private volatile Profile _profile;
    private volatile EngineStatus _status = EngineStatus.Nothing;
    private volatile bool _enabled = true;
    private volatile bool _passthrough;
    private VirtualPad? _pad;
    private long _nextOutputTry;
    private bool _outputMissing;
    private string? _lastError;

    /// <summary>Leaves all controllers alone until <paramref name="ready"/> completes.</summary>
    public Engine(Profile profile, Task ready)
    {
        _watcher = new BarWatcher(_clock) { Bar = profile.Bar };
        _mapper = new Mapper(_watcher);
        if (DebugMode.IsAvailable) _defense = new DefenseRecorder(() => _watcher.IsBusy);
        Keyboard = new Keyboard(_clock, _watcher);
        Keyboard.SetMappings(profile.Keys);
        _profile = profile;
        _ready = ready;
        _thread = new Thread(Loop) { IsBackground = true, Name = "Controller" };
        _thread.Start();
    }

    public EngineStatus Status => _status;

    /// <summary>Keys are held by this, whether or not a controller is connected.</summary>
    public Keyboard Keyboard { get; }

    /// <summary>While off, holds are cleared and the virtual controller is unplugged.</summary>
    public bool Enabled
    {
        get => _enabled;
        set => _enabled = Keyboard.Enabled = value;
    }

    /// <summary>The bar that Variable holds watch.</summary>
    public Bar? Bar => _watcher.Bar;

    /// <summary>While on, every button follows the finger, whatever its hold.</summary>
    public bool Passthrough
    {
        get => _passthrough;
        set => _passthrough = Keyboard.Passthrough = value;
    }

    /// <summary>Works from the next press on. Holds of buttons that stay the same go on.</summary>
    public void Use(Profile profile)
    {
        if (profile.Bar != _watcher.Bar) _watcher.Bar = profile.Bar;
        if (profile.Keys != _profile.Keys) Keyboard.SetMappings(profile.Keys);
        _profile = profile;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _thread.Join();
        Keyboard.Dispose();
        _defense?.Dispose();
        _watcher.Dispose();
        _stop.Dispose();
    }

    private void Loop()
    {
        // Closing the program also ends the wait.
        WaitHandle.WaitAny([((IAsyncResult)_ready).AsyncWaitHandle, _stop.Token.WaitHandle]);

        // Windows otherwise rounds short waits up to about 16 ms, which would delay presses.
        timeBeginPeriod(1);
        IRealPad? current = null;
        bool everConnected = false;

        while (!_stop.IsCancellationRequested)
        {
            ReadControllers();

            // One read directly over USB is there on purpose, so it comes first.
            IRealPad xbox = _usbXbox.Connected ? _usbXbox : _xbox;
            var next = Choose(current, _sony, xbox, _standard);
            if (next != current)
            {
                // Never carry a held button over from a controller that is no longer in use.
                _mapper.Reset();
                current = next;
                everConnected |= next is not null;
                ShotLog.Note(next is null ? "controller gone" : "controller in use: " + next.Kind.Label());
            }

            // A tap can be over before this loop sees it, but it still counts.
            var state = current?.State ?? PadState.Neutral;
            var usbPresses = _usbXbox.TakePresses();
            var standardPresses = _standard.TakePresses();
            if (current == _usbXbox) state = state with { Buttons = state.Buttons | usbPresses };
            if (current == _standard) state = state with { Buttons = state.Buttons | standardPresses };

            // Without a controller, the keyboard is in use, and games should not see a virtual one.
            if (_enabled && everConnected)
            {
                _mapper.SetMappings(CurrentMappings());
                _mapper.Tuning = _profile.Tuning;
                Send(_mapper.Apply(state, _clock.ElapsedMilliseconds));
            }
            else
            {
                _mapper.Reset();
                Unplug();
            }

            _status = new(current?.Kind ?? PadKind.None, _pad is not null, _outputMissing, current == _usbXbox && current is not null,
                current?.HidPath, state, _mapper.Active);
        }

        _sony.Dispose();
        _standard.Dispose();
        _usbXbox.Dispose();
        _pad?.Dispose();
        timeEndPeriod(1);
    }

    /// <summary>What is held down now that may be the press that fills the bar.</summary>
    public IReadOnlySet<Input> BarInputs()
    {
        // Triggers are often held for sprinting and most keys for moving, so those only count if set to Variable.
        var variable = _profile.Buttons.Where(m => m.Mode == HoldMode.Variable).Aggregate(PadButton.None, (all, m) => all | m.Source);
        var buttons = _status.Pressed & (~(PadButton.L2 | PadButton.R2) | variable);
        var variableKeys = Keyboard.VariableKeys;
        var keys = Keyboard.Pressed.Where(k => variableKeys.Count > 0 ? variableKeys.Contains(k) : !MovementKeys.Contains(k));

        var inputs = keys.Select(k => new Input(PadButton.None, k)).ToHashSet();
        foreach (var button in Enum.GetValues<PadButton>())
            if (button != PadButton.None && buttons.HasFlag(button)) inputs.Add(new Input(button, KeyCode.None));
        return inputs;
    }

    private static readonly KeyCode[] MovementKeys =
    [
        KeyCode.W, KeyCode.A, KeyCode.S, KeyCode.D, KeyCode.Up, KeyCode.Down, KeyCode.Left, KeyCode.Right,
        KeyCode.LeftShift, KeyCode.RightShift, KeyCode.LeftCtrl, KeyCode.RightCtrl, KeyCode.LeftAlt, KeyCode.RightAlt,
        KeyCode.LeftWin, KeyCode.RightWin, KeyCode.Tab,
    ];

    private IReadOnlyList<Mapping> CurrentMappings() =>
        _passthrough ? _profile.Buttons.Select(m => m with { Mode = HoldMode.Normal }).ToList() : _profile.Buttons;

    private void ReadControllers()
    {
        _sony.Poll(_clock.ElapsedMilliseconds);
        if (!_sony.Connected) _stop.Token.WaitHandle.WaitOne(_watcher.IsBusy ? 1 : PollMs);

        // If our own slot is unknown, a newly found controller could be the virtual one.
        if (_pad is not null && _pad.Slot is null) _xbox.DelaySearch(_clock.ElapsedMilliseconds);
        _xbox.Poll(_clock.ElapsedMilliseconds, _pad?.Slot);
    }

    /// <summary>Picks which controller to follow.</summary>
    public static IRealPad? Choose(IRealPad? current, params IRealPad[] pads)
    {
        var connected = pads.Where(p => p.Connected).ToList();
        if (current is null || !connected.Contains(current)) return connected.FirstOrDefault();

        // Pressing a button on an idle one takes over, unless the one in use is also pressed.
        if (current.State.Buttons != PadButton.None) return current;
        return connected.FirstOrDefault(p => p.State.Buttons != PadButton.None) ?? current;
    }

    private void Unplug()
    {
        if (_pad is null) return;
        _pad.Dispose();
        _pad = null;
        _nextOutputTry = 0;
        _xbox.DelaySearch(_clock.ElapsedMilliseconds);
    }

    /// <summary>Sends to the virtual controller, connecting it first if needed.</summary>
    private void Send(XboxState state)
    {
        if (_pad is null && _clock.ElapsedMilliseconds < _nextOutputTry) return;

        try
        {
            _pad ??= new VirtualPad();
            _pad.Send(state);
            _outputMissing = false;
        }
        catch (Exception e)
        {
            // The driver is missing or went away. The window reports it, and this retries.
            Log(e);
            Unplug();
            _outputMissing = e is Nefarius.ViGEm.Client.Exceptions.VigemBusNotFoundException;
            _nextOutputTry = _clock.ElapsedMilliseconds + OutputRetryMs;
        }
    }

    /// <summary>Records each new kind of failure once, in errors.log next to the program.</summary>
    private void Log(Exception e)
    {
        if (e.Message == _lastError) return;
        _lastError = e.Message;

        try
        {
            File.AppendAllText(AppFiles.At("errors.log"), $"{DateTime.Now:u} {e}\n\n");
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            // Logging must never stop the controller.
        }
    }

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint ms);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint ms);
}
