/// <summary>
/// Reads a bar that fills with white from left to right, up to a green end. The green end is there from the
/// start, so it shows where the bar is and how far the white still has to go. The game leaves the green out of
/// some shots. The bar is then recognized by its dark empty part.
/// </summary>
sealed class SideBarReader(Bar bar) : IBarReader
{
    private const double LostMs = 200;
    private const double OutOfSightMs = 50; // The whole zone is searched again after this.
    private const double StalledMs = 150; // Something that has not risen for this long is probably scenery.
    private const double MaxMove = 60;    // Pixels between two pictures, plus one more for every millisecond.
    private const int MinSamples = 5;
    private const int Full = 1000;       // Samples are in thousandths, because the bar changes size on screen.

    // Recorded shots all speed up the same way: the filled part grows with time to the power of about 1.2,
    // whatever the speed of the shot.
    private const double SpeedUp = 1.2;
    private const double FitMs = 220;
    private const double MaxMisfit = 0.06; // How far, as a part of the bar, the oldest reading may be off the line.
    private const double MaxMisshape = 0.35; // How much its length for its height may differ from setup.
    private const double MaxLengthChange = 0.08;
    private const double OddMs = 150;     // A bar that has been the wrong length for this long is another one.
    private const int Drop = 250;         // Falling this far back means that another shot has begun.

    private const double MinSpeed = 0.0006; // The slowest shot filled about twice as much of the bar per millisecond.
    private const int StoppedBelow = 800;   // A real bar never stands still before this.
    private const double StandingMs = 60;

    // One that is there right away, or is already too full for that time, belongs to another shot or player.
    private const double SoonestMs = 45;
    private const double FastestMs = 250; // The fastest shot took about 270 ms to fill.

    private const int RowSlack = 3;
    private const int MinFill = 4;
    private const int Outline = 2; // The dark line around the bar, which never fills.

    // Paint and lights on the court can look like a bar too, so everything that might be one is followed separately.
    private readonly List<Track> _tracks = [];
    private double _now;
    private double? _startedAt;

    private sealed class Track(bool hasGreen)
    {
        public bool HasGreen => hasGreen;
        public readonly List<(double Time, int Height)> Samples = [];
        public (int Right, int Middle) End;
        public int Length;
        public int OddLengths;
        public double? OddSince;
        public double LastSeen;
        public int Risen => Samples.Count == 0 ? 0 : Samples[^1].Height - Samples[0].Height;
        public bool IsBar => Samples.Count >= MinSamples && Risen >= MinSpeed * Full * (Samples[^1].Time - Samples[0].Time);
    }

    private bool IsOurs(Track track) => track.Samples.Count > 0
        && track.Samples[0].Time - _startedAt is >= SoonestMs and var after
        && track.Samples[0].Height <= Full * (after - SoonestMs) / FastestMs;

    // A window or a wall that looked like a rising bar for a moment must not keep the real one from being found.
    private bool IsStanding(Track track) => track.Samples.Count > 0 && track.Samples[^1].Height < StoppedBelow
        && _now - track.Samples[^1].Time > StandingMs && _now - track.LastSeen <= StandingMs;

    private Track? Best => _tracks.Where(t => IsOurs(t) && !IsStanding(t)).OrderByDescending(t => t.IsBar && _now - t.LastSeen <= LostMs)
        .ThenByDescending(t => t.HasGreen).ThenByDescending(t => t.Risen).FirstOrDefault();

    public double? FullAt
    {
        get
        {
            if (Best is not { IsBar: true, Samples: var samples }) return null;

            // Undoing the speeding up turns the rise into a straight line, which is easy to continue.
            var recent = samples.Where(s => s.Time >= samples[^1].Time - FitMs)
                .Select(s => (s.Time, Height: Math.Pow(s.Height / (double)Full, 1 / SpeedUp))).ToList();

            // The first readings can be wrong while the bar fades in, which would bend the line.
            while (recent.Count >= MinSamples)
            {
                var (start, rate) = FitLine(recent.Skip(1).ToList());
                if (Math.Abs(start + rate * recent[0].Time - recent[0].Height) <= MaxMisfit) break;
                recent.RemoveAt(0);
            }

            var (offset, speed) = FitLine(recent);
            return speed > 0 ? (1 - offset) / speed : null;
        }
    }

