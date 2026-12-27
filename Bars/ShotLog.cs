using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

/// <summary>Notes what happened on every Variable hold, for finding out why one was mistimed.</summary>
static class ShotLog
{
    private const int MaxLogBytes = 1_000_000;
    private const int MaxPicturePresses = 40;
    private const int MaxVerdicts = 1000;

    private static readonly string LogPath = AppFiles.At("shots.log");
    private static readonly string OldLogPath = AppFiles.At("shots-old.log");

    // Pictures are only kept while this folder exists. Nobody gets them unless the folder is made on purpose.
    private static readonly string PicturesPath = AppFiles.At("shot-pictures");

    public static bool KeepsPictures => Directory.Exists(PicturesPath);

    /// <summary>Adds a line about something that can disturb a hold.</summary>
    public static void Note(string text) =>
        TryWrite(() => File.AppendAllText(LogPath, FormattableString.Invariant($"{DateTime.Now:HH:mm:ss} --- {text}") + Environment.NewLine));

    /// <param name="bar">What the bar did, or null if there was none.</param>
    /// <param name="pictures">What the reader saw, or null to keep no pictures.</param>
    public static void Write(BarRun run, (IReadOnlyList<(double Time, int Height)> Samples, double FullHeight)? bar, List<Frame>? pictures)
    {
        WriteLine(run, bar);
        if (pictures is null) return;

        // The upper middle of the screen, where the verdict appears.
        var (left, top, width, height) = ScreenGrab.ActiveMonitor();
        using var grab = new ScreenGrab(width / 2, height / 5);
        var verdict = grab.Grab(left + width / 4, top, 0);
        Task.Run(() => TryWrite(() => SavePictures(run, IsOdd(run, bar) ? pictures : [], verdict)));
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
        if (Directory.GetFiles(PicturesPath, "*.png").Length >= MaxVerdicts) return;
        if (Directory.GetFiles(PicturesPath, "*.gz").Length >= MaxPicturePresses) pictures = [];
        string name = Path.Combine(PicturesPath, $"{DateTime.Now:yyyyMMdd-HHmmss}");

        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(
            verdict.Width, verdict.Height, 96, 96, PixelFormats.Bgr32, null, verdict.Pixels, verdict.Width * 4)));
        using (var picture = File.Create(name + ".png")) png.Save(picture);

        // The pictures of a press that was read well have nothing left to show.
        if (pictures.Count == 0) return;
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
        TryWrite(() =>
        {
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
        if (bar is { } seen)
        {
            double Percent(double height) => 100 * height / seen.FullHeight;
            var before = seen.Samples.Where(s => s.Time <= run.FinishedAt).ToList();
            line += FormattableString.Invariant($"full height {seen.FullHeight:0} (setup {run.Bar.Height}), at release {Percent(before.Count > 0 ? before[^1].Height : 0):0}%, stopped at {Percent(seen.Samples[^1].Height):0}%, rise ")
                + string.Join(" ", seen.Samples.Select(s => FormattableString.Invariant($"{s.Time - run.StartedAt:0}:{s.Height}")));
        }
        else line += "no bar";

        TryWrite(() => File.AppendAllText(LogPath, line + Environment.NewLine));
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
