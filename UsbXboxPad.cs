using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

/// <summary>
/// Reads an Xbox One or Series controller straight over USB, for controllers that have been
/// given Windows' WinUSB driver. Other programs cannot see such a controller at all.
/// </summary>
sealed class UsbXboxPad : IRealPad, IDisposable
{
    private const int RetryMs = 1000;
    private const byte TriggerThreshold = 30;

    // How Windows describes any controller that speaks the Xbox One protocol.
    private const string XboxOneId = @"USB\Class_FF&SubClass_47&Prot_D0";

    // Message types.
    private const byte Ack = 0x01, Announce = 0x02, Power = 0x05, Authenticate = 0x06, Guide = 0x07, Led = 0x0A, Input = 0x20;

    // Message flags: sent by the system rather than a game, and wants an answer.
    private const byte System = 0x20, WantsAck = 0x10;

    // The controller stays silent until it has had these. The third byte is a sequence number.
    private static readonly byte[][] StartMessages =
    [
        [Power, System, 0, 1, 0x00],
        [Led, System, 0, 3, 0x00, 0x01, 0x14],
        [Authenticate, System, 0, 2, 0x01, 0x00],
    ];

    // Bits of the two button bytes, low byte first.
    private static readonly (int Bit, PadButton Button)[] Map =
    [
        (1 << 2, PadButton.Options),
        (1 << 3, PadButton.Share),
        (1 << 4, PadButton.Cross),
        (1 << 5, PadButton.Circle),
        (1 << 6, PadButton.Square),
        (1 << 7, PadButton.Triangle),
        (1 << 8, PadButton.Up),
        (1 << 9, PadButton.Down),
        (1 << 10, PadButton.Left),
        (1 << 11, PadButton.Right),
        (1 << 12, PadButton.L1),
        (1 << 13, PadButton.R1),
        (1 << 14, PadButton.L3),
        (1 << 15, PadButton.R3),
    ];

    private sealed record Reading(PadState State);

    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private readonly Thread _thread;
    private volatile Reading? _latest;
    private Connection? _connection;
    private int _presses;

    public UsbXboxPad()
    {
        // Reading waits until the controller has something to say, so it needs its own thread.
        _thread = new Thread(Loop) { IsBackground = true, Name = "USB controller" };
        _thread.Start();
    }

    public PadKind Kind => PadKind.Xbox;

    public bool Connected => _latest is not null;

    public PadState State => _latest?.State ?? PadState.Neutral;

    /// <summary>Buttons pressed since the last call, even if they have been let go again already.</summary>
    public PadButton TakePresses() => (PadButton)Interlocked.Exchange(ref _presses, 0);

    public void Dispose()
    {
        _stop.Cancel();
        do
        {
            lock (_gate) _connection?.Abort();
        }
        while (!_thread.Join(20));
        _stop.Dispose();
    }

    private void Loop()
    {
        while (!_stop.IsCancellationRequested)
        {
            foreach (var (path, usesWinUsb) in ListControllers())
            {
                if (!usesWinUsb) continue;
                using var connection = Connection.TryOpen(path);
                if (connection is null) continue;

                lock (_gate) _connection = connection;
                ReadUntilDisconnected(connection);
                lock (_gate) _connection = null;
                _latest = null;
            }

            _stop.Token.WaitHandle.WaitOne(RetryMs);
        }
    }

    private void ReadUntilDisconnected(Connection connection)
    {
        byte sequence = 1;
        if (!Start(connection, ref sequence)) return;

        var state = PadState.Neutral;
        _latest = new Reading(state);
        var buffer = new byte[64];

        while (!_stop.IsCancellationRequested && connection.Read(buffer, out int length))
        {
            var message = buffer.AsSpan(0, length);
            if (length > 2 && message[0] == Announce)
            {
                // The controller has just started, or restarted.
                if (!Start(connection, ref sequence)) return;
            }
            else if (length > 4 && message[0] == Guide && message[1] == (System | WantsAck))
            {
                // Without an answer it repeats this forever.
                connection.Write([Ack, System, message[2], 9, 0, Guide, System, 2, 0, 0, 0, 0, 0]);
            }

            var before = state.Buttons;
            if (!TryApply(message, ref state)) continue;
            Interlocked.Or(ref _presses, (int)(state.Buttons & ~before));
            _latest = new Reading(state);
        }
    }

    private static bool Start(Connection connection, ref byte sequence)
    {
        foreach (var template in StartMessages)
        {
            var message = (byte[])template.Clone();
            message[2] = sequence;
            sequence = sequence == byte.MaxValue ? (byte)1 : (byte)(sequence + 1);
            if (!connection.Write(message)) return false;
        }

        return true;
    }

    /// <summary>Updates the state from one message. The Guide button has a message of its own.</summary>
    public static bool TryApply(ReadOnlySpan<byte> message, ref PadState state)
    {
        if (message.Length >= 5 && message[0] == Guide)
        {
            bool pressed = (message[4] & 3) != 0;
            state = state with { Buttons = pressed ? state.Buttons | PadButton.PS : state.Buttons & ~PadButton.PS };
            return true;
        }

        if (message.Length < 18 || message[0] != Input) return false;

        int bits = BinaryPrimitives.ReadUInt16LittleEndian(message[4..]);
        var buttons = state.Buttons & PadButton.PS;
        foreach (var (bit, button) in Map)
            if ((bits & bit) != 0) buttons |= button;

        byte left = Trigger(message[6..]), right = Trigger(message[8..]);
        if (left > TriggerThreshold) buttons |= PadButton.L2;
        if (right > TriggerThreshold) buttons |= PadButton.R2;

        state = new PadState(
            BinaryPrimitives.ReadInt16LittleEndian(message[10..]), BinaryPrimitives.ReadInt16LittleEndian(message[12..]),
            BinaryPrimitives.ReadInt16LittleEndian(message[14..]), BinaryPrimitives.ReadInt16LittleEndian(message[16..]),
            left, right, buttons);
        return true;
    }

