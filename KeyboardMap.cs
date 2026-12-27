using System.Runtime.InteropServices;
using System.Windows;

/// <summary>Where each key is on the keyboard picture, and what is printed on it.</summary>
static class KeyboardMap
{
    public const double Width = 1000;
    public const double Height = 323;
    public static readonly Rect Board = new(16, 14, Width - 32, Height - 36);

    private const double Padding = 15;
    private const double Gap = 4;
    private const int UnitedStates = 0x0409;

    // The width of a normal key: the board is 15 keys, a gap, 3 keys, a gap and 4 keys wide.
    private static readonly double Unit = (Board.Width - 2 * Padding + Gap) / 22.5;

    /// <summary>All keys, for the keyboard layout that Windows is set to.</summary>
    public static IReadOnlyList<(KeyCode Key, Rect Place)> Keys()
    {
        var keys = new List<(KeyCode, Rect)>();
        void Add(KeyCode key, double x, double y, double width = 1, double height = 1) => keys.Add((key, new Rect(
            Board.X + Padding + x * Unit, Board.Y + Padding + y * Unit, width * Unit - Gap, height * Unit - Gap)));
        void Row(double x, double y, params KeyCode[] row)
        {
            foreach (var key in row) Add(key, x++, y);
        }
        KeyCode[] From(KeyCode first, int count) => Enumerable.Range((int)first, count).Select(k => (KeyCode)k).ToArray();

        Add(KeyCode.Escape, 0, 0);
        Row(2, 0, From(KeyCode.F1, 4));
        Row(6.5, 0, From(KeyCode.F5, 4));
        Row(11, 0, KeyCode.F9, KeyCode.F10, KeyCode.F11, KeyCode.F12);
        Add(KeyCode.ScrollLock, 16.25, 0);

        double y = 1.35;
        Add(KeyCode.Backquote, 0, y);
        Row(1, y, From(KeyCode.D1, 12));
        Add(KeyCode.Backspace, 13, y, 2);
        Row(15.25, y, KeyCode.Insert, KeyCode.Home, KeyCode.PageUp);
        Row(18.5, y, KeyCode.NumLock, KeyCode.NumDivide, KeyCode.NumMultiply, KeyCode.NumMinus);

        y++;
        Add(KeyCode.Tab, 0, y, 1.5);
        Row(1.5, y, From(KeyCode.Q, 12));
        Add(KeyCode.Backslash, 13.5, y, 1.5);
        Row(15.25, y, KeyCode.Delete, KeyCode.End, KeyCode.PageDown);
        Row(18.5, y, KeyCode.Num7, KeyCode.Num8, KeyCode.Num9);
        Add(KeyCode.NumPlus, 21.5, y, 1, 2);

        y++;
        Add(KeyCode.CapsLock, 0, y, 1.75);
        Row(1.75, y, From(KeyCode.A, 11));
        Add(KeyCode.Enter, 12.75, y, 2.25);
        Row(18.5, y, KeyCode.Num4, KeyCode.Num5, KeyCode.Num6);

        y++;
        bool hasExtra = LanguageOf(GetKeyboardLayout(0)) != UnitedStates;
        Add(KeyCode.LeftShift, 0, y, hasExtra ? 1.25 : 2.25);
        if (hasExtra) Add(KeyCode.Extra, 1.25, y);
        Row(2.25, y, From(KeyCode.Z, 10));
        Add(KeyCode.RightShift, 12.25, y, 2.75);
        Add(KeyCode.Up, 16.25, y);
        Row(18.5, y, KeyCode.Num1, KeyCode.Num2, KeyCode.Num3);
        Add(KeyCode.NumEnter, 21.5, y, 1, 2);

        y++;
        Add(KeyCode.LeftCtrl, 0, y, 1.25);
        Add(KeyCode.LeftWin, 1.25, y, 1.25);
        Add(KeyCode.LeftAlt, 2.5, y, 1.25);
        Add(KeyCode.Space, 3.75, y, 6.25);
        Add(KeyCode.RightAlt, 10, y, 1.25);
        Add(KeyCode.RightWin, 11.25, y, 1.25);
        Add(KeyCode.Menu, 12.5, y, 1.25);
        Add(KeyCode.RightCtrl, 13.75, y, 1.25);
        Row(15.25, y, KeyCode.Left, KeyCode.Down, KeyCode.Right);
        Add(KeyCode.Num0, 18.5, y, 2);
        Add(KeyCode.NumPeriod, 20.5, y);
        return keys;
    }

