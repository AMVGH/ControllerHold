enum HoldMode
{
    /// <summary>The output follows the real button.</summary>
    Normal,

    /// <summary>Every press lasts exactly the configured time.</summary>
    Fixed,

    /// <summary>One press holds the button, the next press releases it.</summary>
    Toggle,
}

/// <summary>Turns the physical state of one button into the state to output.</summary>
sealed class HoldButton(HoldMode mode, long durationMs)
{
    private bool _wasPressed;
    private bool _held;
    private long _startedAt;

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

        if (_held && nowMs - _startedAt >= durationMs) _held = false;

        // A second press during a hold is ignored, so no press runs longer than the set time.
        if (justPressed && !_held)
        {
            _held = true;
            _startedAt = nowMs;
        }

        return _held;
    }
}