    /// <summary>Triggers run from 0 to 1023 here, and to 255 everywhere else.</summary>
    private static byte Trigger(ReadOnlySpan<byte> data) =>
        (byte)(Math.Min(BinaryPrimitives.ReadUInt16LittleEndian(data), (ushort)1023) >> 2);

    /// <summary>Connected controllers that speak the Xbox One protocol, whatever their driver.</summary>
    public static List<(string Path, bool UsesWinUsb)> ListControllers()
    {
        var found = new List<(string, bool)>();
        var usbDevices = new Guid("a5dcbf10-6530-11d2-901f-00c04fb951ed");
        if (CM_Get_Device_Interface_List_SizeW(out int size, usbDevices, null, 0) != 0 || size <= 1) return found;
        var list = new char[size];
        if (CM_Get_Device_Interface_ListW(usbDevices, null, list, size, 0) != 0) return found;

        foreach (string path in new string(list).Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            // \\?\USB#VID_x&PID_y#serial#{guid} is the device USB\VID_x&PID_y\serial.
            string[] parts = path.Split('#');
            if (parts.Length < 4) continue;

            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\USB\{parts[1]}\{parts[2]}");
            if (key?.GetValue("CompatibleIDs") is string[] ids && ids.Contains(XboxOneId, StringComparer.OrdinalIgnoreCase))
            {
                string? service = key.GetValue("Service") as string;
                found.Add((path, string.Equals(service, "WinUSB", StringComparison.OrdinalIgnoreCase)));
            }
        }

        return found;
    }

    /// <summary>An open controller and its two message pipes.</summary>
    private sealed class Connection : IDisposable
    {
        private readonly SafeFileHandle _file;
        private readonly IntPtr _usb;
        private byte _in, _out;

        private Connection(SafeFileHandle file, IntPtr usb)
        {
            _file = file;
            _usb = usb;
        }

        public static Connection? TryOpen(string path)
        {
            const uint readWrite = 0xC0000000, shareReadWrite = 3, openExisting = 3, overlapped = 0x40000000;
            var file = CreateFileW(path, readWrite, shareReadWrite, IntPtr.Zero, openExisting, overlapped, IntPtr.Zero);
            if (file.IsInvalid || !WinUsb_Initialize(file, out var usb))
            {
                file.Dispose();
                return null;
            }

            var connection = new Connection(file, usb);
            if (connection.FindPipes()) return connection;
            connection.Dispose();
            return null;
        }

        private bool FindPipes()
        {
            const int interrupt = 3;
            for (byte i = 0; WinUsb_QueryPipe(_usb, 0, i, out var pipe); i++)
            {
                if (pipe.Type != interrupt) continue;
                if ((pipe.Id & 0x80) != 0) _in = pipe.Id;
                else _out = pipe.Id;
            }

            return _in != 0 && _out != 0;
        }

        public bool Read(byte[] buffer, out int length) =>
            WinUsb_ReadPipe(_usb, _in, buffer, buffer.Length, out length, IntPtr.Zero);

        public bool Write(byte[] message) =>
            WinUsb_WritePipe(_usb, _out, message, message.Length, out _, IntPtr.Zero);

        /// <summary>Makes a waiting read or write give up.</summary>
        public void Abort()
        {
            WinUsb_AbortPipe(_usb, _in);
            WinUsb_AbortPipe(_usb, _out);
        }

        public void Dispose()
        {
            WinUsb_Free(_usb);
            _file.Dispose();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PipeInfo
    {
        public int Type;
        public byte Id;
        public ushort MaximumPacketSize;
        public byte Interval;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_List_SizeW(out int size, in Guid kind, string? device, int flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_ListW(in Guid kind, string? device, [Out] char[] list, int size, int flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("winusb.dll", SetLastError = true)]
    private static extern bool WinUsb_Initialize(SafeFileHandle file, out IntPtr usb);

    [DllImport("winusb.dll")]
    private static extern bool WinUsb_Free(IntPtr usb);

    [DllImport("winusb.dll")]
    private static extern bool WinUsb_QueryPipe(IntPtr usb, byte alternate, byte index, out PipeInfo pipe);

    [DllImport("winusb.dll", SetLastError = true)]
    private static extern bool WinUsb_ReadPipe(IntPtr usb, byte pipe, [Out] byte[] buffer, int size, out int length, IntPtr overlapped);

    [DllImport("winusb.dll", SetLastError = true)]
    private static extern bool WinUsb_WritePipe(IntPtr usb, byte pipe, byte[] buffer, int size, out int length, IntPtr overlapped);

    [DllImport("winusb.dll")]
    private static extern bool WinUsb_AbortPipe(IntPtr usb, byte pipe);
}
