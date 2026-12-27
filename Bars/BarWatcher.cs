using System.ComponentModel;
using System.Diagnostics;

/// <summary>Captures the bar's zone on its own thread, but only while a hold needs it.</summary>
sealed class BarWatcher : IDisposable
{
    private const int CloseMargin = 60;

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

    /// <param name="clock">The clock that hold times are measured with.</param>
    public BarWatcher(Stopwatch clock)
    {
        _clock = clock;
        ShotLog.Start();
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
        var pictures = ShotLog.KeepsPictures ? new List<Frame>() : null;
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
            run.IsFollowing = reader.Position(now) is not null;
            if (run.FinishedAt is null) run.ReleaseAt = reader.FullAt - bar.EarlyMs;
            Thread.Sleep(1);
        }

        ShotLog.Write(run, seen, pictures);
    }
}
