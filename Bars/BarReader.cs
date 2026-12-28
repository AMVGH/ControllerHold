/// <summary>Finds the rising bar in a series of pictures of its zone and predicts when it is full.</summary>
sealed class BarReader : IBarReader
{
    private const int Tolerance = 38;    // Largest difference per color channel that still matches.
    private const int ThinTolerance = 100; // A thin bar blends with its outline as it moves between pixels.
    private const int ThinWidth = 3;
    private const int EdgeReach = 3;     // How many pixels beside the bar its dark outline may start.
    private const int EdgeChange = 50;   // A larger color change along the outline means it has ended.
    private const double LostMs = 200;
    private const int EdgeSlack = 2;     // Pixels that neighboring columns may differ at either end.
    private const int MinRun = 3;
    private const int MinSamples = 4;
    private const double MinGrowth = 0.12;
    private const double MaxStart = 0.5;
    private const double MaxStep = 0.35;
    private const int FitSamples = 10;
    private const int MinMeasures = 4;
    private const double PauseMs = 100;  // The bar never stands still this long while it rises.
    private const double GoneMs = 600;   // How long the bar may be covered before it counts as gone.
    private const double MaxScale = 1.25; // How much larger or smaller than at setup the bar may be. Real shots stay within 1.1.
    private const int SteadySamples = 5;
    private const double MaxUneven = 0.04; // How far a real bar strays from a steady rise, as a part of its height.
    private const int LikelySamples = 7;
    private const double LikelyGrowth = 0.35;

    private readonly int _barWidth;
    private readonly int _barHeight;
    private readonly int? _edgeMax;
    private readonly int _moveSlack;     // Pixels the bar may move between two pictures.
    private readonly bool[] _matches = new bool[1 << 15];
    private readonly List<Track> _tracks = [];

    public BarReader(Bar bar)
    {
        _barWidth = bar.Width;
        _barHeight = bar.Height;
        _edgeMax = bar.EdgeMax;
        _moveSlack = Math.Max(8, bar.Height / 4);
        int tolerance = bar.EdgeMax is not null && bar.Width <= ThinWidth ? ThinTolerance : Tolerance;

        // One lookup per pixel is much faster than comparing with every color.
        for (int i = 0; i < _matches.Length; i++)
        {
            int r = (i >> 10 << 3) + 4, g = ((i >> 5 & 31) << 3) + 4, b = ((i & 31) << 3) + 4;
            _matches[i] = bar.Colors.Any(c => Distance(c, r << 16 | g << 8 | b) <= tolerance);
        }
    }

    /// <summary>Whether something may be the bar, though it has not risen enough to be sure.</summary>
    public bool MayBeRising => _tracks.Any(t => t.Samples.Count >= 3 && t.Growth >= MinGrowth / 3 * _barHeight);

    /// <summary>When the bar is expected to be full, or null while that is unknown.</summary>
    public double? FullAt => Best() is { } t && IsSteady(t.Samples, SteadySamples) ? PredictFull(t.Samples, FullHeight(t) ?? _barHeight) : null;

    /// <summary>Where the rising bar was just seen, or null if it is not in sight.</summary>
    public (int Left, int Bottom)? Position(double nowMs) =>
        Best() is { } t && (IsBar(t) || _edgeMax is null) && nowMs - t.LastTime <= LostMs ? (t.Left, t.Bottom) : null;

    public void Add(Frame frame)
    {
        _tracks.RemoveAll(t => !IsBar(t) && frame.TimeMs - t.LastTime > LostMs);
        foreach (var found in FindBars(frame))
        {
            int? outline = _edgeMax is null ? null : OutlineHeight(frame, found);
            var track = _tracks
                .Where(t => t.LastTime < frame.TimeMs
                    && frame.TimeMs - t.LastTime <= LostMs
                    && Math.Abs(t.Left - found.Left) <= _moveSlack && Math.Abs(t.Bottom - found.Bottom) <= _moveSlack
                    && found.Height >= t.Height - 2 * EdgeSlack && found.Height <= t.Height + MaxStep * _barHeight)
                .MinBy(t => Math.Abs(t.Left - found.Left) + Math.Abs(t.Bottom - found.Bottom) + Math.Abs(t.Height - found.Height));
            track ??= FindCovered(found, outline, frame.TimeMs);
            if (track is null)
            {
                // The bar always starts out low. Anything first seen tall is something else.
                if (found.Height > MaxStart * _barHeight) continue;
                _tracks.Add(track = new Track { FirstHeight = found.Height });
            }
            track.Height = found.Height;
            track.Left = found.Left;
            track.Bottom = found.Bottom;
            track.LastTime = frame.TimeMs;
            if (outline is { } full) track.FullHeights.Add(full);

            // Several pictures can show the same game frame. Only the first one tells the time.
            if (track.Samples.Count == 0 || found.Height > track.Samples[^1].Height)
            {
                // Something that stood still until now was scenery in the spot where the bar has appeared.
                if (track.Samples.Count > 0 && frame.TimeMs - track.Samples[^1].Time > PauseMs && !IsBar(track))
                {
                    track.Samples.Clear();
                    track.FirstHeight = found.Height;
                }
                track.Samples.Add((frame.TimeMs, found.Height));
            }
        }
    }

