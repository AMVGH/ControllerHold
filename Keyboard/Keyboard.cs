using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

/// <summary>
/// Holds keyboard keys. Real presses of keys that were set up are kept from other programs, and
/// the timed press is sent in their place. All other keys are left alone.
/// </summary>
sealed class Keyboard : IDisposable
{
    // Written on every press we send, so that it is never taken for a real one.
    private const nuint OwnMark = 0x43484F4C;

    // A held key repeats at least this often. After a longer gap, Windows hid the release from us.
    private const int LongestRepeatMs = 1200;

    private sealed record Press(KeyCode Key, bool Down, bool Repeat, bool Taken, long TimeMs);

    private readonly Stopwatch _clock;
    private readonly BarWatcher _watcher;
    private readonly HookProc _hookProc;
    private readonly Thread _hookThread;
    private readonly Thread _worker;
    private readonly ManualResetEventSlim _hookStarted = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly ConcurrentQueue<Press> _presses = new();
    private uint _hookThreadId;

    private volatile IReadOnlyList<KeyMapping> _mappings = [];
    private volatile IReadOnlySet<KeyCode> _managed = new HashSet<KeyCode>();
    private volatile IReadOnlySet<KeyCode> _pressed = new HashSet<KeyCode>();
    private volatile IReadOnlySet<KeyCode> _active = new HashSet<KeyCode>();
    private volatile bool _enabled = true;
    private volatile bool _passthrough;
    private volatile bool _stopped;
    private TaskCompletionSource<KeyCode>? _capture;

    // Only used by the hook.
    private readonly Dictionary<KeyCode, long> _down = [];
    private readonly HashSet<KeyCode> _taken = [];

    // Only used by the worker.
    private readonly Dictionary<KeyCode, (KeyMapping Mapping, HoldButton Hold, MacroPlayer<KeyCode> Macro)> _rows = [];
    private readonly HashSet<KeyCode> _held = [];
    private HashSet<KeyCode> _sent = [];
    private IReadOnlyList<KeyMapping>? _applied;
    private bool _running;

    public Keyboard(Stopwatch clock, BarWatcher watcher)
    {
        _clock = clock;
        _watcher = watcher;
        _hookProc = OnKey;
        _hookThread = new Thread(RunHook) { IsBackground = true, Name = "Keys", Priority = ThreadPriority.Highest };
        _worker = new Thread(Work) { IsBackground = true, Name = "Key holds", Priority = ThreadPriority.AboveNormal };
        _hookThread.Start();
        _hookStarted.Wait();
        _worker.Start();
    }

    /// <summary>Whether Windows lets this program read the keyboard.</summary>
    public bool IsReady { get; private set; }

    /// <summary>All keys that are really down.</summary>
    public IReadOnlySet<KeyCode> Pressed => _pressed;

    /// <summary>The keys whose output is currently held.</summary>
    public IReadOnlySet<KeyCode> Active => _active;

    /// <summary>The keys set to Variable.</summary>
    public IReadOnlyList<KeyCode> VariableKeys =>
        _mappings.Where(m => m.Mode == HoldMode.Variable).Select(m => m.Source).ToList();

    /// <summary>While off, every key does what it normally does.</summary>
    public bool Enabled
    {
        set { _enabled = value; _wake.Set(); }
    }

    /// <summary>While on, every key follows the finger, whatever its hold.</summary>
    public bool Passthrough
    {
        set { _passthrough = value; SetMappings(_mappings); }
    }

    public void SetMappings(IReadOnlyList<KeyMapping> mappings)
    {
        // A key that others are turned into must also go through here, or letting go of one
        // would end the press of the other.
        _managed = mappings.Where(m => !m.IsPlain).SelectMany(m =>
            m.Mode == HoldMode.Macro ? (m.Macro ?? []).Select(s => s.Output).Append(m.Source) : [m.Source, m.Output]).ToHashSet();
        _mappings = mappings.ToList();
        _wake.Set();
    }

