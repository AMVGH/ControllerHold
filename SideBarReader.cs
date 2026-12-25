/// <summary>Reads the bar in pictures of its zone and predicts when it is full.</summary>
interface IBarReader
{
    void Add(Frame frame);

    /// <summary>When the bar is expected to be full, or null while that is unknown.</summary>
    double? FullAt { get; }

    /// <summary>Whether something may be the bar, though that is not sure yet.</summary>
    bool MayBeRising { get; }

    /// <summary>The bar's left and bottom edges if it was just seen, or null.</summary>
    (int Left, int Bottom)? Position(double nowMs);

    /// <summary>What the bar did in this hold, for the shot log. Null if no bar was found.</summary>
    (IReadOnlyList<(double Time, int Height)> Samples, double FullHeight)? Seen { get; }
}

/// <summary>
/// Reads a bar that fills with white from left to right, up to a green end. The green end is there from the
/// start, so it shows where the bar is and how far the white still has to go.
/// </summary>
sealed class SideBarReader(Bar bar) : IBarReader
{
    private const double LostMs = 200;
    private const double StalledMs = 150; // Something that has not risen for this long is probably scenery.
    private const double MaxMove = 60;    // Pixels between two pictures, plus one more for every millisecond.
    private const int MinSamples = 5;
    private const int Full = 1000;       // Samples are in thousandths, because the bar changes size on screen.

    // Recorded shots all speed up the same way: the filled part grows with time to the power of about 1.2,
    // whatever the speed of the shot.
    private const double SpeedUp = 1.2;
    private const double FitMs = 220;
    private const double MaxResize = 0.4; // How much the bar's size may differ from setup. It changes with the camera.
    private const double MaxLengthChange = 0.08;
    private const int Drop = 250;         // Falling this far back means that another shot has begun.

    private const int RowSlack = 3;
    private const int MinFill = 4;

    // Paint on the court can look like a bar too, so everything that might be one is followed separately.
    private readonly List<Track> _tracks = [];
    private double _now;

    private sealed class Track
    {
        public readonly List<(double Time, int Height)> Samples = [];
        public (int Right, int Middle) End;
        public int Length;
        public int OddLengths;
        public double LastSeen;
        public bool IsBar => Samples.Count >= MinSamples;
    }

    private Track? Best => _tracks.OrderByDescending(t => t.IsBar && _now - t.LastSeen <= LostMs)
        .ThenByDescending(t => t.Samples.Count).FirstOrDefault();

    public double? FullAt
    {
        get
        {
            if (Best is not { IsBar: true, Samples: var samples }) return null;

            // Undoing the speeding up turns the rise into a straight line, which is easy to continue.
            var recent = samples.Where(s => s.Time >= samples[^1].Time - FitMs)
                .Select(s => (s.Time, Height: Math.Pow(s.Height / (double)Full, 1 / SpeedUp))).ToList();
            double time = recent.Average(s => s.Time), height = recent.Average(s => s.Height);
            double speed = recent.Sum(s => (s.Time - time) * (s.Height - height)) / recent.Sum(s => (s.Time - time) * (s.Time - time));
            return speed > 0 ? time + (1 - height) / speed : null;
        }
    }

    public bool MayBeRising => _tracks.Any(t => IsRising(t, _now));

    // Only something that rose like a bar is worth following closely, because nothing else is seen meanwhile.
    public (int Left, int Bottom)? Position(double nowMs) =>
        Best is { IsBar: true } t && nowMs - t.LastSeen <= LostMs
            ? (t.End.Right - bar.Width, t.End.Middle + bar.Height / 2) : null;

    private static bool IsRising(Track track, double nowMs) =>
        track.Samples.Count > 0 && nowMs - track.Samples[^1].Time <= StalledMs;

    public (IReadOnlyList<(double Time, int Height)> Samples, double FullHeight)? Seen =>
        Best is { IsBar: true } best ? (best.Samples, Full) : null;

    public void Add(Frame frame)
    {
        _now = frame.TimeMs;
        foreach (var t in _tracks) if (!t.IsBar && !IsRising(t, _now)) t.Samples.Clear();
        var followed = new HashSet<Track>();
        foreach (var end in FindGreenEnds(frame, (int)(bar.Height * (1 - MaxResize)), (int)(bar.Height * (1 + MaxResize))))
        {
            if (FindFill(frame, end.Right, end.Middle, bar.Width, (int)(bar.Width * MaxResize)) is not { } fill) continue;
            var at = (Right: frame.Left + end.Right, Middle: frame.Top + end.Middle);
            double Distance(Track t) => Math.Max(Math.Abs(t.End.Right - at.Right), Math.Abs(t.End.Middle - at.Middle));

            var track = _tracks.Where(t => !followed.Contains(t) && Distance(t) <= MaxMove + _now - t.LastSeen).MinBy(Distance);
            if (track is null) _tracks.Add(track = new Track());
            followed.Add(track);
            Follow(track, at, end.Right - fill.Start, fill.Front - fill.Start);
        }
    }

