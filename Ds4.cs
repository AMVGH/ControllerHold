using HidSharp;

[Flags]
enum Ds4Button
{
    None = 0,

    // These follow the bit order of the controller's own button bytes.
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

readonly record struct Ds4State(
    byte LeftX, byte LeftY, byte RightX, byte RightY,
    byte L2, byte R2, Ds4Button Buttons)
{
    public static readonly Ds4State Neutral = new(128, 128, 128, 128, 0, 0, Ds4Button.None);
}

static class Ds4
{
    private const int SonyVendorId = 0x054C;
    private static readonly int[] ProductIds = [0x05C4, 0x09CC, 0x0BA0];

    // Hat values run clockwise from up; 8 means nothing is pressed.
    private static readonly Ds4Button[] Hat =
    [
        Ds4Button.Up, Ds4Button.Up | Ds4Button.Right,
        Ds4Button.Right, Ds4Button.Right | Ds4Button.Down,
        Ds4Button.Down, Ds4Button.Down | Ds4Button.Left,
        Ds4Button.Left, Ds4Button.Left | Ds4Button.Up,
    ];

    public static HidStream? TryOpen()
    {
        foreach (var device in DeviceList.Local.GetHidDevices(SonyVendorId))
        {
            if (ProductIds.Contains(device.ProductID) && device.TryOpen(out var stream))
            {
                // Short timeout so a hold still ends on time if reports pause.
                stream.ReadTimeout = 50;
                return stream;
            }
        }

        return null;
    }

    public static bool TryParse(ReadOnlySpan<byte> report, out Ds4State state)
    {
        state = Ds4State.Neutral;
        if (report.Length < 10) return false;

        // 0x01 is USB or basic Bluetooth. 0x11 is full Bluetooth, with 2 extra header bytes.
        int start = report[0] switch { 0x01 => 1, 0x11 => 3, _ => -1 };
        if (start < 0 || report.Length < start + 9) return false;

        var d = report[start..];
        int bits = (d[4] >> 4) | (d[5] << 4) | ((d[6] & 1) << 12);
        int hat = d[4] & 0x0F;
        var buttons = (Ds4Button)bits | (hat < Hat.Length ? Hat[hat] : Ds4Button.None);
        if ((d[6] & 2) != 0) buttons |= Ds4Button.Touchpad;

        state = new Ds4State(d[0], d[1], d[2], d[3], d[7], d[8], buttons);
        return true;
    }
}
