using System.IO;
using System.Text.Json;

/// <summary>What the bar looks like when full, and where on the screen it was.</summary>
/// <param name="EdgeMax">The brightest its dark outline gets, or null if it has none.</param>
/// <param name="NoBarMs">How long a press lasts when no bar shows up.</param>
/// <param name="Sideways">Whether it fills from left to right up to a green end, instead of upward.</param>
sealed record Bar(int Left, int Top, int Width, int Height, int[] Colors, int? EdgeMax, int EarlyMs, int NoBarMs = Bar.DefaultNoBarMs, bool Sideways = false)
{
    public const int DefaultEarlyMs = 25;
    public const int MaxEarlyMs = 500;
    public const int DefaultNoBarMs = 1000;
    public const int MinNoBarMs = 100;
    public const int MaxNoBarMs = 5000;
    public const int MinWidth = 1;
    public const int MinHeight = 20;

    // The settings belong to one screen, so they are kept apart from the mappings.
    private static readonly string FilePath = Path.Combine(AppContext.BaseDirectory, "bar.json");

    /// <summary>How far the bar may move from where it was set up, in each direction.</summary>
    private int Drift => Math.Clamp(Math.Max(Width, Height) * 5, 150, 500);

    public IBarReader CreateReader() => Sideways ? new SideBarReader(this) : new BarReader(this);

    /// <summary>Finds the bar in a roughly drawn box, with the default times. Null if there is none.</summary>
    public static Bar? Find(Frame frame, int left, int top, int width, int height)
    {
        if (SideBarReader.Trim(frame, left, top, width, height) is { } side)
            return new Bar(frame.Left + side.Left, frame.Top + side.Top, side.Width, side.Height, [0xFFFFFF], null, DefaultEarlyMs, Sideways: true);
        return BarReader.Trim(frame, left, top, width, height) is { } bar
            ? new Bar(frame.Left + bar.Left, frame.Top + bar.Top, bar.Width, bar.Height, bar.Colors, bar.EdgeMax, DefaultEarlyMs) : null;
    }

    public int ZoneLeft => Left - Drift;
    public int ZoneTop => Top - Drift;
    public int ZoneWidth => Width + 2 * Drift;
    public int ZoneHeight => Height + 2 * Drift;

    public static Bar? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var bar = JsonSerializer.Deserialize<Bar>(File.ReadAllText(FilePath));
            return bar is { Width: >= MinWidth and <= 4000, Height: >= 8 and <= 4000, Colors.Length: > 0, EarlyMs: >= 0 and <= MaxEarlyMs, NoBarMs: >= MinNoBarMs and <= MaxNoBarMs }
                ? bar : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Save() => File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
}