    private void Follow(Track track, (int Right, int Middle) at, int length, int white)
    {
        var samples = track.Samples;
        track.End = at;
        track.LastSeen = _now;

        // Its length is steady during a shot. While it fades in, faint parts can make it look shorter.
        if (Math.Abs(length - track.Length) > MaxLengthChange * track.Length)
        {
            if (samples.Count > 0 && ++track.OddLengths < 3) return;
            samples.Clear();
        }
        track.Length = length;
        track.OddLengths = 0;

        // The white shrinks again once the moment has passed, so only a rise counts.
        int filled = Full * white / length;
        // A bar left over from the shot before must not hide the new one, though.
        if (samples.Count > 0 && filled < samples[^1].Height - Drop) samples.Clear();
        if (samples.Count == 0 || filled > samples[^1].Height) samples.Add((_now, filled));
    }

    /// <summary>Finds the bar inside a roughly drawn box. Null if there is none of this kind.</summary>
    public static (int Left, int Top, int Width, int Height)? Trim(Frame frame, int left, int top, int width, int height)
    {
        foreach (var end in FindGreenEnds(frame, 8, 80))
        {
            if (end.Right < left || end.Right > left + width || end.Middle < top || end.Middle > top + height) continue;

            int most = end.Right - Math.Max(0, left), length = (most + Bar.MinHeight) / 2;
            if (most <= Bar.MinHeight || FindFill(frame, end.Right, end.Middle, length, most - length) is not { } fill) continue;
            return (fill.Start, end.Middle - end.Height / 2, end.Right - fill.Start, end.Height);
        }
        return null;
    }

    /// <summary>Upright green blocks of about the right height. Right is the first column after the block.</summary>
    private static List<(int Right, int Middle, int Height)> FindGreenEnds(Frame frame, int minHeight, int maxHeight)
    {
        const int minWidth = 2;
        var found = new List<(int Right, int Middle, int Height)>();
        var length = new int[frame.Width];
        var columns = new List<(int X, int Top, int Bottom)>();
        var blocks = new List<((int X, int Top, int Bottom) First, (int X, int Top, int Bottom) Last)>();

        for (int y = 0; y <= frame.Height; y++)
        {
            for (int x = 0; x < frame.Width; x++)
            {
                if (y < frame.Height && IsGreen(frame.Pixels[y * frame.Width + x])) length[x]++;
                else if (length[x] > 0)
                {
                    if (length[x] >= minHeight && length[x] <= maxHeight) columns.Add((x, y - length[x], y));
                    length[x] = 0;
                }
            }
        }

        // Neighboring columns of about the same height belong to one block.
        foreach (var column in columns.OrderBy(c => c.X))
        {
            int i = blocks.FindIndex(b => b.Last.X == column.X - 1
                && Math.Abs(b.Last.Top - column.Top) <= 3 && Math.Abs(b.Last.Bottom - column.Bottom) <= 3);
            if (i < 0) blocks.Add((column, column));
            else blocks[i] = (blocks[i].First, column);
        }

        foreach (var (first, last) in blocks)
        {
            if (last.X - first.X + 1 < minWidth) continue;
            found.Add((last.X + 1, (last.Top + last.Bottom) / 2, last.Bottom - last.Top));
        }
        return found;
    }

    /// <summary>
    /// The white that starts about one bar length left of the green end. Front is the first column it has not
    /// reached. Null if there is no such white, so the green belongs to something else.
    /// </summary>
    private static (int Start, int Front)? FindFill(Frame frame, int right, int middle, int length, int slack)
    {
        // The bar is thin at its start, and its middle is only roughly known from the green end.
        (int Start, int Front)? best = null;
        for (int y = Math.Max(0, middle - RowSlack); y <= Math.Min(frame.Height - 1, middle + RowSlack); y++)
        {
            for (int x = Math.Max(1, right - length - slack); x <= right - length + slack && x < right; x++)
            {
                if (!IsWhite(frame, x, y) || IsWhite(frame, x - 1, y)) continue;
                int front = x;
                while (front < right && IsWhite(frame, front, y)) front++;
                if (front - x < MinFill) continue;

                // Beyond the front there is only the empty part. More white means this is scenery.
                int more = 0;
                for (int i = front + 2; i < right - 1; i++) if (IsWhite(frame, i, y)) more++;
                if (more > 3) continue;
                if (best is not { } b || front - x > b.Front - b.Start) best = (x, front);
            }
        }
        return best;
    }
    private static bool IsWhite(Frame frame, int x, int y)
    {
        int c = frame.Pixels[y * frame.Width + x], r = c >> 16 & 255, g = c >> 8 & 255, b = c & 255;
        return Math.Min(r, Math.Min(g, b)) >= 130 && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) <= 70;
    }

    private static bool IsGreen(int c)
    {
        int r = c >> 16 & 255, g = c >> 8 & 255, b = c & 255;
        return g >= 100 && g - r >= 45 && g - b >= 45;
    }
}
