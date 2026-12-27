using System.Runtime.InteropServices;

/// <summary>Reads any controller that Windows treats as an Xbox controller.</summary>
sealed class XboxPad : IRealPad
{
    private const int SlotCount = 4;
    private const int RetryMs = 1000;

    // The trigger travel that counts as a press, as Microsoft recommends.
    private const byte TriggerThreshold = 30;

    private static readonly (ushort Bit, PadButton Button)[] Map =
    [
        (0x0001, PadButton.Up),
        (0x0002, PadButton.Down),
        (0x0004, PadButton.Left),
        (0x0008, PadButton.Right),
        (0x0010, PadButton.Options),
        (0x0020, PadButton.Share),
        (0x0040, PadButton.L3),
        (0x0080, PadButton.R3),
        (0x0100, PadButton.L1),
        (0x0200, PadButton.R1),
        (0x0400, PadButton.PS),
        (0x1000, PadButton.Cross),
        (0x2000, PadButton.Circle),
        (0x4000, PadButton.Square),
        (0x8000, PadButton.Triangle),
    ];

    private int? _slot;
    private long _nextTry;

    public PadKind Kind => PadKind.Xbox;

    public bool Connected => _slot is not null;

    public PadState State { get; private set; } = PadState.Neutral;

    /// <summary>
    /// Takes the latest reading. <paramref name="ownSlot"/> is where our virtual controller is,
    /// which must never be read back as input.
    /// </summary>
    public void Poll(long nowMs, int? ownSlot)
    {
        if (_slot is int slot)
        {
            if (slot != ownSlot && TryRead(slot)) return;
            _slot = null;
            State = PadState.Neutral;
        }

        // Asking about empty slots is slow, so only look now and then.
        if (nowMs < _nextTry) return;
        _nextTry = nowMs + RetryMs;

        for (int i = 0; i < SlotCount; i++)
        {
            if (i == ownSlot || !TryRead(i)) continue;
            _slot = i;
            return;
        }
    }

    /// <summary>Puts off looking for a controller while our virtual one is coming or going.</summary>
    public void DelaySearch(long nowMs) => _nextTry = nowMs + RetryMs;

    /// <summary>The slot whose controller shows exactly this state, if any.</summary>
    public static int? FindSlot(PadState wanted)
    {
        for (int i = 0; i < SlotCount; i++)
            if (Read(i) == wanted) return i;
        return null;
    }

    private bool TryRead(int slot)
    {
        if (Read(slot) is not PadState state) return false;
        State = state;
        return true;
    }

    private static PadState? Read(int slot) =>
        XInputGetStateEx(slot, out var raw) == 0 ? Convert(raw.Gamepad) : null;

    public static PadState Convert(in Gamepad pad)
    {
        var buttons = PadButton.None;
        foreach (var (bit, button) in Map)
            if ((pad.Buttons & bit) != 0) buttons |= button;
        if (pad.LeftTrigger > TriggerThreshold) buttons |= PadButton.L2;
        if (pad.RightTrigger > TriggerThreshold) buttons |= PadButton.R2;

        return new PadState(pad.LeftX, pad.LeftY, pad.RightX, pad.RightY, pad.LeftTrigger, pad.RightTrigger, buttons);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Gamepad
    {
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short LeftX, LeftY, RightX, RightY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawState
    {
        public uint Packet;
        public Gamepad Gamepad;
        public uint Reserved;
    }

    // The unnamed twin of XInputGetState, which also reports the Guide button.
    [DllImport("xinput1_4.dll", EntryPoint = "#100")]
    private static extern int XInputGetStateEx(int slot, out RawState state);
}