    /// <summary>Waits for the next key press and keeps it from every program, including this one.</summary>
    public Task<KeyCode> CaptureNext()
    {
        var next = new TaskCompletionSource<KeyCode>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _capture, next)?.TrySetCanceled();
        return next.Task;
    }

    public void CancelCapture() => Interlocked.Exchange(ref _capture, null)?.TrySetCanceled();

    public void Dispose()
    {
        CancelCapture();
        PostThreadMessage(_hookThreadId, WM_QUIT, 0, 0);
        _hookThread.Join();
        _stopped = true;
        _wake.Set();
        _worker.Join();
        _wake.Dispose();
        _hookStarted.Dispose();
    }

    private void RunHook()
    {
        _hookThreadId = GetCurrentThreadId();
        nint hook = SetWindowsHookEx(WH_KEYBOARD_LL, _hookProc, GetModuleHandle(null), 0);
        IsReady = hook != 0;

        // Makes sure the thread can already be told to quit.
        PeekMessage(out _, 0, 0, 0, 0);
        _hookStarted.Set();

        while (GetMessage(out _, 0, 0, 0) > 0) { }
        if (hook != 0) UnhookWindowsHookEx(hook);
    }

    /// <summary>Windows waits for this on every key press, so it only decides and leaves the work to the worker.</summary>
    private nint OnKey(int code, nint message, ref KeyData data)
    {
        bool taken = code >= 0 && data.ExtraInfo != OwnMark && Decode(data) is { } key && Take(key, (data.Flags & KeyIsUp) == 0);
        return taken ? 1 : CallNextHookEx(0, code, message, ref data);
    }

    /// <summary>Notes a real key going down or up. Returns whether to keep it from other programs.</summary>
    private bool Take(KeyCode key, bool down)
    {
        long now = _clock.ElapsedMilliseconds;
        if (!down)
        {
            _down.Remove(key);
            bool wasTaken = _taken.Remove(key);
            Queue(new Press(key, false, false, wasTaken, now));
            return wasTaken;
        }

        bool repeat = _down.TryGetValue(key, out long last) && now - last < LongestRepeatMs;
        _down[key] = now;
        if (repeat)
        {
            if (!_taken.Contains(key)) return false;
            Queue(new Press(key, true, true, true, now));
            return true;
        }

        if (Interlocked.Exchange(ref _capture, null) is { } capture)
        {
            capture.TrySetResult(key);
            _taken.Add(key);
            return true;
        }

        // Keys typed into our own windows are settings, not presses to hold.
        bool taken = _enabled && _managed.Contains(key) && !IsOwnWindowInFront();
        if (taken) _taken.Add(key);
        else _taken.Remove(key);
        Queue(new Press(key, true, false, taken, now));
        return taken;
    }

    private void Queue(Press press)
    {
        _presses.Enqueue(press);
        _wake.Set();
    }

    private void Work()
    {
        // Lets a hold end within a millisecond or two of its time.
        timeBeginPeriod(1);
        while (!_stopped)
        {
            _wake.WaitOne(_running ? 1 : Timeout.Infinite);
            ApplyMappings();
            while (_presses.TryDequeue(out var press)) Handle(press);
            Update(_clock.ElapsedMilliseconds);
        }

        // Nothing may stay pressed after the program has closed.
        Send([]);
        timeEndPeriod(1);
    }

    private void ApplyMappings()
    {
        if (!_enabled)
        {
            _rows.Clear();
            _held.Clear();
            _applied = null;
            return;
        }

        var mappings = _mappings;
        if (ReferenceEquals(mappings, _applied)) return;
        _applied = mappings;

        var managed = _managed;
        foreach (var gone in _rows.Keys.Where(k => !managed.Contains(k)).ToList()) _rows.Remove(gone);
        foreach (var key in managed)
        {
            var mapping = mappings.FirstOrDefault(m => m.Source == key) ?? KeyMapping.Plain(key);
            if (_passthrough) mapping = mapping with { Mode = HoldMode.Normal };

            // Rows that did not change keep their running holds.
            if (!_rows.TryGetValue(key, out var row) || row.Mapping != mapping)
                _rows[key] = (mapping, new HoldButton(mapping.Mode, mapping.DurationMs, _watcher, key.Label(), mapping.RapidMs),
                    new MacroPlayer<KeyCode>(mapping.Macro ?? [], key.Label()));
        }
    }

    private void Handle(Press press)
    {
        if (press.Repeat)
        {
            // Text fields need the repeats of a key that was only swapped for another.
            if (_rows.TryGetValue(press.Key, out var row) && row.Mapping.Mode == HoldMode.Normal && _sent.Contains(row.Mapping.Output))
                Send(row.Mapping.Output, true);
            return;
        }

        var pressed = _pressed.ToHashSet();
        if (press.Down) pressed.Add(press.Key);
        else pressed.Remove(press.Key);
        _pressed = pressed;

        // A new press without a release in between means that the release was missed.
        if (_held.Remove(press.Key)) Update(press.TimeMs);
        if (press is { Down: true, Taken: true } && _enabled) _held.Add(press.Key);
        Update(press.TimeMs);
    }

    /// <summary>Moves every hold on to the given time and sends what changed.</summary>
    private void Update(long nowMs)
    {
        var active = new HashSet<KeyCode>();
        var wanted = new HashSet<KeyCode>();
        _running = false;
        foreach (var (key, (mapping, hold, macro)) in _rows)
        {
            if (mapping.Mode == HoldMode.Macro)
            {
                if (macro.Update(_held.Contains(key), nowMs) is { } played) wanted.Add(played);
                if (macro.IsRunning) active.Add(key);
                _running |= macro.IsRunning;
                continue;
            }
            if (hold.Update(_held.Contains(key), nowMs))
            {
                active.Add(key);
                wanted.Add(mapping.Output);
            }
            _running |= hold.IsRunning;
        }

        if (!active.SetEquals(_active)) _active = active;
        Send(wanted);
    }

    private void Send(HashSet<KeyCode> wanted)
    {
        foreach (var key in _sent.Except(wanted)) Send(key, false);
        foreach (var key in wanted.Except(_sent)) Send(key, true);
        _sent = wanted;
    }

    private static void Send(KeyCode key, bool down)
    {
        int code = (int)key;
        var input = new Input
        {
            Type = INPUT_KEYBOARD,
            Scan = (ushort)(code & 0xFF),
            Flags = KEYEVENTF_SCANCODE | (code > 0xFF ? KEYEVENTF_EXTENDEDKEY : 0) | (down ? 0 : KEYEVENTF_KEYUP),
            ExtraInfo = OwnMark,
        };
        SendInput(1, [input], Marshal.SizeOf<Input>());
    }

    private static KeyCode? Decode(in KeyData data)
    {
        // Windows reports the first two with the extended prefix, although they do not have it.
        const uint RightShift = 0xA1, NumLock = 0x90, Pause = 0x13;
        if (data.VirtualKey == RightShift) return KeyCode.RightShift;
        if (data.VirtualKey == NumLock) return KeyCode.NumLock;
        if (data.VirtualKey == Pause) return null;

        var key = (KeyCode)(data.Scan | ((data.Flags & KeyIsExtended) != 0 ? 0x100u : 0));
        return key != KeyCode.None && Enum.IsDefined(key) ? key : null;
    }

    private static bool IsOwnWindowInFront()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint process);
        return process == Environment.ProcessId;
    }

    private const int WH_KEYBOARD_LL = 13;
    private const uint WM_QUIT = 0x12;
    private const uint KeyIsExtended = 0x01, KeyIsUp = 0x80;
    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_EXTENDEDKEY = 1, KEYEVENTF_KEYUP = 2, KEYEVENTF_SCANCODE = 8;

    private delegate nint HookProc(int code, nint message, ref KeyData data);

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyData
    {
        public uint VirtualKey, Scan, Flags, Time;
        public nuint ExtraInfo;
    }

    /// <summary>The keyboard form of Windows' INPUT, on 64-bit.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort VirtualKey;
        [FieldOffset(10)] public ushort Scan;
        [FieldOffset(12)] public uint Flags;
        [FieldOffset(16)] public uint Time;
        [FieldOffset(24)] public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nint W, L;
        public uint Time;
        public int X, Y;
        public uint Private;
    }

    [DllImport("user32.dll", SetLastError = true, EntryPoint = "SetWindowsHookExW")]
    private static extern nint SetWindowsHookEx(int kind, HookProc proc, nint module, uint thread);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(nint hook);

    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hook, int code, nint message, ref KeyData data);

    [DllImport("user32.dll", EntryPoint = "GetMessageW")]
    private static extern int GetMessage(out Message message, nint window, uint min, uint max);

    [DllImport("user32.dll", EntryPoint = "PeekMessageW")]
    private static extern bool PeekMessage(out Message message, nint window, uint min, uint max, uint remove);

    [DllImport("user32.dll", EntryPoint = "PostThreadMessageW")]
    private static extern bool PostThreadMessage(uint thread, uint message, nint w, nint l);

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetModuleHandleW")]
    private static extern nint GetModuleHandle(string? name);

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint ms);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint ms);
}
