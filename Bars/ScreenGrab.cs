using System.ComponentModel;
using System.Runtime.InteropServices;

/// <summary>A picture of part of the screen, and where it was. Pixels are 0xAARRGGBB, top row first.</summary>
sealed record Frame(int Left, int Top, int Width, int Height, int[] Pixels, double TimeMs);

/// <summary>Copies one size of rectangle from the screen, reusing its memory between copies.</summary>
sealed class ScreenGrab : IDisposable
{
    private const uint SrcCopy = 0x00CC0020;

    private readonly int _width;
    private readonly int _height;
    private readonly IntPtr _screen;
    private readonly IntPtr _memory;
    private readonly IntPtr _bitmap;
    private readonly IntPtr _previous;
    private readonly IntPtr _bits;

    public ScreenGrab(int width, int height)
    {
        _width = width;
        _height = height;
        _screen = GetDC(IntPtr.Zero);
        _memory = CreateCompatibleDC(_screen);
        var info = new BitmapInfo
        {
            Size = 40,
            Width = width,
            Height = -height, // Negative means the top row comes first.
            Planes = 1,
            BitCount = 32,
        };
        _bitmap = CreateDIBSection(_screen, ref info, 0, out _bits, IntPtr.Zero, 0);
        if (_bitmap == IntPtr.Zero)
        {
            DeleteDC(_memory);
            ReleaseDC(IntPtr.Zero, _screen);
            throw new InvalidOperationException("Could not prepare the screen capture.");
        }
        _previous = SelectObject(_memory, _bitmap);
    }

    public int Width => _width;
    public int Height => _height;

    /// <param name="into">Memory of the right size to use again, or null for new memory.</param>
    public Frame Grab(int left, int top, double timeMs, int[]? into = null)
    {
        if (!BitBlt(_memory, 0, 0, _width, _height, _screen, left, top, SrcCopy)) throw new Win32Exception();
        GdiFlush();
        var pixels = into ?? new int[_width * _height];
        Marshal.Copy(_bits, pixels, 0, pixels.Length);
        return new Frame(left, top, _width, _height, pixels, timeMs);
    }

    public void Dispose()
    {
        SelectObject(_memory, _previous);
        DeleteObject(_bitmap);
        DeleteDC(_memory);
        ReleaseDC(IntPtr.Zero, _screen);
    }

    /// <summary>The bounds of the monitor showing the window in front.</summary>
    public static (int Left, int Top, int Width, int Height) ActiveMonitor()
    {
        const uint nearest = 2;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(GetForegroundWindow(), nearest), ref info)) throw new Win32Exception();
        var r = info.Monitor;
        return (r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPerMeter, YPerMeter, ColorsUsed, ColorsImportant, Colors;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", SetLastError = true)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern bool BitBlt(IntPtr to, int x, int y, int width, int height, IntPtr from, int fromX, int fromY, uint operation);
}