    private static (double Offset, double Speed) FitLine(List<(double Time, double Height)> samples)
    {
        double time = samples.Average(s => s.Time), height = samples.Average(s => s.Height);
        double speed = samples.Sum(s => (s.Time - time) * (s.Height - height)) / samples.Sum(s => (s.Time - time) * (s.Time - time));
        return (height - speed * time, speed);
    }

    public bool MayBeRising => _tracks.Any(t => t.Samples.Count >= 3 && IsOurs(t) && IsRising(t, _now));

    // Only something that rose like a bar is worth following closely, because nothing else is seen meanwhile.
    public (int Left, int Bottom)? Position(double nowMs) =>
        Best is { IsBar: true } t && nowMs - t.LastSeen <= OutOfSightMs
            ? (t.End.Right - bar.Width, t.End.Middle + bar.Height / 2) : null;

    private static bool IsRising(Track track, double nowMs) =>
        track.Samples.Count > 0 && nowMs - track.Samples[^1].Time <= StalledMs;

    public int? Length => Best is { IsBar: true } best ? best.Length : null;

    public (IReadOnlyList<(double Time, int Height)> Samples, double FullHeight)? Seen =>
        Best is { IsBar: true } best ? (best.Samples, Full) : null;

    public void Add(Frame frame)
    {
        _now = frame.TimeMs;
        _startedAt ??= _now;
        foreach (var t in _tracks)
        {
            bool stands = _now - t.LastSeen < StalledMs && t.Samples.Count > 0 && t.Samples[^1].Height < StoppedBelow;
            if (!IsRising(t, _now) && (!t.IsBar || stands)) t.Samples.Clear();
        }
        var followed = new HashSet<Track>();
        // Tallest first: a thin green end can fall apart into pieces, and one bar must not be followed twice.
        foreach (var end in FindGreenEnds(frame, (int)(bar.Height * Bar.MinScale), (int)(bar.Height * Bar.MaxScale))
            .OrderByDescending(e => e.Height))
        {
            // The bar grows as it comes closer to the camera, but it keeps its shape.
            int length = bar.Width * end.Height / bar.Height;
            if (FindFill(frame, end.Right, end.Middle, end.Height, length, (int)(length * MaxMisshape)) is not { } fill) continue;
            Assign(end.Right, end.Middle, fill.Start, fill.Front, true);
        }

        foreach (var plain in FindPlainBars(frame)) Assign(plain.Right, plain.Middle, plain.Start, plain.Front, false);

        void Assign(int right, int middle, int start, int front, bool hasGreen)
        {
            var at = (Right: frame.Left + right, Middle: frame.Top + middle);
            double Distance(Track t) => Math.Max(Math.Abs(t.End.Right - at.Right), Math.Abs(t.End.Middle - at.Middle));

            if (followed.Any(t => Distance(t) <= bar.Height)) return;
            var track = _tracks.Where(t => t.HasGreen == hasGreen && !followed.Contains(t) && Distance(t) <= MaxMove + _now - t.LastSeen)
                .MinBy(Distance);
            if (track is null) _tracks.Add(track = new Track(hasGreen));
            followed.Add(track);
            Follow(track, at, right - start, front - start);
        }
    }