    /// <summary>What is printed on the key, short enough to fit.</summary>
    public static string Cap(KeyCode key) => key switch
    {
        KeyCode.Escape => "Esc",
        KeyCode.Backspace => "Backspace",
        KeyCode.CapsLock => "Caps",
        KeyCode.LeftShift or KeyCode.RightShift => "Shift",
        KeyCode.LeftCtrl or KeyCode.RightCtrl => "Ctrl",
        KeyCode.LeftAlt or KeyCode.RightAlt => "Alt",
        KeyCode.LeftWin or KeyCode.RightWin => "Win",
        KeyCode.Menu => "Menu",
        KeyCode.Up => "\u2191",
        KeyCode.Down => "\u2193",
        KeyCode.Left => "\u2190",
        KeyCode.Right => "\u2192",
        KeyCode.Insert => "Ins",
        KeyCode.Delete => "Del",
        KeyCode.PageUp => "PgUp",
        KeyCode.PageDown => "PgDn",
        KeyCode.ScrollLock => "ScrLk",
        KeyCode.NumLock => "Num",
        KeyCode.NumDivide => "/",
        KeyCode.NumMultiply => "*",
        KeyCode.NumMinus => "\u2212",
        KeyCode.NumPlus => "+",
        KeyCode.NumPeriod => ".",
        KeyCode.NumEnter => "Ent",
        >= KeyCode.Num7 and <= KeyCode.Num0 => key.ToString()[3..],
        _ => Printed(key) ?? key.ToString(),
    };

    /// <summary>The name of the key in a sentence, which also tells apart keys with the same print.</summary>
    public static string Label(this KeyCode key) => key switch
    {
        KeyCode.LeftShift or KeyCode.LeftCtrl or KeyCode.LeftAlt or KeyCode.LeftWin => "Left " + Cap(key),
        KeyCode.RightShift or KeyCode.RightCtrl or KeyCode.RightAlt or KeyCode.RightWin => "Right " + Cap(key),
        KeyCode.Up or KeyCode.Down or KeyCode.Left or KeyCode.Right => key + " arrow",
        KeyCode.NumLock => "Num Lock",
        KeyCode.ScrollLock => "Scroll Lock",
        KeyCode.CapsLock => "Caps Lock",
        KeyCode.PageUp => "Page Up",
        KeyCode.PageDown => "Page Down",
        KeyCode.Insert or KeyCode.Delete => key.ToString(),
        KeyCode.NumEnter => "Numpad Enter",
        KeyCode.NumDivide or KeyCode.NumMultiply or KeyCode.NumMinus or KeyCode.NumPlus or KeyCode.NumPeriod
            or (>= KeyCode.Num7 and <= KeyCode.Num0) => "Numpad " + Cap(key),
        _ => Cap(key),
    };

    /// <summary>The character the key types in the current layout, so that other layouts show their own.</summary>
    private static string? Printed(KeyCode key)
    {
        bool types = key is (>= KeyCode.D1 and <= KeyCode.Equals) or (>= KeyCode.Q and <= KeyCode.RightBracket)
            or (>= KeyCode.A and <= KeyCode.Backquote) or (>= KeyCode.Backslash and <= KeyCode.Slash) or KeyCode.Extra;
        if (!types) return null;

        nint layout = GetKeyboardLayout(0);
        uint typed = MapVirtualKeyEx(MapVirtualKeyEx((uint)key, ScanToKey, layout), KeyToCharacter, layout) & 0xFFFF;
        return typed > ' ' ? char.ToUpper((char)typed).ToString() : null;
    }

    private static int LanguageOf(nint layout) => (int)(layout & 0xFFFF);

    private const uint ScanToKey = 3, KeyToCharacter = 2;

    [DllImport("user32.dll")]
    private static extern nint GetKeyboardLayout(uint thread);

    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyExW")]
    private static extern uint MapVirtualKeyEx(uint code, uint kind, nint layout);
}
