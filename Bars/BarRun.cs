using System.Collections.Concurrent;

/// <summary>Watches the bar during one hold.</summary>
sealed class BarRun(Bar bar, double startedAt, double endsAt, string name)
{
    private readonly object _lock = new();
    private double? _releaseAt;
    private double? _finishedAt;
    private volatile bool _mayBeRising;
    private volatile bool _isFollowing;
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

    /// <summary>Whether a rising bar is in sight right now.</summary>
    public bool IsFollowing
    {
        get => _isFollowing;
        set => _isFollowing = value;
    }

    /// <summary>Whether another press came before any bar showed up for this one.</summary>
    public bool IsReplaced
    {
        get => _isReplaced;
        set => _isReplaced = value;
    }

    /// <summary>Whether this press made another button let go.</summary>
    public bool Replaces { get; set; }

    /// <summary>When the same button was pressed again during the hold, which did nothing.</summary>
    public ConcurrentQueue<double> IgnoredPresses { get; } = new();

    /// <summary>When to let go, or null while the bar has not been read.</summary>
    public double? ReleaseAt
    {
        get { lock (_lock) return _releaseAt; }
        set { lock (_lock) _releaseAt = value; }
    }
}
