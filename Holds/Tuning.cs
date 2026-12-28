/// <summary>How a stick reacts. All percentages are of its full way.</summary>
/// <param name="DeadPercent">Up to here, the stick counts as let go.</param>
/// <param name="FullPercent">From here on, it counts as pushed all the way.</param>
/// <param name="Curve">1 is even. Above that, small moves do less; below it, they do more.</param>
sealed record StickTuning(int DeadPercent = 0, int FullPercent = 100, double Curve = 1)
{
    public const int MaxDeadPercent = 50;
    public const int MinFullPercent = 60;
    public const double MinCurve = 0.5;
    public const double MaxCurve = 3;

    public bool IsPlain => DeadPercent == 0 && FullPercent == 100 && Curve == 1;

    public bool IsValid => DeadPercent is >= 0 and <= MaxDeadPercent && FullPercent is >= MinFullPercent and <= 100 && Curve is >= MinCurve and <= MaxCurve;

    public (short X, short Y) Apply(short x, short y)
    {
        if (IsPlain) return (x, y);

        // The distance from the middle decides, so the direction never changes.
        double way = Math.Sqrt((double)x * x + (double)y * y) / short.MaxValue;
        double usable = (way * 100 - DeadPercent) / (FullPercent - DeadPercent);
        if (usable <= 0) return (0, 0);

        // Many sticks reach past the circle in the corners. That stays, because games may expect it.
        double wanted = Math.Pow(Math.Min(usable, 1), Curve) * Math.Max(way, 1);
        return (Scale(x, wanted / way), Scale(y, wanted / way));
    }

    private static short Scale(short value, double by) => (short)Math.Clamp(Math.Round(value * by), -short.MaxValue, short.MaxValue);
}

/// <summary>How far a trigger has to be pulled before it starts, and until it counts as pulled all the way.</summary>
sealed record TriggerTuning(int DeadPercent = 0, int FullPercent = 100)
{
    public const int MaxDeadPercent = 50;
    public const int MinFullPercent = 60;

    public bool IsValid => DeadPercent is >= 0 and <= MaxDeadPercent && FullPercent is >= MinFullPercent and <= 100;

    public byte Apply(byte pull)
    {
        double usable = (pull * 100.0 / byte.MaxValue - DeadPercent) / (FullPercent - DeadPercent);
        return (byte)Math.Round(Math.Clamp(usable, 0, 1) * byte.MaxValue);
    }
}

/// <summary>The tuning of a whole controller.</summary>
sealed record PadTuning(StickTuning LeftStick, StickTuning RightStick, TriggerTuning LeftTrigger, TriggerTuning RightTrigger)
{
    public static readonly PadTuning Plain = new(new(), new(), new(), new());

    public bool IsValid => LeftStick is { IsValid: true } && RightStick is { IsValid: true } && LeftTrigger is { IsValid: true } && RightTrigger is { IsValid: true };

    /// <summary>Tunes the sticks and triggers and leaves the buttons alone.</summary>
    public PadState Apply(PadState s)
    {
        var (leftX, leftY) = LeftStick.Apply(s.LeftX, s.LeftY);
        var (rightX, rightY) = RightStick.Apply(s.RightX, s.RightY);
        return new PadState(leftX, leftY, rightX, rightY, LeftTrigger.Apply(s.L2), RightTrigger.Apply(s.R2), s.Buttons);
    }
}