    /// <summary>The bar, if this is it coming back into view after something covered it.</summary>
    private Track? FindCovered((int Left, int Bottom, int Height) found, int? outline, double timeMs) =>
        outline is not { } size ? null : _tracks.Find(t => IsBar(t) && t.LastTime < timeMs
            && timeMs - t.LastTime <= GoneMs
            && Math.Abs(t.Left - found.Left) <= 4 * _moveSlack && Math.Abs(t.Bottom - found.Bottom) <= 4 * _moveSlack
            && found.Height >= t.Height - 2 * EdgeSlack
            && FullHeight(t) is { } full && Math.Abs(size - full) <= full * 0.06);

    /// <summary>The bar, or null while it has not been found.</summary>
    private Track? Best()
    {
        return _tracks.Where(IsBar).MaxBy(t => (t.LastTime, t.Growth))
            ?? _tracks.Where(IsLikelyBar).MaxBy(t => (t.LastTime, t.Growth));
    }

    /// <summary>
    /// Whether a track is probably the bar although it has no outline, or none that can be measured, as happens
    /// in front of dark scenery. It must then rise further, and steadily.
    /// </summary>
    private bool IsLikelyBar(Track t) =>
        t.Growth >= LikelyGrowth * _barHeight && t.Height <= _barHeight * 1.1 && IsSteady(t.Samples, LikelySamples);

    /// <summary>Whether the newest samples lie close to a straight line.</summary>
    private bool IsSteady(List<(double Time, int Height)> samples, int needed)
    {
        if (samples.Count < needed) return false;
        var recent = samples.TakeLast(Math.Max(needed, FitSamples)).ToList();
        var (time, height, speed) = FitLine(recent);
        double uneven = Math.Sqrt(recent.Average(s => Math.Pow(s.Height - height - speed * (s.Time - time), 2)));
        return speed > 0 && uneven <= Math.Max(1.5, MaxUneven * _barHeight);
    }

    private static (double Time, double Height, double Speed) FitLine(List<(double Time, int Height)> samples)
    {
        double time = samples.Average(s => s.Time), height = samples.Average(s => s.Height);
        double spread = samples.Sum(s => (s.Time - time) * (s.Time - time));
        return (time, height, samples.Sum(s => (s.Time - time) * (s.Height - height)) / spread);
    }

    /// <summary>
    /// Whether a track has risen enough to be the bar. White edges in moving scenery can seem to rise too, so a
    /// bar with an outline must also have shown an outline of a steady size.
    /// </summary>
    private bool IsBar(Track t) => t.Samples.Count >= MinSamples && t.Growth >= MinGrowth * _barHeight
        && _edgeMax is not null && FullHeight(t) >= t.Height - EdgeSlack;

    /// <summary>What the bar did in this hold, for the shot log. Null if no bar was found.</summary>
    public int? Length => Seen is { } seen ? (int)seen.FullHeight : null;

    public (IReadOnlyList<(double Time, int Height)> Samples, double FullHeight)? Seen =>
        Best() is { } t ? (t.Samples, FullHeight(t) ?? _barHeight) : null;

