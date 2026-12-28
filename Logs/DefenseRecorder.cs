using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

/// <summary>
/// Remembers the last seconds of the screen in small pictures, and keeps them when a press turns out to be no shot.
/// They show what an opponent's shot looks like, which auto block has to recognize. Only for debug mode.
/// </summary>
sealed class DefenseRecorder : IDisposable
{
    private const int Width = 640, Height = 360;
    private const int IntervalMs = 66;
    private const int IdleMs = 500;
    private const int MaxPictures = 45;
    private const int MaxClips = 60;

    private static readonly object Lock = new();
    private static readonly Queue<(DateTime Time, int[] Pixels)> Last = new();

    private readonly Func<bool> _isTiming;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _stop = new();

    /// <param name="isTiming">Whether a hold is being timed, which this must not slow down.</param>
    public DefenseRecorder(Func<bool> isTiming)
    {
        _isTiming = isTiming;
        _thread = new Thread(Loop) { IsBackground = true, Name = "Defense", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    public void Dispose()
    {
        _stop.Set();
        _thread.Join();
        _stop.Dispose();
    }

    /// <summary>Saves what was on screen until just before the last press.</summary>
    public static void Keep(string button)
    {
        if (!DebugMode.RecordsDefense) return;
        List<(DateTime Time, int[] Pixels)> pictures;
        lock (Lock)
        {
            pictures = Last.ToList();
            Last.Clear();
        }
        if (pictures.Count > 0) Task.Factory.StartNew(() => Save(button, pictures), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    private void Loop()
    {
        while (!_stop.Wait(DebugMode.RecordsDefense ? IntervalMs : IdleMs))
        {
            // The pictures before the press are what matters, so nothing is lost by waiting for its end.
            if (!DebugMode.RecordsDefense || _isTiming()) continue;
            if (Take() is not { } pixels) continue;
            lock (Lock)
            {
                Last.Enqueue((DateTime.Now, pixels));
                if (Last.Count > MaxPictures) Last.Dequeue();
            }
        }
    }

    private static void Save(string button, List<(DateTime Time, int[] Pixels)> pictures)
    {
        Thread.CurrentThread.Priority = ThreadPriority.Lowest;
        try
        {
            Directory.CreateDirectory(DebugMode.Folder);
            DebugMode.MakeRoom("*.zip", MaxClips);
            using var zip = ZipFile.Open(Path.Combine(DebugMode.Folder, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{button.Replace('/', '-').Replace('\\', '-')}.zip"), ZipArchiveMode.Create);
            var end = pictures[^1].Time;
            foreach (var (time, pixels) in pictures)
            {
                var jpeg = new JpegBitmapEncoder { QualityLevel = 75 };
                jpeg.Frames.Add(BitmapFrame.Create(BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgr32, null, pixels, Width * 4)));
                using var memory = new MemoryStream();
                jpeg.Save(memory);
                using var entry = zip.CreateEntry($"{(end - time).TotalMilliseconds:0000} ms before.jpg", CompressionLevel.NoCompression).Open();
                entry.Write(memory.GetBuffer(), 0, (int)memory.Length);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Another press will come.
        }
    }

    private static int[]? Take()
    {
        var (left, top, width, height) = ScreenGrab.ActiveMonitor();
        nint screen = GetDC(0), memory = CreateCompatibleDC(screen), bitmap = CreateCompatibleBitmap(screen, Width, Height);
        nint old = SelectObject(memory, bitmap);
        try
        {
            const int dropLines = 3;
            const uint copy = 0x00CC0020;
            SetStretchBltMode(memory, dropLines);
            if (!StretchBlt(memory, 0, 0, Width, Height, screen, left, top, width, height, copy)) return null;
            SelectObject(memory, old);

            // A negative height puts the top row first.
            var header = new BitmapHeader { Size = Marshal.SizeOf<BitmapHeader>(), Width = Width, Height = -Height, Planes = 1, BitCount = 32 };
            var pixels = new int[Width * Height];
            return GetDIBits(memory, bitmap, 0, Height, pixels, ref header, 0) == 0 ? null : pixels;
        }
        finally
        {
            SelectObject(memory, old);
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(0, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPerMeter, YPerMeter, ColorsUsed, ColorsImportant;
    }

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint dc);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint dc);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint dc, nint item);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint item);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint dc);

    [DllImport("gdi32.dll")]
    private static extern int SetStretchBltMode(nint dc, int mode);

    [DllImport("gdi32.dll")]
    private static extern bool StretchBlt(nint to, int x, int y, int width, int height, nint from, int fromX, int fromY, int fromWidth, int fromHeight, uint how);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(nint dc, nint bitmap, uint first, uint rows, int[] pixels, ref BitmapHeader header, uint usage);
}