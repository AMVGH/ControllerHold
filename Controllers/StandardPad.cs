using System.IO;
using HidSharp;
using HidSharp.Reports;
using HidSharp.Reports.Input;

/// <summary>
/// Reads any other USB or Bluetooth gamepad. These do not say which button is which, so this uses
/// the order most of them share. One counts as connected from its first button press, because some
/// keyboards and mice also present themselves as a gamepad.
/// </summary>
sealed class StandardPad : IRealPad, IDisposable
{
    private const int RetryMs = 1000;
    private const int ReadTimeoutMs = 250;
    private const int MinButtons = 8;
    private const byte TriggerThreshold = 30;

    private static readonly PadButton[] CommonOrder =
    [
        PadButton.Square, PadButton.Cross, PadButton.Circle, PadButton.Triangle,
        PadButton.L1, PadButton.R1, PadButton.L2, PadButton.R2,
        PadButton.Share, PadButton.Options, PadButton.L3, PadButton.R3, PadButton.PS,
    ];

    // Simple USB pads with a chip from these makers number the face buttons clockwise from the top.
    private static readonly int[] ClockwiseVendors = [0x0079, 0x0810];
    private static readonly PadButton[] ClockwiseOrder =
        [PadButton.Triangle, PadButton.Circle, PadButton.Cross, PadButton.Square, .. CommonOrder[4..]];

    private sealed record Reading(PadState State, string Path);

    private readonly CancellationTokenSource _stop = new();
    private readonly Thread _thread;
    private volatile Reading? _latest;
    private int _presses;

    public StandardPad()
    {
        _thread = new Thread(Loop) { IsBackground = true, Name = "Standard controller" };
        _thread.Start();
    }

    public PadKind Kind => PadKind.Standard;

    public bool Connected => _latest is not null;

    public PadState State => _latest?.State ?? PadState.Neutral;

    public string? HidPath => _latest?.Path;

    /// <summary>Every button pressed since the last call, however short the press was.</summary>
    public PadButton TakePresses() => (PadButton)Interlocked.Exchange(ref _presses, 0);

    public void Dispose()
    {
        _stop.Cancel();
        _thread.Join();
        _stop.Dispose();
    }

    private void Loop()
    {
        while (!_stop.IsCancellationRequested)
        {
            foreach (var device in DeviceList.Local.GetHidDevices().Where(MayBeGamepad))
            {
                if (_stop.IsCancellationRequested) return;
                try
                {
                    Follow(device);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException)
                {
                    // It was unplugged, or it cannot be read.
                }
                _latest = null;
            }

            _stop.Token.WaitHandle.WaitOne(RetryMs);
        }
    }

    /// <summary>Leaves out Xbox controllers, which are read another way, and our own virtual one.</summary>
    private static bool MayBeGamepad(HidDevice device) =>
        !device.DevicePath.Contains("ig_", StringComparison.OrdinalIgnoreCase)
        && !SonyPad.IsKnown(device.VendorID, device.ProductID);

    /// <summary>Reads the device until it is unplugged. An unused one is left soon, so it cannot block another.</summary>
    private void Follow(HidDevice device)
    {
        var descriptor = device.GetReportDescriptor();
        var item = descriptor.DeviceItems.FirstOrDefault(i =>
            i.Usages.GetAllValues().Any(u => u is (uint)Usage.GenericDesktopGamepad or (uint)Usage.GenericDesktopJoystick));
        if (item is null || CountButtons(item) < MinButtons || !device.TryOpen(out var stream)) return;

        using (stream)
        {
            stream.ReadTimeout = ReadTimeoutMs;
            var order = OrderFor(device.VendorID);
            var parser = item.CreateDeviceItemInputParser();
            var buffer = new byte[device.GetMaxInputReportLength()];
            var values = new Dictionary<uint, double?>();
            long unusedUntil = Environment.TickCount64 + 2 * RetryMs;

            while (!_stop.IsCancellationRequested && (_latest is not null || Environment.TickCount64 < unusedUntil))
            {
                try
                {
                    if (stream.Read(buffer) == 0) continue;
                }
                catch (TimeoutException)
                {
                    // Many pads only report changes.
                    continue;
                }

                if (!descriptor.TryGetReport(ReportType.Input, buffer[0], out var report)
                    || !parser.TryParseReport(buffer, 0, report)) continue;

                for (int i = 0; i < parser.ValueCount; i++)
                {
                    var value = parser.GetValue(i);
                    foreach (uint usage in value.Usages) values[usage] = Fraction(value);
                }

                var state = Convert(values, order);
                if (_latest is null && state.Buttons == PadButton.None) continue;
                Interlocked.Or(ref _presses, (int)state.Buttons);
                _latest = new Reading(state, device.DevicePath);
            }
        }
    }

    private static int CountButtons(DeviceItem item) =>
        item.InputReports.SelectMany(r => r.DataItems).SelectMany(d => d.Usages.GetAllValues()).Count(u => u >> 16 == 9);

    /// <summary>Where the value is in its range, from 0 to 1. Null for a hat that points nowhere.</summary>
    private static double? Fraction(DataValue value)
    {
        var item = value.DataItem;
        int logical = value.GetLogicalValue();
        if (logical < item.LogicalMinimum || logical > item.LogicalMaximum) return null;
        return (double)(logical - item.LogicalMinimum) / Math.Max(1, item.LogicalMaximum - item.LogicalMinimum);
    }

    public static PadButton[] OrderFor(int vendor) => ClockwiseVendors.Contains(vendor) ? ClockwiseOrder : CommonOrder;

    /// <summary>Turns HID usages, each with a value from 0 to 1, into buttons and sticks.</summary>
    public static PadState Convert(IReadOnlyDictionary<uint, double?> values, PadButton[] order)
    {
        const uint X = 0x10030, Y = 0x10031, Z = 0x10032, Rz = 0x10035, HatSwitch = 0x10039;
        const uint FirstButton = 0x90001;
        double Read(uint usage, double otherwise) => values.GetValueOrDefault(usage) ?? otherwise;

        var buttons = PadButton.None;
        for (int i = 0; i < order.Length; i++)
            if (Read(FirstButton + (uint)i, 0) > 0) buttons |= order[i];
        if (values.GetValueOrDefault(HatSwitch) is { } hat) buttons |= SonyPad.Hat[(int)Math.Round(hat * 7)];

        // On most of these pads the right stick is Z and Rz, and the triggers are plain buttons.
        double rightX = Read(Z, 0.5), rightY = Read(Rz, 0.5);
        byte left = buttons.HasFlag(PadButton.L2) ? (byte)255 : (byte)0;
        byte right = buttons.HasFlag(PadButton.R2) ? (byte)255 : (byte)0;
        return new PadState(
            Axis(Read(X, 0.5)), Axis(1 - Read(Y, 0.5)), Axis(rightX), Axis(1 - rightY), left, right, buttons);
    }

    private static short Axis(double fraction) =>
        (short)Math.Clamp(Math.Round(fraction * 65535 - 32768), short.MinValue, short.MaxValue);
}