    /// <summary>
    /// Bars without a green end: white that stops sharply at a dark part, together as long as the bar, thin at
    /// the left and as high as the bar at the right. Right is where the white ends when the bar is full.
    /// </summary>
    private List<(int Start, int Front, int Right, int Middle)> FindPlainBars(Frame frame)
    {
        const int minDark = 5, minStartHeight = 11;
        int minLength = (int)(bar.Width * Bar.MinScale), maxLength = (int)(bar.Width * Bar.MaxScale);
        int maxHeight = (int)(bar.Height * Bar.MaxScale);
        var found = new List<(int Start, int Front, int Right, int Middle)>();

        for (int y = 1; y < frame.Height - 1; y++)
        {
            for (int x = MinFill + 1; x < frame.Width - minDark; x++)
            {
                if (!IsDark(frame, x + 1, y) || !IsWhite(frame, x - 1, y) || IsWhite(frame, x, y)) continue;

                int start = x, right = x + 1;
                while (start > 0 && x - start <= maxLength && IsWhite(frame, start - 1, y)) start--;
                while (right < frame.Width && right - start <= maxLength && IsDark(frame, right, y)) right++;
                if (x - start < MinFill || right - x < minDark || right - start < minLength || right - start > maxLength) continue;

                int High(int column, Func<Frame, int, int, bool> matches, out int top)
                {
                    int bottom = top = y;
                    while (top > 0 && y - top <= maxHeight && matches(frame, column, top - 1)) top--;
                    while (bottom < frame.Height - 1 && bottom - y <= maxHeight && matches(frame, column, bottom + 1)) bottom++;
                    return bottom - top + 1;
                }

                double usual = bar.Height * (right - start) / (double)bar.Width;
                if (High(start + 1, (f, column, row) => IsSameWhite(f, column, row, y), out _) > Math.Max(minStartHeight, usual * 0.6)) continue;
                int height = High(right - 4, IsDark, out int upper);
                if (Math.Abs(height - usual) > usual * MaxMisshape) continue;

                // A green end belongs to the bar. Stopping before it would let go too early.
                while (right < frame.Width && right - start <= maxLength && IsGreen(frame.Pixels[y * frame.Width + right])) right++;

                int middle = upper + height / 2;
                if (Math.Abs(middle - y) <= RowSlack) found.Add((start, x, right - Outline, middle));
            }
        }

        // The row through the middle shows the whole length.
        return found.OrderByDescending(f => f.Right - f.Start).ToList();
    }

    private void Follow(Track track, (int Right, int Middle) at, int length, int white)
    {
        var samples = track.Samples;
        track.End = at;
        track.LastSeen = _now;

        // Its length is steady during a shot. While it fades in, faint parts can make it look shorter.
        if (Math.Abs(length - track.Length) > MaxLengthChange * track.Length)
        {
            if (track.IsBar && _now - (track.OddSince ??= _now) <= OddMs)
            {
                // Its left tip was misread. How far the white still has to go shows how full a known bar is.
                int full = Full * (track.Length - (length - white)) / track.Length;
                if (full > samples[^1].Height && full <= samples[^1].Height + Drop) samples.Add((_now, full));
                return;
            }
            if (samples.Count > 0 && !track.IsBar && ++track.OddLengths < 3) return;
            samples.Clear();
        }
        track.Length = length;
        track.OddLengths = 0;
        track.OddSince = null;

        // The white shrinks again once the moment has passed, so only a rise counts.
        int filled = Full * white / length;
        // A bar left over from the shot before must not hide the new one, though.
        if (samples.Count > 0 && filled < samples[^1].Height - Drop) samples.Clear();
        // While a bar fades in, its first readings can be too high, which would make it look like somebody else's.
        if (!track.IsBar && samples.Count > 0 && filled < samples[0].Height) samples.Clear();
        if (samples.Count == 0 || filled > samples[^1].Height) samples.Add((_now, filled));
    }

