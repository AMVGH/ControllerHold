enum XboxButton
{
    None, A, B, X, Y, LB, RB, LT, RT, LS, RS, Back, Start, Guide, Up, Down, Left, Right,
}

/// <summary>What one button on the real controller does.</summary>
/// <param name="DurationMs">How long a Fixed press lasts.</param>
/// <param name="RapidMs">The time from one Rapid press to the next.</param>
sealed record Mapping(
    PadButton Source, XboxButton Output, HoldMode Mode, int DurationMs, int RapidMs = Mapping.DefaultRapidMs, IReadOnlyList<MacroStep<XboxButton>>? Macro = null)
{
    public const int DefaultRapidMs = 100;
    public const int MinRapidMs = 40;
    public const int MaxRapidMs = 5000;

    public const int DefaultDurationMs = 1000;
    public const int MinDurationMs = 10;
    public const int MaxDurationMs = 600_000;

    public static IReadOnlyList<Mapping> Defaults { get; } =
    [
        Plain(PadButton.Cross, XboxButton.A),
        Plain(PadButton.Circle, XboxButton.B),
        Plain(PadButton.Square, XboxButton.X),
        Plain(PadButton.Triangle, XboxButton.Y),
        Plain(PadButton.L1, XboxButton.LB),
        Plain(PadButton.R1, XboxButton.RB),
        Plain(PadButton.L2, XboxButton.LT),
        Plain(PadButton.R2, XboxButton.RT),
        Plain(PadButton.L3, XboxButton.LS),
        Plain(PadButton.R3, XboxButton.RS),
        Plain(PadButton.Share, XboxButton.Back),
        Plain(PadButton.Touchpad, XboxButton.Back),
        Plain(PadButton.Options, XboxButton.Start),
        Plain(PadButton.PS, XboxButton.Guide),
        Plain(PadButton.Up, XboxButton.Up),
        Plain(PadButton.Down, XboxButton.Down),
        Plain(PadButton.Left, XboxButton.Left),
        Plain(PadButton.Right, XboxButton.Right),
    ];

    private static Mapping Plain(PadButton source, XboxButton output) =>
        new(source, output, HoldMode.Normal, DefaultDurationMs);
}
