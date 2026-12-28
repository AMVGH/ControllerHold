/// <summary>Turns the physical state of one button into the state to output.</summary>
sealed class HoldButton(HoldMode mode, int durationMs, BarWatcher? watcher = null, string name = "", int rapidMs = Mapping.DefaultRapidMs)
{
    // Extra time when something started rising just before the wait for a bar ran out.
    private const int UnsureMs = 500;

    // No bar takes this long, so something went wrong and the button must not stay stuck.
    private const int MaxBarMs = 5000;

    // Lets the game see the button come up before it, or another one, goes down.
    private const int ReplaceMs = 35;

    // Some shots only show their bar after most of this. Until then, a second press may just be a double tap on a
    // shot, and letting go for it would ruin the shot. It goes through afterward if there is still no bar.
    private const int UnclearMs = 1000;

    // Whoever presses again and again is jumping for rebounds, so the presses after the second wait less.
    private const int UnclearRepeatMs = 250;

    private bool _wasPressed;
    private bool _held;
    private long _startedAt;
    private long _outputAt;
    private BarRun? _run;
    private bool _pressedAgain;
    private int _unclearMs;
    private double? _pressMs;

    /// <summary>Whether a press has started and not ended, even if its output has to wait a moment.</summary>
    public bool IsRunning => _held;

    /// <summary>Call for every controller report. Returns whether to output the button as held.</summary>
    public bool Update(bool pressed, long nowMs)
    {
        // Only the moment of pressing matters, so the real hold length has no effect.
        bool justPressed = pressed && !_wasPressed;
        if (!pressed && _wasPressed) _pressMs ??= nowMs - _startedAt;
        if (_run is not null) _run.PressMs = _pressMs;
        _wasPressed = pressed;

        if (mode == HoldMode.Normal) return pressed;

        if (mode == HoldMode.Toggle)
        {
            if (!justPressed) return _held;
            if (_held) Log(nowMs);
            else Begin(nowMs);
            return _held = !_held;
        }

        if (mode == HoldMode.Rapid) return UpdateRapid(pressed, justPressed, nowMs);

        if (_held && IsOver(nowMs - _startedAt, nowMs))
        {
            _held = false;
            if (_run is null) Log(nowMs);
            _run?.Finish(nowMs);
            _run = null;
            _pressedAgain = false;
        }

        // Without a bar in sight this is no shot but, for example, a rebound, where every press is another jump.
        // Otherwise, a second press during a hold is ignored, so no press runs longer than the set time.
        if (justPressed && _held)
        {
            _run?.IgnoredPresses.Enqueue(nowMs);
            _pressedAgain = true;
        }
        if (_run is null or { IsFollowing: true }) _pressedAgain = false;
        bool startsOver = _pressedAgain && _run is { MayBeRising: false } && nowMs - _startedAt >= _unclearMs;
        if (justPressed && !_held || startsOver)
        {
            _pressedAgain = false;
            _unclearMs = _held ? UnclearRepeatMs : UnclearMs;

            // The game only sees a new press if the button comes up first.
            bool comesUp = _held;
            if (_run is not null) _run.IsReplaced = true;

            _held = true;
            Begin(nowMs);
            if (mode == HoldMode.Variable) _run = watcher?.Start(nowMs, MaxBarMs, name);
            _outputAt = comesUp || _run is { Replaces: true } ? nowMs + ReplaceMs : nowMs;
        }

        return _held && nowMs >= _outputAt;
    }

    private void Begin(long nowMs)
    {
        _startedAt = nowMs;
        _pressMs = null;
    }

    /// <summary>Half of each round down, half of it up. A press that has begun always gets its full length.</summary>
    private bool UpdateRapid(bool pressed, bool justPressed, long nowMs)
    {
        if (justPressed && !_held)
        {
            _held = true;
            Begin(nowMs);
        }
        if (!_held) return false;

        bool isDown = (nowMs - _startedAt) % rapidMs < rapidMs / 2;
        if (!pressed && !isDown)
        {
            _held = false;
            Log(nowMs);
        }
        return isDown;
    }

    /// <summary>Notes a hold that no bar was watched for. The watcher notes the others.</summary>
    private void Log(long nowMs) => SessionLog.Add(new LogEntry(
        DateTime.Now, name, mode, _pressMs, nowMs - _startedAt, mode == HoldMode.Variable ? LogResult.NoBar : LogResult.None));

    private bool IsOver(long heldMs, long nowMs)
    {
        // Letting go later would end the shot that the other button has started.
        if (_run is { IsReplaced: true }) return true;
        if (_run is null) return heldMs >= (mode == HoldMode.Variable ? Bar.DefaultNoBarMs : durationMs);
        if (_run.ReleaseAt is { } releaseAt) return nowMs >= releaseAt || heldMs >= MaxBarMs;
        return heldMs >= _run.Bar.NoBarMs + (_run.MayBeRising ? UnsureMs : 0);
    }
}