    /// <summary>
    /// The bar's full height in this hold, or null until its outline has been measured the same way several
    /// times. It differs from setup because the camera's distance changes the bar's size on screen.
    /// </summary>
    private double? FullHeight(Track track)
    {
        if (track.FullHeights.Count < MinMeasures) return null;

        // Scenery behind the bar spoils some measurements, so take the height that most others agree with.
        var agreeing = track.FullHeights.Distinct()
            .Select(h => track.FullHeights.Where(other => Math.Abs(other - h) <= Math.Max(2, h * 0.02)).ToList())
            .MaxBy(group => group.Count)!;
        return agreeing.Count >= MinMeasures && agreeing.Count >= track.FullHeights.Count * 0.25 ? agreeing.Average() : null;
    }

    /// <summary>How tall the outline around a partly filled bar is, or null if its top is unclear.</summary>
    private int? OutlineHeight(Frame frame, (int Left, int Bottom, int Height) found)
    {
        int bottom = found.Bottom - frame.Top, top = bottom - found.Height;
        int left = found.Left - frame.Left, right = left + _barWidth - 1;
        int highest = Math.Max(0, bottom - (int)(_barHeight * MaxScale));

        // Above the fill, the outline is a dark line on each side with lighter scenery beyond it.
        int end = top, missing = 0;
        for (int y = top - 1; y >= highest && missing <= EdgeSlack; y--)
        {
            if (IsOutlined(frame, left, right, y)) (end, missing) = (y, 0);
            else missing++;
        }

        int height = bottom - end - 1;
        return end > highest && height >= _barHeight / MaxScale ? height : null;
    }

    private bool IsOutlined(Frame frame, int left, int right, int y)
    {
        const int beyond = 6;
        if (EdgeLight(frame, left, right, y) > _edgeMax) return false;
        int LightAt(int x) => x >= 0 && x < frame.Width ? Light(frame.Pixels[y * frame.Width + x]) : 0;
        int leftDark = Enumerable.Range(1, EdgeReach).Min(i => LightAt(left - i));
        int rightDark = Enumerable.Range(1, EdgeReach).Min(i => LightAt(right + i));
        return LightAt(left - beyond) > leftDark * 1.4 + 5 && LightAt(right + beyond) > rightDark * 1.4 + 5;
    }

    /// <summary>Continues the bar's recent speed up to its full height.</summary>
    public static double? PredictFull(List<(double Time, int Height)> samples, double fullHeight)
    {
        // A straight line beat a curve on recorded shots: real bars rise steadily, and a curve follows their jitter.
        var recent = samples.Skip(1).TakeLast(FitSamples).ToList();
        var (time, height, speed) = FitLine(recent);
        if (speed <= 0) return null;
        return time + (fullHeight - height) / speed;
    }

    /// <summary>Areas of the bar's color that are about as wide as the bar and have a level top and bottom.</summary>
    private List<(int Left, int Bottom, int Height)> FindBars(Frame frame)
    {
        var open = new List<Group>();
        var done = new List<Group>();

        // Going row by row follows the order of the pixels in memory, which is several times faster.
        var runs = new List<(int Top, int Bottom)>?[frame.Width];
        var length = new int[frame.Width];
        for (int y = 0; y <= frame.Height; y++)
        {
            for (int x = 0; x < frame.Width; x++)
            {
                if (y < frame.Height && Matches(frame.Pixels[y * frame.Width + x])) length[x]++;
                else if (length[x] > 0)
                {
                    if (length[x] >= MinRun) (runs[x] ??= []).Add((y - length[x], y));
                    length[x] = 0;
                }
            }
        }

        for (int x = 0; x < frame.Width; x++)
        {
            foreach (var (top, bottom) in runs[x] ?? [])
            {
                var group = open.Find(g => g.Right == x - 1
                    && Math.Abs(g.Top - top) <= EdgeSlack && Math.Abs(g.Bottom - bottom) <= EdgeSlack);
                if (group is null) open.Add(new Group { Left = x, Right = x, Top = top, Bottom = bottom });
                else group.Right = x;
            }

            done.AddRange(open.Where(g => g.Right < x));
            open.RemoveAll(g => g.Right < x);
        }
        done.AddRange(open);

        return done.Where(g => g.Width >= (_barWidth <= ThinWidth ? 1 : _barWidth * 0.6) && g.Width <= _barWidth * 1.3 + 3 && HasEdges(frame, g))
            .Select(g => (frame.Left + g.Left, frame.Top + g.Bottom, g.Bottom - g.Top)).ToList();
    }

