enum HoldMode
{
    /// <summary>The output follows the real button.</summary>
    Normal,

    /// <summary>Every press lasts exactly the configured time.</summary>
    Fixed,

    /// <summary>One press holds the button, the next press releases it.</summary>
    Toggle,

    /// <summary>Every press lasts until the bar on screen is full, or the time set for the bar if none shows up.</summary>
    Variable,
}

/// <summary>Turns the physical state of one button into the state to output.</summary>
sealed class HoldButton(HoldMode mode, int durationMs, BarWatcher? watcher = null, string name = "")
{
    // Extra time when something started rising just before the wait for a bar ran out.
    private const int UnsureMs = 500;

    // No bar takes this long, so something went wrong and the button must not stay stuck.
    private const int MaxBarMs = 5000;

    // From then on, pressing the same button again starts over if there is still no bar.
    private const int RestartMs = 1000;

    // Lets the game see the other button come up before this one goes down.
    private const int ReplaceMs = 35;

    private bool _wasPressed;
    private bool _held;
    private long _startedAt;
    private long _outputAt;
    private BarRun? _run;

    /// <summary>Whether a press has started and not ended, even if its output has to wait a moment.</summary>
    public bool IsRunning => _held;

    /// <summary>Call for every controller report. Returns whether to output the button as held.</summary>
    public bool Update(bool pressed, long nowMs)
    {
        // Only the moment of pressing matters, so the real hold length has no effect.
        bool justPressed = pressed && !_wasPressed;
        _wasPressed = pressed;

        if (mode == HoldMode.Normal) return pressed;

        if (mode == HoldMode.Toggle)
        {
            if (justPressed) _held = !_held;
            return _held;
        }

        if (_held && IsOver(nowMs - _startedAt, nowMs))
        {
            _held = false;
            _run?.Finish(nowMs);
            _run = null;
        }

        // Otherwise, a second press during a hold is ignored, so no press runs longer than the set time.
        bool startsOver = _run is { ReleaseAt: null } && nowMs - _startedAt >= RestartMs;
        if (justPressed && (!_held || startsOver))
        {
            _held = true;
            _startedAt = nowMs;
            if (mode == HoldMode.Variable) _run = watcher?.Start(nowMs, MaxBarMs, name);
            _outputAt = _run is { Replaces: true } ? nowMs + ReplaceMs : nowMs;
        }

        return _held && nowMs >= _outputAt;
    }

    private bool IsOver(long heldMs, long nowMs)
    {
        // Letting go later would end the shot that the other button has started.
        if (_run is { IsReplaced: true }) return true;
        if (_run is null) return heldMs >= (mode == HoldMode.Variable ? Bar.DefaultNoBarMs : durationMs);
        if (_run.ReleaseAt is { } releaseAt) return nowMs >= releaseAt || heldMs >= MaxBarMs;
        return heldMs >= _run.Bar.NoBarMs + (_run.MayBeRising ? UnsureMs : 0);
    }
}
