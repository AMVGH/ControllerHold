enum XboxButton
{
    None, A, B, X, Y, LB, RB, LT, RT, LS, RS, Back, Start, Guide, Up, Down, Left, Right,
}

/// <summary>What one PS4 button does.</summary>
sealed record Mapping(Ds4Button Source, XboxButton Output, HoldMode Mode, int DurationMs)
{
    public const int MinDurationMs = 10;
    public const int MaxDurationMs = 600_000;

    public static IReadOnlyList<Mapping> Defaults { get; } =
    [
        new(Ds4Button.Cross, XboxButton.A, HoldMode.Fixed, 1000),
        Plain(Ds4Button.Circle, XboxButton.B),
        Plain(Ds4Button.Square, XboxButton.X),
        Plain(Ds4Button.Triangle, XboxButton.Y),
        Plain(Ds4Button.L1, XboxButton.LB),
        Plain(Ds4Button.R1, XboxButton.RB),
        Plain(Ds4Button.L2, XboxButton.LT),
        Plain(Ds4Button.R2, XboxButton.RT),
        Plain(Ds4Button.L3, XboxButton.LS),
        Plain(Ds4Button.R3, XboxButton.RS),
        Plain(Ds4Button.Share, XboxButton.Back),
        Plain(Ds4Button.Touchpad, XboxButton.Back),
        Plain(Ds4Button.Options, XboxButton.Start),
        Plain(Ds4Button.PS, XboxButton.Guide),
        Plain(Ds4Button.Up, XboxButton.Up),
        Plain(Ds4Button.Down, XboxButton.Down),
        Plain(Ds4Button.Left, XboxButton.Left),
        Plain(Ds4Button.Right, XboxButton.Right),
    ];

    private static Mapping Plain(Ds4Button source, XboxButton output) =>
        new(source, output, HoldMode.Normal, 1000);
}