    /// <summary>Whether the dark outline is there on both sides. Always true for a bar without one.</summary>
    private bool HasEdges(Frame frame, Group g)
    {
        if (_edgeMax is not { } max) return true;
        int rows = 0;
        for (int y = g.Top; y < g.Bottom; y++)
            if (EdgeLight(frame, g.Left, g.Right, y) <= max) rows++;
        return rows >= 0.8 * (g.Bottom - g.Top);
    }

    /// <summary>How light the darkest pixel close by is, on whichever side is lighter.</summary>
    private static int EdgeLight(Frame frame, int left, int right, int y)
    {
        int Darkest(int from, int direction)
        {
            int darkest = 255;
            for (int i = 1; i <= EdgeReach; i++)
            {
                int x = from + i * direction;
                if (x >= 0 && x < frame.Width) darkest = Math.Min(darkest, Light(frame.Pixels[y * frame.Width + x]));
            }
            return darkest;
        }
        return Math.Max(Darkest(left, -1), Darkest(right, 1));
    }

    /// <summary>How light a color looks, from 0 to 255.</summary>
    private static int Light(int c) => ((c >> 16 & 255) * 77 + (c >> 8 & 255) * 150 + (c & 255) * 29) >> 8;

    private bool Matches(int pixel) => _matches[(pixel >> 9 & 0x7C00) | (pixel >> 6 & 0x3E0) | (pixel >> 3 & 31)];

    /// <summary>Trims a roughly drawn box to the filled bar inside it. Null if it holds no usable bar.</summary>
    public static (int Left, int Top, int Width, int Height, int[] Colors, int? EdgeMax)? Trim(Frame frame, int left, int top, int width, int height)
    {
        left = Math.Clamp(left, 0, frame.Width - 1);
        top = Math.Clamp(top, 0, frame.Height - 1);
        int right = Math.Clamp(left + width, left + 1, frame.Width), bottom = Math.Clamp(top + height, top + 1, frame.Height);
        if (TrimThin(frame, left, top, right, bottom) is { } thin) return thin;

        return TrimWide(frame, left, top, right, bottom);
    }

    /// <summary>Finds an evenly colored upright area inside the box, preferring one with a dark outline.</summary>
    private static (int Left, int Top, int Width, int Height, int[] Colors, int? EdgeMax)? TrimWide(Frame frame, int left, int top, int right, int bottom)
    {
        const int step = 20;     // A color fade changes little from row to row, while the bar's edge is a sudden change.
        const int contrast = 40;
        int middleY = (top + bottom) / 2;
        int At(int x, int y) => frame.Pixels[y * frame.Width + x] & 0xFFFFFF;

        (int Left, int Top, int Width, int Height, int[] Colors, int? EdgeMax)? best = null;
        for (int x = left; x < right; x++)
        {
            int y0 = middleY, y1 = middleY, x0 = x, x1 = x;
            while (x0 > left && Distance(At(x0 - 1, middleY), At(x0, middleY)) <= step) x0--;
            while (x1 < right - 1 && Distance(At(x1 + 1, middleY), At(x1, middleY)) <= step) x1++;
            int center = (x0 + x1) / 2;
            x = x1;
            while (y0 > top && Distance(At(center, y0 - 1), At(center, y0)) <= step) y0--;
            while (y1 < bottom - 1 && Distance(At(center, y1 + 1), At(center, y1)) <= step) y1++;

            int width = x1 - x0 + 1, height = y1 - y0 + 1;
            if (width <= ThinWidth || width > height || height < Bar.MinHeight || height < (bottom - top) / 3) continue;

            // Leave out the ends, where rounded corners have no outline beside them.
            var rows = Enumerable.Range(y0 + height / 10, height * 8 / 10).ToList();
            var colors = Palette(Enumerable.Range(y0, height).Select(y => At(center, y)));
            if (rows.Count(y => Light(At(center, y)) - EdgeLight(frame, x0, x1, y) >= contrast) >= 0.9 * rows.Count)
            {
                int edgeMax = OutlineLimit(frame, x0, x1, rows);
                int full = FullTop(frame, x0, x1, y0, height, rows);
                if (best is not { EdgeMax: not null } b || height > b.Height) best = (x0, full, width, y1 + 1 - full, colors, edgeMax);
            }
            else if (best is null || (best.Value.EdgeMax is null && height > best.Value.Height))
            {
                best = (x0, y0, width, height, colors, null);
            }
        }
        return best;
    }