    /// <summary>Finds the bar inside a roughly drawn box. Null if there is none of this kind.</summary>
    public static (int Left, int Top, int Width, int Height)? Trim(Frame frame, int left, int top, int width, int height)
    {
        foreach (var end in FindGreenEnds(frame, 8, 80))
        {
            if (end.Right < left || end.Right > left + width || end.Middle < top || end.Middle > top + height) continue;

            int most = end.Right - Math.Max(0, left), length = (most + Bar.MinHeight) / 2;
            if (most <= Bar.MinHeight || FindFill(frame, end.Right, end.Middle, end.Height, length, most - length) is not { } fill) continue;
            return (fill.Start, end.Middle - end.Height / 2, end.Right - fill.Start, end.Height);
        }
        return null;
    }

    /// <summary>Upright green blocks of about the right height. Right is the first column after the block.</summary>
    private static List<(int Right, int Middle, int Height)> FindGreenEnds(Frame frame, int minHeight, int maxHeight)
    {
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
            found.Add((last.X + 1, (last.Top + last.Bottom) / 2, last.Bottom - last.Top));
        }
        return found;
    }

    /// <summary>
    /// The white that starts about one bar length left of the green end. Front is the first column it has not
    /// reached. Null if there is no such white, so the green belongs to something else.
    /// </summary>
    private static (int Start, int Front)? FindFill(Frame frame, int right, int middle, int height, int length, int slack)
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
                if (more > 3 || !IsBarShaped(frame, x, front, right, y, height)) continue;
                if (best is not { } b || front - x > b.Front - b.Start) best = (x, front);
            }
        }
        return best;
    }

    /// <summary>
    /// Whether the white is as thin as a bar's: about a third of the green end's height at the start, and widening
    /// up to that height. A pale wall or snow beside a green light is much taller.
    /// </summary>
    private static bool IsBarShaped(Frame frame, int start, int front, int right, int y, int height)
    {
        const double startPart = 0.5, growth = 0.8; // Real bars stay below about 0.3 and 0.8.
        const int edge = 2;

        for (int quarter = 0; quarter <= 4; quarter++)
        {
            int x = Math.Clamp(start + (front - start) * quarter / 4, start + 1, Math.Max(start + 1, front - edge));
            double most = height * (startPart + growth * (x - start) / (right - start)) + 1;
            int top = y, bottom = y;
            while (top > 0 && bottom - top < most && IsSameWhite(frame, x, top - 1, y)) top--;
            while (bottom < frame.Height - 1 && bottom - top < most && IsSameWhite(frame, x, bottom + 1, y)) bottom++;
            if (bottom - top + 1 > most) return false;
        }
        return true;
    }

    private static bool IsDark(Frame frame, int x, int y)
    {
        int c = frame.Pixels[y * frame.Width + x];
        return Math.Max(c >> 16 & 255, Math.Max(c >> 8 & 255, c & 255)) <= 115;
    }

    /// <summary>
    /// Whether this is white like the row from. The thin outline of the bar looks almost white in front of snow,
    /// but it is still darker than the bar, which keeps the two apart.
    /// </summary>
    private static bool IsSameWhite(Frame frame, int x, int y, int from)
    {
        const double darker = 0.8;
        return IsWhite(frame, x, y) && Darkest(frame, x, y) >= darker * Darkest(frame, x, from);
    }

    private static int Darkest(Frame frame, int x, int y)
    {
        int c = frame.Pixels[y * frame.Width + x];
        return Math.Min(c >> 16 & 255, Math.Min(c >> 8 & 255, c & 255));
    }

    private static bool IsWhite(Frame frame, int x, int y)
    {
        int c = frame.Pixels[y * frame.Width + x], r = c >> 16 & 255, g = c >> 8 & 255, b = c & 255;
        return Math.Min(r, Math.Min(g, b)) >= 130 && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) <= 70;
    }

    // The green end can be a single dark column, because defenders make it narrower.
    private static bool IsGreen(int c)
    {
        int r = c >> 16 & 255, g = c >> 8 & 255, b = c & 255;
        return g >= 70 && g - r >= 45 && g - b >= 45;
    }
}
