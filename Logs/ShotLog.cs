using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

/// <summary>Notes what happened on every Variable hold while debug mode is on. Otherwise nothing is saved.</summary>
static class ShotLog
{
    private const int MaxLogBytes = 1_000_000;

    // The newest are kept. One recording takes about 100 MB, a verdict 0.3 MB.
    private const int MaxRecordings = 10;
    private const int MaxVerdicts = 200;

    private static readonly string LogPath = Path.Combine(DebugMode.Folder, "shots.log");
    private static readonly string OldLogPath = Path.Combine(DebugMode.Folder, "shots-old.log");

    // The disk can be slow at any moment, so nothing that times a hold waits for it.
    private static readonly object Lane = new();
    private static Task _writing = Task.CompletedTask;
    private static int _saving;

    /// <summary>Whether to keep the pictures of the next hold. Off while those of an earlier one are being saved.</summary>
    public static bool KeepsPictures => DebugMode.IsOn && Volatile.Read(ref _saving) == 0;

    /// <summary>Waits until the log is written, before the program ends.</summary>
    public static void Finish()
    {
        const int longestMs = 1000;
        lock (Lane) _writing.Wait(longestMs);
    }

    /// <summary>Writes in the order of the calls, without making the caller wait.</summary>
    private static void WriteLater(string text)
    {
        if (!DebugMode.IsOn) return;
        lock (Lane) _writing = _writing.ContinueWith(_ => TryWrite(() =>
        {
            Directory.CreateDirectory(DebugMode.Folder);
            File.AppendAllText(LogPath, text + Environment.NewLine);
        }), TaskScheduler.Default);
    }

    /// <summary>Adds a line about something that can disturb a hold.</summary>
    public static void Note(string text) =>
        WriteLater(FormattableString.Invariant($"{DateTime.Now:HH:mm:ss} --- {text}"));

