using System.IO;
using HidSharp;

/// <summary>Reads a PS4 controller.</summary>
sealed class Ds4 : IRealPad, IDisposable
{
    private const int SonyVendorId = 0x054C;
    private const int RetryMs = 1000;

    // Short, so holds still end on time and the Xbox controller is still read if reports pause.
    private const int ReadTimeoutMs = 10;

    private static readonly int[] ProductIds = [0x05C4, 0x09CC, 0x0BA0];

    // Hat values run clockwise from up; 8 means nothing is pressed.
    private static readonly PadButton[] Hat =
    [
        PadButton.Up, PadButton.Up | PadButton.Right,
        PadButton.Right, PadButton.Right | PadButton.Down,
        PadButton.Down, PadButton.Down | PadButton.Left,
        PadButton.Left, PadButton.Left | PadButton.Up,
    ];

    private HidStream? _stream;
    private byte[] _buffer = [];
    private long _nextTry;

    public bool Connected => _stream is not null;

    public PadState State { get; private set; } = PadState.Neutral;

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
        }

        try
        {
            int length = _stream.Read(_buffer);
            if (TryParse(_buffer.AsSpan(0, length), out var latest)) State = latest;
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
            if (ProductIds.Contains(device.ProductID) && device.TryOpen(out var stream))
            {
                stream.ReadTimeout = ReadTimeoutMs;
                return stream;
            }
        }

        return null;
    }

    public static bool TryParse(ReadOnlySpan<byte> report, out PadState state)
    {
        state = PadState.Neutral;
        if (report.Length < 10) return false;

        // 0x01 is USB or basic Bluetooth. 0x11 is full Bluetooth, with 2 extra header bytes.
        int start = report[0] switch { 0x01 => 1, 0x11 => 3, _ => -1 };
        if (start < 0 || report.Length < start + 9) return false;

        var d = report[start..];
        int bits = (d[4] >> 4) | (d[5] << 4) | ((d[6] & 1) << 12);
        int hat = d[4] & 0x0F;
        var buttons = (PadButton)bits | (hat < Hat.Length ? Hat[hat] : PadButton.None);
        if ((d[6] & 2) != 0) buttons |= PadButton.Touchpad;

        // The PS4 controller counts down the Y axis; Xbox counts up.
        state = new PadState(
            Axis(d[0]), Axis((byte)(255 - d[1])), Axis(d[2]), Axis((byte)(255 - d[3])),
            d[7], d[8], buttons);
        return true;
    }

    private static short Axis(byte value) => (short)(value * 257 - 32768);
}
