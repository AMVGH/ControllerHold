using System.IO;
using HidSharp;

/// <summary>Reads a PS4 or PS5 controller.</summary>
sealed class SonyPad : IRealPad, IDisposable
{
    private const int SonyVendorId = 0x054C;
    private const int RetryMs = 1000;

    // Short, so holds still end on time and other controllers are still read if reports pause.
    private const int ReadTimeoutMs = 10;

    // Reports of a PS5 controller are this long over USB, and longer over Bluetooth.
    private const int Ps5UsbLength = 64;

    private static readonly int[] Ps4Ids = [0x05C4, 0x09CC, 0x0BA0];
    private static readonly int[] Ps5Ids = [0x0CE6, 0x0DF2];

    // Hat values run clockwise from up; 8 means nothing is pressed.
    public static readonly PadButton[] Hat =
    [
        PadButton.Up, PadButton.Up | PadButton.Right,
        PadButton.Right, PadButton.Right | PadButton.Down,
        PadButton.Down, PadButton.Down | PadButton.Left,
        PadButton.Left, PadButton.Left | PadButton.Up,
    ];

    private HidStream? _stream;
    private byte[] _buffer = [];
    private long _nextTry;

    public PadKind Kind { get; private set; } = PadKind.PS4;

    public bool Connected => _stream is not null;

    public PadState State { get; private set; } = PadState.Neutral;

    public string? HidPath => _stream?.Device.DevicePath;

    public static bool IsKnown(int vendor, int product) =>
        vendor == SonyVendorId && (Ps4Ids.Contains(product) || Ps5Ids.Contains(product));

    /// <summary>Waits briefly for the next report. Returns at once if there is no controller.</summary>
    public void Poll(long nowMs)
    {
        if (_stream is null)
        {
            if (nowMs < _nextTry) return;
            _nextTry = nowMs + RetryMs;
            _stream = TryOpen();
            if (_stream is null) return;
            _buffer = new byte[_stream.Device.GetMaxInputReportLength()];
            Kind = Ps5Ids.Contains(_stream.Device.ProductID) ? PadKind.PS5 : PadKind.PS4;
        }

        try
        {
            int length = _stream.Read(_buffer);
            if (TryParse(_buffer.AsSpan(0, length), Kind, out var latest)) State = latest;
        }
        catch (TimeoutException)
        {
            // No new report: the last state still stands.
        }
        catch (IOException)
        {
            Dispose();
        }
    }

    public void Dispose()
    {
        _stream?.Dispose();
        _stream = null;
        State = PadState.Neutral;
    }

    private static HidStream? TryOpen()
    {
        foreach (var device in DeviceList.Local.GetHidDevices(SonyVendorId))
        {
            if (IsKnown(device.VendorID, device.ProductID) && device.TryOpen(out var stream))
            {
                stream.ReadTimeout = ReadTimeoutMs;
                return stream;
            }
        }

        return null;
    }

    public static bool TryParse(ReadOnlySpan<byte> report, PadKind kind, out PadState state)
    {
        state = PadState.Neutral;
        if (report.Length < 10) return false;

        // The sticks come first, then the buttons and triggers in an order that depends on the kind.
        // Basic Bluetooth reports of both kinds look like those of a PS4 controller on USB.
        var (start, buttonsAt, triggersAt) = (report[0], kind == PadKind.PS5) switch
        {
            (0x01, true) when report.Length == Ps5UsbLength => (1, 7, 4),
            (0x01, _) => (1, 4, 7),
            (0x11, false) => (3, 4, 7),
            (0x31, true) => (2, 7, 4),
            _ => (-1, 0, 0),
        };
        if (start < 0 || report.Length < start + Math.Max(buttonsAt + 3, triggersAt + 2)) return false;

        var d = report[start..];
        var b = d[buttonsAt..];
        int bits = (b[0] >> 4) | (b[1] << 4) | ((b[2] & 1) << 12);
        int hat = b[0] & 0x0F;
        var buttons = (PadButton)bits | (hat < Hat.Length ? Hat[hat] : PadButton.None);
        if ((b[2] & 2) != 0) buttons |= PadButton.Touchpad;

        // Sony counts down the Y axis; Xbox counts up.
        state = new PadState(
            Axis(d[0]), Axis((byte)(255 - d[1])), Axis(d[2]), Axis((byte)(255 - d[3])),
            d[triggersAt], d[triggersAt + 1], buttons);
        return true;
    }

    private static short Axis(byte value) => (short)(value * 257 - 32768);
}
