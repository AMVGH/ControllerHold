using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

/// <summary>What the window shows. Replaced as a whole, never edited.</summary>
sealed record EngineStatus(PadKind Controller, bool OutputReady, PadButton Pressed, PadButton Active);

/// <summary>Reads the real controller on its own thread and drives the virtual one.</summary>
sealed class Engine : IDisposable
{
    private const int OutputRetryMs = 3000;
    private const int PollMs = 4;

    private readonly CancellationTokenSource _stop = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly BarWatcher _watcher;
    private readonly Mapper _mapper;
    private readonly Ds4 _ps4 = new();
    private readonly XboxPad _xbox = new();
    private readonly UsbXboxPad _usbXbox = new();
    private readonly Thread _thread;
    private readonly Task _ready;

    private volatile IReadOnlyList<Mapping> _mappings;
    private volatile EngineStatus _status = new(PadKind.None, false, PadButton.None, PadButton.None);
    private volatile bool _enabled = true;
    private volatile bool _passthrough;
    private VirtualPad? _pad;
    private long _nextOutputTry;
    private string? _lastError;

    /// <summary>Leaves all controllers alone until <paramref name="ready"/> completes.</summary>
    public Engine(IReadOnlyList<Mapping> mappings, Bar? bar, Task ready)
    {
        _watcher = new BarWatcher(_clock) { Bar = bar };
        _mapper = new Mapper(_watcher);
        _mappings = mappings;
        _ready = ready;
        _thread = new Thread(Loop) { IsBackground = true, Name = "Controller" };
        _thread.Start();
    }

    public EngineStatus Status => _status;

    /// <summary>While off, holds are cleared and the virtual controller is unplugged.</summary>
    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    /// <summary>The bar that Variable holds watch.</summary>
    public Bar? Bar
    {
        get => _watcher.Bar;
        set => _watcher.Bar = value;
    }

    /// <summary>While on, every button follows the finger, whatever its hold.</summary>
    public bool Passthrough
    {
        get => _passthrough;
        set => _passthrough = value;
    }

    public void SetMappings(IReadOnlyList<Mapping> mappings) => _mappings = mappings;

    public void Dispose()
    {
        _stop.Cancel();
        _thread.Join();
        _watcher.Dispose();
        _stop.Dispose();
    }

    private void Loop()
    {
        // Closing the program also ends the wait.
        WaitHandle.WaitAny([((IAsyncResult)_ready).AsyncWaitHandle, _stop.Token.WaitHandle]);

        // Windows otherwise rounds short waits up to about 16 ms, which would delay presses.
        timeBeginPeriod(1);
        var current = PadKind.None;

        while (!_stop.IsCancellationRequested)
        {
            ReadControllers();

            // One read directly over USB is there on purpose, so it comes first.
            IRealPad xbox = _usbXbox.Connected ? _usbXbox : _xbox;
            var next = Choose(current, _ps4, xbox);
            if (next != current)
            {
                // Never carry a held button over from a controller that is no longer in use.
                _mapper.Reset();
                current = next;
            }

            var state = current switch
            {
                PadKind.PS4 => _ps4.State,
                PadKind.Xbox => xbox.State,
                _ => PadState.Neutral,
            };

            // A tap can be over before this loop sees it, but it still counts.
            var presses = _usbXbox.TakePresses();
            if (current == PadKind.Xbox && xbox == _usbXbox) state = state with { Buttons = state.Buttons | presses };

            if (_enabled)
            {
                _mapper.SetMappings(CurrentMappings());
                Send(_mapper.Apply(state, _clock.ElapsedMilliseconds));
            }
            else
            {
                _mapper.Reset();
                Unplug();
            }

            _status = new(current, _pad is not null, state.Buttons, _mapper.Active);
        }

        _ps4.Dispose();
        _usbXbox.Dispose();
        _pad?.Dispose();
        timeEndPeriod(1);
    }

    /// <summary>The buttons set to Variable.</summary>
    public PadButton VariableButtons =>
        _mappings.Where(m => m.Mode == HoldMode.Variable).Aggregate(PadButton.None, (all, m) => all | m.Source);

    private IReadOnlyList<Mapping> CurrentMappings() =>
        _passthrough ? _mappings.Select(m => m with { Mode = HoldMode.Normal }).ToList() : _mappings;

    private void ReadControllers()
    {
        _ps4.Poll(_clock.ElapsedMilliseconds);
        if (!_ps4.Connected) _stop.Token.WaitHandle.WaitOne(_watcher.IsBusy ? 1 : PollMs);

        // If our own slot is unknown, a newly found controller could be the virtual one.
        if (_pad is not null && _pad.Slot is null) _xbox.DelaySearch(_clock.ElapsedMilliseconds);
        _xbox.Poll(_clock.ElapsedMilliseconds, _pad?.Slot);
    }

    /// <summary>Picks which controller to follow.</summary>
    private static PadKind Choose(PadKind current, IRealPad ps4, IRealPad xbox)
    {
        if (!ps4.Connected) return xbox.Connected ? PadKind.Xbox : PadKind.None;
        if (!xbox.Connected) return PadKind.PS4;

        // Both are connected: pressing a button on the idle one takes over, unless the other is also pressed.
        bool ps4Pressed = ps4.State.Buttons != PadButton.None;
        bool xboxPressed = xbox.State.Buttons != PadButton.None;
        if (ps4Pressed != xboxPressed) return ps4Pressed ? PadKind.PS4 : PadKind.Xbox;
        return current == PadKind.None ? PadKind.PS4 : current;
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
        }
        catch (Exception e)
        {
            // The driver is missing or went away. The window reports it, and this retries.
            Log(e);
            Unplug();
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
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "errors.log"), $"{DateTime.Now:u} {e}\n\n");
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
