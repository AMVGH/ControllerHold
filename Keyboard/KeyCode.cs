/// <summary>
/// The keys of a keyboard by position, named after the US layout. The value is the key's scan
/// code, plus 0x100 for keys that send the extended prefix.
/// </summary>
enum KeyCode
{
    None = 0,

    Escape = 0x01,
    D1 = 0x02, D2, D3, D4, D5, D6, D7, D8, D9, D0,
    Minus = 0x0C,
    Equals = 0x0D,
    Backspace = 0x0E,
    Tab = 0x0F,
    Q = 0x10, W, E, R, T, Y, U, I, O, P,
    LeftBracket = 0x1A,
    RightBracket = 0x1B,
    Enter = 0x1C,
    LeftCtrl = 0x1D,
    A = 0x1E, S, D, F, G, H, J, K, L,
    Semicolon = 0x27,
    Quote = 0x28,
    Backquote = 0x29,
    LeftShift = 0x2A,
    Backslash = 0x2B,
    Z = 0x2C, X, C, V, B, N, M,
    Comma = 0x33,
    Period = 0x34,
    Slash = 0x35,
    RightShift = 0x36,
    NumMultiply = 0x37,
    LeftAlt = 0x38,
    Space = 0x39,
    CapsLock = 0x3A,
    F1 = 0x3B, F2, F3, F4, F5, F6, F7, F8, F9, F10,
    NumLock = 0x45,
    ScrollLock = 0x46,
    Num7 = 0x47,
    Num8 = 0x48,
    Num9 = 0x49,
    NumMinus = 0x4A,
    Num4 = 0x4B,
    Num5 = 0x4C,
    Num6 = 0x4D,
    NumPlus = 0x4E,
    Num1 = 0x4F,
    Num2 = 0x50,
    Num3 = 0x51,
    Num0 = 0x52,
    NumPeriod = 0x53,

    /// <summary>The extra key next to the left Shift on most keyboards outside the US.</summary>
    Extra = 0x56,

    F11 = 0x57,
    F12 = 0x58,
    F13 = 0x64, F14, F15, F16, F17, F18, F19, F20, F21, F22, F23,
    F24 = 0x76,

    NumEnter = 0x11C,
    RightCtrl = 0x11D,
    NumDivide = 0x135,
    RightAlt = 0x138,
    Home = 0x147,
    Up = 0x148,
    PageUp = 0x149,
    Left = 0x14B,
    Right = 0x14D,
    End = 0x14F,
    Down = 0x150,
    PageDown = 0x151,
    Insert = 0x152,
    Delete = 0x153,
    LeftWin = 0x15B,
    RightWin = 0x15C,
    Menu = 0x15D,
}

/// <summary>What one key does. The output is always another key, or the same one.</summary>
sealed record KeyMapping(
    KeyCode Source, KeyCode Output, HoldMode Mode, int DurationMs, int RapidMs = Mapping.DefaultRapidMs, IReadOnlyList<MacroStep<KeyCode>>? Macro = null)
{
    public static KeyMapping Plain(KeyCode key) => new(key, key, HoldMode.Normal, Mapping.DefaultDurationMs);

    /// <summary>Whether the key does what it would without this program.</summary>
    public bool IsPlain => Mode == HoldMode.Normal && Output == Source;
}
