/// <summary>Which kind of real controller is in use.</summary>
enum PadKind { None, PS4, PS5, Xbox, Standard }

/// <summary>
/// The buttons of a real controller, by their PS4 names. An Xbox button uses the name of
/// the PS4 button in the same place, so one set of mappings serves both.
/// </summary>
[Flags]
enum PadButton
{
    None = 0,

    // These follow the bit order of the PS4 controller's own button bytes.
    Square = 1 << 0,
    Cross = 1 << 1,
    Circle = 1 << 2,
    Triangle = 1 << 3,
    L1 = 1 << 4,
    R1 = 1 << 5,
    L2 = 1 << 6,
    R2 = 1 << 7,
    Share = 1 << 8,
    Options = 1 << 9,
    L3 = 1 << 10,
    R3 = 1 << 11,
    PS = 1 << 12,

    Up = 1 << 13,
    Right = 1 << 14,
    Down = 1 << 15,
    Left = 1 << 16,

    Touchpad = 1 << 17,
}

/// <summary>One reading of a real controller. Sticks use the Xbox range, with up positive.</summary>
readonly record struct PadState(
    short LeftX, short LeftY, short RightX, short RightY,
    byte L2, byte R2, PadButton Buttons)
{
    public static readonly PadState Neutral = default;
}

/// <summary>A real controller, however it is read.</summary>
interface IRealPad
{
    PadKind Kind { get; }

    bool Connected { get; }

    /// <summary>The latest reading, or neutral while disconnected.</summary>
    PadState State { get; }

    /// <summary>The device path, if this controller is read as a plain HID device.</summary>
    string? HidPath => null;
}

static class PadNames
{
    /// <summary>The name printed on the given controller.</summary>
    public static string Label(this PadButton button, PadKind kind) => kind switch
    {
        PadKind.Xbox => XboxLabel(button),
        PadKind.PS5 when button == PadButton.Share => "Create",
        PadKind.Standard => StandardLabel(button),
        _ => button.ToString(),
    };

    /// <summary>The name of a kind of controller, as shown to the user.</summary>
    public static string Label(this PadKind kind) => kind == PadKind.Standard ? "Standard" : kind.ToString();

    // The makers of these controllers print different names on them, so go by position.
    private static string StandardLabel(PadButton button) => button switch
    {
        PadButton.Cross => "Bottom button",
        PadButton.Circle => "Right button",
        PadButton.Square => "Left button",
        PadButton.Triangle => "Top button",
        PadButton.Share => "Select",
        PadButton.Options => "Start",
        PadButton.PS => "Home",
        _ => button.ToString(),
    };

    private static string XboxLabel(PadButton button) => button switch
    {
        PadButton.Cross => "A",
        PadButton.Circle => "B",
        PadButton.Square => "X",
        PadButton.Triangle => "Y",
        PadButton.L1 => "LB",
        PadButton.R1 => "RB",
        PadButton.L2 => "LT",
        PadButton.R2 => "RT",
        PadButton.L3 => "LS",
        PadButton.R3 => "RS",
        PadButton.Share => "View",
        PadButton.Options => "Menu",
        PadButton.PS => "Guide",
        _ => button.ToString(),
    };
}
