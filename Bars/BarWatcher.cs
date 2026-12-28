using System.ComponentModel;
using System.Diagnostics;

/// <summary>Captures the bar's zone on its own thread, but only while a hold needs it.</summary>
sealed class BarWatcher : IDisposable
{
    // Close to the release, small pictures give the latest reading. Before that, the whole zone stays in view, because
    // something that only looks like a bar must not hide the real one.
    private const int CloseMs = 70;

    // The screen shows where the bar stopped a little after the button is let go.
    private const int AfterMs = 400;

    // The game shows its verdict on the release about this long after it.
    private const int VerdictMs = 900;

    private const int MaxPictures = 60;

    private readonly Stopwatch _clock;
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private volatile BarRun? _run;
    private volatile bool _stopped;

    // Made ahead of the next press, because a shot can be over a quarter of a second after it. Only used by the thread.
    private ScreenGrab? _wide;
    private ScreenGrab? _close;
    private readonly PictureMemory _memory = new();

    /// <param name="clock">The clock that hold times are measured with.</param>
    public BarWatcher(Stopwatch clock)
    {
        _clock = clock;
        ShotLog.Start();
        _thread = new Thread(Loop) { IsBackground = true, Name = "Bar", Priority = ThreadPriority.AboveNormal };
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
        ShotLog.Finish();
        _wake.Dispose();
    }

    private void Loop()
    {
        while (true)
        {
            Prepare();
            _wake.WaitOne();
            if (_stopped)
            {
                _wide?.Dispose();
                _close?.Dispose();
                return;
            }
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

    /// <summary>Gets everything slow done before the next press.</summary>
    private void Prepare()
    {
        try
        {
            if (Bar is { } bar) Prepare(bar);
        }
        catch (InvalidOperationException)
        {
            // The next press tries again.
        }
    }

    private (ScreenGrab Wide, ScreenGrab Close) Prepare(Bar bar)
    {
        ScreenGrab Fit(ScreenGrab? grab, int width, int height)
        {
            if (grab is not null && grab.Width == width && grab.Height == height) return grab;
            grab?.Dispose();
            return new ScreenGrab(width, height);
        }

        _wide = Fit(_wide, bar.ZoneWidth, bar.ZoneHeight);
        _close = Fit(_close, bar.CloseSize.Width, bar.CloseSize.Height);
        return (_wide, _close);
    }

    private void Watch(BarRun run)
    {
        var bar = run.Bar;
        var reader = bar.CreateReader();
        (IReadOnlyList<(double Time, int Height)> Samples, double FullHeight)? seen = null;
        var pictures = ShotLog.KeepsPictures ? new List<Frame>() : null;
        var (wide, close) = Prepare(bar);

        while (!_stopped && _run == run)
        {
            double now = _clock.Elapsed.TotalMilliseconds;
            if (run.IsOver(now) && !(now < run.FinishedAt + (pictures is null ? AfterMs : VerdictMs))) break;
            bool isClose = run.FinishedAt is not null || run.ReleaseAt - now < CloseMs;
            bool isWide = !(isClose && reader.Position(now) is not null);
            var frame = !isWide && reader.Position(now) is { } at
                ? close.Grab(bar.CloseCorner(at).Left, bar.CloseCorner(at).Top, now)
                : wide.Grab(bar.ZoneLeft, bar.ZoneTop, now, _memory.Take(bar.ZoneWidth * bar.ZoneHeight));
            run.AddPicture(now);
            reader.Add(frame);

            // After the release the bar may start over, which must not replace what this hold was timed with.
            if (reader.Seen is { } latest && (run.FinishedAt is null || seen is null || latest.Samples[0] == seen.Value.Samples[0]))
                seen = (latest.Samples.ToList(), latest.FullHeight);
            if (pictures?.Count < MaxPictures) pictures.Add(frame);
            else if (isWide) _memory.Return(frame);
            run.MayBeRising = reader.MayBeRising;
            run.IsFollowing = reader.Position(now) is not null;
            if (reader.Position(now) is { } place && reader.Length is { } length) run.AddPlace(place, length);
            if (run.FinishedAt is null) run.ReleaseAt = reader.FullAt - bar.EarlyMs;
            Thread.Sleep(1);
        }

        // The next press may be waiting for this thread already.
        ShotLog.Write(run, seen, pictures, _run == run, p =>
        {
            if (p.Width == bar.ZoneWidth && p.Height == bar.ZoneHeight) _memory.Return(p);
        });
    }
}