    /// <summary>The brightest that the outline beside these rows may get.</summary>
    private static int OutlineLimit(Frame frame, int left, int right, List<int> rows) =>
        Math.Min(130, rows.Select(y => EdgeLight(frame, left, right, y)).Order().ElementAt(rows.Count * 9 / 10) + 30);

    /// <summary>
    /// The top of the whole bar. The outline also surrounds the part that is still empty, so the bar need not be
    /// completely full.
    /// </summary>
    private static int FullTop(Frame frame, int left, int right, int top, int height, List<int> rows)
    {
        int At(int x, int y) => frame.Pixels[y * frame.Width + x] & 0xFFFFFF;
        int Outline(int from, int direction) => Enumerable.Range(1, EdgeReach).Select(i => from + i * direction)
            .Where(x => x >= 0 && x < frame.Width).DefaultIfEmpty(from).MinBy(x => rows.Sum(y => Light(At(x, y))));
        int leftEdge = Outline(left, -1), rightEdge = Outline(right, 1);
        int sample = top + height / 10;
        bool Outlined(int y) => Distance(At(leftEdge, y), At(leftEdge, sample)) <= EdgeChange
            && Distance(At(rightEdge, y), At(rightEdge, sample)) <= EdgeChange;
        int full = top, highest = Math.Max(0, top - height);
        while (full > highest && Outlined(full - 1)) full--;
        return full == highest ? top : Math.Min(top, full + 1);
    }

    /// <summary>Finds a light line between two dark edges: a bar only a few pixels wide.</summary>
    private static (int Left, int Top, int Width, int Height, int[] Colors, int? EdgeMax)? TrimThin(Frame frame, int left, int top, int right, int bottom)
    {
        const int contrast = 60;
        int At(int x, int y) => frame.Pixels[y * frame.Width + x] & 0xFFFFFF;

        // The line is the column with the most light along one unbroken run.
        (int X, int Top, int Bottom, long Light) best = default;
        for (int x = left; x < right; x++)
        {
            int start = top;
            long light = 0;
            for (int y = top; y <= bottom; y++)
            {
                if (y < bottom && Light(At(x, y)) - EdgeLight(frame, x, x, y) >= contrast
                    && (y == start || Distance(At(x, y), At(x, y - 1)) <= ThinTolerance / 2))
                {
                    light += Light(At(x, y));
                    continue;
                }
                if (light > best.Light) best = (x, start, y, light);
                bool restart = y < bottom && Light(At(x, y)) - EdgeLight(frame, x, x, y) >= contrast;
                start = restart ? y : y + 1;
                light = restart ? Light(At(x, y)) : 0;
            }
        }

        int height = best.Bottom - best.Top;
        if (height < Bar.MinHeight || height < (bottom - top) / 3) return null;

        var rows = Enumerable.Range(best.Top, height).ToList();
        int edgeMax = OutlineLimit(frame, best.X, best.X, rows);

        bool Continues(int x) => x >= 0 && x < frame.Width
            && rows.Count(y => Distance(At(x, y), At(best.X, y)) <= Tolerance) >= 0.8 * height;
        int x0 = best.X, x1 = best.X;
        while (Continues(x0 - 1)) x0--;
        while (Continues(x1 + 1)) x1++;

        int full = FullTop(frame, x0, x1, best.Top, height, rows);
        return (x0, full, x1 - x0 + 1, best.Bottom - full, Palette(rows.Select(y => At(best.X, y))), edgeMax);
    }

    private static int[] Palette(IEnumerable<int> pixels)
    {
        var colors = new List<int>();
        foreach (int color in pixels)
            if (colors.All(c => Distance(c, color) > Tolerance / 3)) colors.Add(color);
        return [.. colors];
    }

    private static int Distance(int a, int b) => Math.Max(
        Math.Abs((a >> 16 & 255) - (b >> 16 & 255)),
        Math.Max(Math.Abs((a >> 8 & 255) - (b >> 8 & 255)), Math.Abs((a & 255) - (b & 255))));

    private sealed class Group
    {
        public int Left, Right, Top, Bottom;
        public int Width => Right - Left + 1;
    }

    private sealed class Track
    {
        public int Left, Bottom, Height, FirstHeight;
        public double LastTime;
        public List<(double Time, int Height)> Samples { get; } = [];
        public List<int> FullHeights { get; } = [];
        public int Growth => Samples.Count == 0 ? 0 : Samples[^1].Height - FirstHeight;
    }
}
