using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>Whether a Variable hold let go at the right moment. Says nothing about whether the shot went in.</summary>
enum LogResult
{
    None, Hit, Early, Late, NoBar,

    /// <summary>Something that looked like a bar stopped far from its end, so it probably was none.</summary>
    Unclear,

    /// <summary>Another press took over before a bar showed up.</summary>
    Replaced,
}

/// <summary>What one press turned into.</summary>
/// <param name="PressMs">How long the finger was down, or null if it was still down at the end.</param>
/// <param name="HeldMs">How long the output was held, or null if the program was closed first.</param>
/// <param name="BarPercent">How full the bar was when it stopped.</param>
sealed record LogEntry(DateTime Time, string Input, HoldMode Mode, double? PressMs, double? HeldMs, LogResult Result, double? BarPercent = null);

/// <summary>A small log of the holds since the program started. Cleared at every start and stop.</summary>
static class SessionLog
{
    public const int MaxEntries = 500;

    private static readonly string FilePath = AppFiles.At("session.log");
    private static readonly JsonSerializerOptions Options = new() { Converters = { new JsonStringEnumConverter() } };

    private static readonly object Lock = new();
    private static readonly LinkedList<LogEntry> Entries = new();
    private static Task _writing = Task.CompletedTask;
    private static int _linesInFile;
    private static int _version;

    /// <summary>Changes with every entry, so that a table knows when to look again.</summary>
    public static int Version => Volatile.Read(ref _version);

    /// <summary>All entries, the newest first.</summary>
    public static IReadOnlyList<LogEntry> Newest()
    {
        lock (Lock) return Entries.Reverse().ToList();
    }

    /// <summary>Never waits for the disk, because holds are being timed meanwhile.</summary>
    public static void Add(LogEntry entry)
    {
        lock (Lock)
        {
            Entries.AddLast(entry);
            if (Entries.Count > MaxEntries) Entries.RemoveFirst();
            _writing = _writing.ContinueWith(_ => Write(entry), TaskScheduler.Default);
        }
        Interlocked.Increment(ref _version);
    }

    /// <summary>Forgets everything. Called at every start and stop, and by the user.</summary>
    public static void Clear()
    {
        const int longestMs = 1000;
        Task clearing;
        lock (Lock)
        {
            Entries.Clear();
            clearing = _writing = _writing.ContinueWith(_ =>
            {
                _linesInFile = 0;
                TryFile(() => File.Delete(FilePath));
            }, TaskScheduler.Default);
        }
        Interlocked.Increment(ref _version);
        clearing.Wait(longestMs);
    }

    private static void Write(LogEntry entry)
    {
        // Now and then, the file starts over with what is still kept.
        if (_linesInFile >= 2 * MaxEntries)
        {
            var kept = Newest().Reverse().Select(Line).ToList();
            TryFile(() => File.WriteAllLines(FilePath, kept));
            _linesInFile = kept.Count;
            return;
        }
        TryFile(() => File.AppendAllText(FilePath, Line(entry) + Environment.NewLine));
        _linesInFile++;
    }

    private static string Line(LogEntry entry) => JsonSerializer.Serialize(entry, Options);

    private static void TryFile(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The table still has everything.
        }
    }

    /// <summary>Tells from the bar's readings whether the button was let go at the right moment.</summary>
    /// <param name="heldMs">When the button was let go, on the clock of the readings.</param>
    public static LogResult Judge(IReadOnlyList<(double Time, int Height)> samples, double fullHeight, double? heldMs)
    {
        // The game stops the bar on release. Below this it had not reached its end. A bar that was full for longer
        // than a few pictures before the release was missed.
        const double fullAt = 0.96, clearFrom = 0.85, longestFullMs = 60;
        if (samples.Count == 0) return LogResult.NoBar;
        if (heldMs is not { } releasedAt) return LogResult.None;
        foreach (var (time, height) in samples)
            if (height >= fullAt * fullHeight) return releasedAt - time > longestFullMs ? LogResult.Late : LogResult.Hit;
        return samples[^1].Height >= clearFrom * fullHeight ? LogResult.Early : LogResult.Unclear;
    }
}