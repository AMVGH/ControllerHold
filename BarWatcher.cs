using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Windows.Media;
using System.Windows.Media.Imaging;

/// <summary>Watches the bar during one hold.</summary>
sealed class BarRun(Bar bar, double startedAt, double endsAt, string name)
{
    private readonly object _lock = new();
    private double? _releaseAt;
    private double? _finishedAt;
    private volatile bool _mayBeRising;
    private volatile bool _isReplaced;

    public Bar Bar => bar;
    public string Name => name;
    public double StartedAt => startedAt;
    public bool IsOver(double nowMs) => FinishedAt is not null || nowMs >= endsAt;
    public void Finish(double nowMs) => FinishedAt = nowMs;

    /// <summary>When the button was let go, or null while it is held.</summary>
    public double? FinishedAt
    {
        get { lock (_lock) return _finishedAt; }
        private set { lock (_lock) _finishedAt = value; }
    }

    /// <summary>Whether a bar may be starting to rise.</summary>
    public bool MayBeRising
    {
        get => _mayBeRising;
        set => _mayBeRising = value;
    }

    /// <summary>Whether another button was pressed before any bar showed up for this one.</summary>
    public bool IsReplaced
    {
        get => _isReplaced;
        set => _isReplaced = value;
    }

    /// <summary>Whether this press made another button let go.</summary>
    public bool Replaces { get; set; }

    /// <summary>When to let go, or null while the bar has not been read.</summary>
    public double? ReleaseAt
    {
        get { lock (_lock) return _releaseAt; }
        set { lock (_lock) _releaseAt = value; }
    }
}

/// <summary>Captures the bar's zone on its own thread, but only while a hold needs it.</summary>
sealed class BarWatcher : IDisposable
{
    private const int CloseMargin = 60;

    // The screen shows where the bar stopped a little after the button is let go.
    private const int AfterMs = 400;

    // The game shows its verdict on the release about this long after it.
    private const int VerdictMs = 900;

    private static readonly string LogPath = Path.Combine(AppContext.BaseDirectory, "shots.log");

    // Pictures are only kept while this folder exists. Nobody gets them unless the folder is made on purpose.
    private static readonly string PicturesPath = Path.Combine(AppContext.BaseDirectory, "shot-pictures");
    private const int MaxPicturePresses = 15;
    private const int MaxPictures = 60;
    private const int MaxVerdicts = 200;

    private readonly Stopwatch _clock;
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private volatile BarRun? _run;
    private volatile bool _stopped;

    /// <param name="clock">The clock that hold times are measured with.</param>
    public BarWatcher(Stopwatch clock)
    {
        _clock = clock;
        TryWrite(() => File.Delete(LogPath));
        _thread = new Thread(Loop) { IsBackground = true, Name = "Bar" };
        _thread.Start();
    }

    public Bar? Bar { get; set; }

    /// <summary>Whether a hold is being timed right now.</summary>
    public bool IsBusy => _run is { } run && !run.IsOver(_clock.Elapsed.TotalMilliseconds);

    /// <summary>Starts watching for one hold. Null if no bar has been set up.</summary>
    public BarRun? Start(long nowMs, int longestMs, string name = "")
    {
        if (Bar is not { } bar) return null;
        var run = new BarRun(bar, nowMs, nowMs + longestMs, name);
        if (_run is { FinishedAt: null, ReleaseAt: null } waiting) waiting.IsReplaced = run.Replaces = true;
        _run = run;
        _wake.Set();
        return run;
    }

    public void Dispose()
    {
        _stopped = true;
        _wake.Set();
        _thread.Join();
        _wake.Dispose();
    }

    private void Loop()
    {
        while (true)
        {
            _wake.WaitOne();
            if (_stopped) return;
            if (_run is not { } run) continue;

            try
            {
                Watch(run);
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException)
            {
                // The screen cannot be read, for example while locked. The hold ends at its time limit.
            }
        }
    }

    private void Watch(BarRun run)
    {
        var bar = run.Bar;
        var reader = bar.CreateReader();
        (IReadOnlyList<(double Time, int Height)> Samples, double FullHeight)? seen = null;
        var pictures = Directory.Exists(PicturesPath) ? new List<Frame>() : null;
        using var wide = new ScreenGrab(bar.ZoneWidth, bar.ZoneHeight);
        using var close = new ScreenGrab(bar.Width + 2 * CloseMargin, bar.Height + 2 * CloseMargin);

        while (!_stopped && _run == run)
        {
            // A small picture is much faster, so follow the bar closely once it has been found.
            double now = _clock.Elapsed.TotalMilliseconds;
            if (run.IsOver(now) && !(now < run.FinishedAt + (pictures is null ? AfterMs : VerdictMs))) break;
            var frame = reader.Position(now) is { } at
                ? close.Grab(at.Left - CloseMargin, at.Bottom - bar.Height - CloseMargin, now)
                : wide.Grab(bar.ZoneLeft, bar.ZoneTop, now);
            reader.Add(frame);

            // After the release the bar may start over, which must not replace what this hold was timed with.
            if (reader.Seen is { } latest && (run.FinishedAt is null || seen is null || latest.Samples[0] == seen.Value.Samples[0]))
                seen = (latest.Samples.ToList(), latest.FullHeight);
            if (pictures?.Count < MaxPictures) pictures.Add(frame);
            run.MayBeRising = reader.MayBeRising;
            if (run.FinishedAt is null) run.ReleaseAt = reader.FullAt - bar.EarlyMs;
            Thread.Sleep(1);
        }

        Log(run, seen);
        if (pictures is null) return;

        // The upper middle of the screen, where the verdict appears.
        var (left, top, width, height) = ScreenGrab.ActiveMonitor();
        using var verdict = new ScreenGrab(width / 2, height / 5);
        var shown = verdict.Grab(left + width / 4, top, 0);
        Task.Run(() => TryWrite(() => SavePictures(run, seen is null ? pictures : [], shown)));
    }

    /// <summary>Writes exactly what the reader saw, so that a misread press can be repeated and studied.</summary>
    private static void SavePictures(BarRun run, List<Frame> pictures, Frame verdict)
    {
        if (Directory.GetFiles(PicturesPath, "*.png").Length >= MaxVerdicts) return;
        if (Directory.GetFiles(PicturesPath, "*.gz").Length >= MaxPicturePresses) pictures = [];
        string name = Path.Combine(PicturesPath, $"{DateTime.Now:HHmmss}");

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
            writer.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(f.Pixels.AsSpan()));
        }
    }

    /// <summary>Writes one line of numbers about the hold to shots.log, which starts empty with the program.</summary>
    private static void Log(BarRun run, (IReadOnlyList<(double Time, int Height)> Samples, double FullHeight)? bar)
    {
        string held = run.IsReplaced ? "replaced by another button"
            : FormattableString.Invariant($"held {(run.FinishedAt ?? 0) - run.StartedAt:0} ms");
        string line = FormattableString.Invariant($"{DateTime.Now:HH:mm:ss} {run.Name} {held}, early {run.Bar.EarlyMs}, ");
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