    /// <param name="bar">What the bar did, or null if there was none.</param>
    /// <param name="pictures">What the reader saw, or null to keep no pictures.</param>
    /// <param name="isIdle">Whether no other press is waiting, so there is time to look at the verdict.</param>
    /// <param name="done">Called with each picture when it is no longer needed.</param>
    public static void Write(BarRun run, (IReadOnlyList<(double Time, int Height)> Samples, double FullHeight)? bar, List<Frame>? pictures,
        bool isIdle, Action<Frame> done)
    {
        AddToSession(run, bar);
        WriteLine(run, bar);
        if (bar is null && !run.IsReplaced) DefenseRecorder.Keep(run.Name);
        if (pictures is null) return;
        if (!isIdle)
        {
            pictures.ForEach(done);
            return;
        }

        // The upper middle of the screen, where the verdict appears.
        var (left, top, width, height) = ScreenGrab.ActiveMonitor();
        using var grab = new ScreenGrab(width / 2, height / 5);
        var verdict = grab.Grab(left + width / 4, top, 0);
        Interlocked.Increment(ref _saving);
        // Its own thread, so that saving can give way to the game and to the next hold.
        Task.Factory.StartNew(() =>
        {
            Thread.CurrentThread.Priority = ThreadPriority.Lowest;
            try
            {
                TryWrite(() => SavePictures(run, IsOdd(run, bar) || bar is null && !run.IsReplaced && HasVerdict(verdict) ? pictures : [], verdict));
            }
            finally
            {
                pictures.ForEach(done);
                Interlocked.Decrement(ref _saving);
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>The part of it that every version keeps until it is closed.</summary>
    private static void AddToSession(BarRun run, (IReadOnlyList<(double Time, int Height)> Samples, double FullHeight)? bar)
    {
        var result = run.IsReplaced ? LogResult.Replaced
            : bar is { } seen ? SessionLog.Judge(seen.Samples, seen.FullHeight, run.FinishedAt)
            : LogResult.NoBar;
        double? percent = bar is { } b ? Math.Min(100, 100 * b.Samples[^1].Height / b.FullHeight) : null;
        SessionLog.Add(new LogEntry(DateTime.Now, run.Name, HoldMode.Variable, run.PressMs, run.FinishedAt - run.StartedAt, result, percent));
    }

    /// <summary>Whether the game judged a release: its panel is a wide, nearly black box in the middle.</summary>
    private static bool HasVerdict(Frame frame)
    {
        const int darkest = 38, rows = 8, step = 4;
        int from = frame.Width * 33 / 100, to = frame.Width * 67 / 100;

        bool IsRowDark(int y)
        {
            int dark = 0, all = 0;
            for (int x = from; x < to; x += step, all++)
            {
                int c = frame.Pixels[y * frame.Width + x];
                if ((c >> 16 & 255) < darkest && (c >> 8 & 255) < darkest && (c & 255) < darkest) dark++;
            }
            return dark >= all * 0.9;
        }

        // A dark screen, such as a menu, is dark beside the panel too.
        bool IsDarkBeside(int y) => Enumerable.Range(0, 20).All(i =>
            (frame.Pixels[y * frame.Width + frame.Width * i / 100] & 0xFFFFFF) is var c && (c >> 16) < darkest && (c >> 8 & 255) < darkest && (c & 255) < darkest);

        int run = 0;
        for (int y = 0; y < frame.Height; y++)
        {
            run = IsRowDark(y) && !IsDarkBeside(y) ? run + 1 : 0;
            if (run >= rows) return true;
        }
        return false;
    }

    /// <summary>Whether a bar was followed but not up to its end, or was out of sight for a while.</summary>
    private static bool IsOdd(BarRun run, (IReadOnlyList<(double Time, int Height)> Samples, double FullHeight)? bar)
    {
        const double endAt = 0.95, longestGapMs = 100;
        if (run.IsReplaced || bar is not { Samples: var samples, FullHeight: var full }) return false;
        return samples[^1].Height < endAt * full || samples.Zip(samples.Skip(1)).Any(p => p.First.Height < endAt * full && p.Second.Time - p.First.Time > longestGapMs);
    }

    /// <summary>Writes exactly what the reader saw, so that a misread press can be repeated and studied.</summary>
    private static void SavePictures(BarRun run, List<Frame> pictures, Frame verdict)
    {
        Directory.CreateDirectory(DebugMode.Folder);
        DebugMode.MakeRoom("*.png", MaxVerdicts);
        string name = Path.Combine(DebugMode.Folder, $"{DateTime.Now:yyyyMMdd-HHmmss}");

        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(
            verdict.Width, verdict.Height, 96, 96, PixelFormats.Bgr32, null, verdict.Pixels, verdict.Width * 4)));
        using (var picture = File.Create(name + ".png")) png.Save(picture);

        // The pictures of a press that was read well have nothing left to show.
        if (pictures.Count == 0) return;
        DebugMode.MakeRoom("*.gz", MaxRecordings);
        using var file = File.Create(name + ".gz");
        using var writer = new BinaryWriter(new GZipStream(file, CompressionLevel.Fastest));
        writer.Write(run.StartedAt);
        writer.Write(run.FinishedAt ?? -1);
        writer.Write(pictures.Count);
        foreach (var f in pictures)
        {
            writer.Write(f.TimeMs);
            foreach (int number in (int[])[f.Left, f.Top, f.Width, f.Height]) writer.Write(number);
            writer.Write(MemoryMarshal.AsBytes(f.Pixels.AsSpan()));
        }
    }

    /// <summary>Marks a new start in shots.log. Earlier shots stay, because a restart often follows a bad game.</summary>
    public static void Start()
    {
        if (!DebugMode.IsOn) return;
        TryWrite(() =>
        {
            Directory.CreateDirectory(DebugMode.Folder);
            if (File.Exists(LogPath) && new FileInfo(LogPath).Length > MaxLogBytes) File.Move(LogPath, OldLogPath, true);
            File.AppendAllText(LogPath, FormattableString.Invariant($"--- started {DateTime.Now:yyyy-MM-dd HH:mm:ss}") + Environment.NewLine);
        });
    }

    /// <summary>Writes one line of numbers about the hold to shots.log.</summary>
    private static void WriteLine(BarRun run, (IReadOnlyList<(double Time, int Height)> Samples, double FullHeight)? bar)
    {
        string held = run.IsReplaced ? "replaced by another press"
            : run.FinishedAt is null ? "cut off"
            : FormattableString.Invariant($"held {run.FinishedAt - run.StartedAt:0} ms");
        string line = FormattableString.Invariant($"{DateTime.Now:HH:mm:ss} {run.Name} {held}, early {run.Bar.EarlyMs}, ");
        if (!run.IgnoredPresses.IsEmpty)
            line += "pressed again at " + string.Join(" ", run.IgnoredPresses.Select(t => FormattableString.Invariant($"{t - run.StartedAt:0}"))) + ", ";
        if (run.Pictures is { } pictures)
            line += FormattableString.Invariant($"looked from {pictures.First:0} ms, longest wait {pictures.LongestWait:0}, ");
        if (bar is { } seen)
        {
            double Percent(double height) => 100 * height / seen.FullHeight;
            var before = seen.Samples.Where(s => s.Time <= run.FinishedAt).ToList();
            if (run.FirstPlace is { } first && run.LastPlace is { } last)
                line += $"{first.Length} px long at {first.At.Left},{first.At.Bottom} to {last.Length} px at {last.At.Left},{last.At.Bottom}, ";
            line += FormattableString.Invariant($"full height {seen.FullHeight:0} (setup {run.Bar.Height}), at release {Percent(before.Count > 0 ? before[^1].Height : 0):0}%, stopped at {Percent(seen.Samples[^1].Height):0}%, rise ")
                + string.Join(" ", seen.Samples.Select(s => FormattableString.Invariant($"{s.Time - run.StartedAt:0}:{s.Height}")));
        }
        else line += "no bar";

        WriteLater(line);
    }

    private static void TryWrite(Action write)
    {
        try
        {
            write();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The log is only a help for checking the timing.
        }
    }
}
