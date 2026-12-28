/// <summary>One part of a macro: a button or key that goes down, comes up, and is followed by a pause.</summary>
sealed record MacroStep<T>(T Output, int HoldMs, int PauseMs) where T : struct, Enum
{
    public const int DefaultHoldMs = 50;
    public const int DefaultPauseMs = 50;
    public const int MinHoldMs = 10;
    public const int MaxMs = 60_000;
    public const int MaxSteps = 50;

    public static bool IsValid(IReadOnlyList<MacroStep<T>?>? steps) =>
        steps is null || steps.Count <= MaxSteps && steps.All(s => s is not null && Enum.IsDefined(s.Output) && !s.Output.Equals(default(T))
            && s.HoldMs is >= MinHoldMs and <= MaxMs && s.PauseMs is >= 0 and <= MaxMs);
}

/// <summary>Plays a macro once for every press. Presses while it plays do nothing.</summary>
sealed class MacroPlayer<T>(IReadOnlyList<MacroStep<T>> steps, string name) where T : struct, Enum
{
    private bool _wasPressed;
    private long? _startedAt;

    public bool IsRunning => _startedAt is not null;

    /// <summary>Call often. Returns what to output as held, or null for nothing.</summary>
    public T? Update(bool pressed, long nowMs)
    {
        if (pressed && !_wasPressed) _startedAt ??= nowMs;
        _wasPressed = pressed;
        if (_startedAt is not { } startedAt) return null;

        long left = nowMs - startedAt;
        foreach (var step in steps)
        {
            if (left < step.HoldMs) return step.Output;
            left -= step.HoldMs;
            if (left < step.PauseMs) return null;
            left -= step.PauseMs;
        }

        _startedAt = null;
        SessionLog.Add(new LogEntry(DateTime.Now, name, HoldMode.Macro, null, nowMs - startedAt, LogResult.None));
        return null;
    }
}