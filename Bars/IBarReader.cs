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

    /// <summary>How long the bar is on screen in pixels, or null if there is none. It changes with the camera.</summary>
    int? Length { get; }

    /// <summary>What the bar did in this hold, for the shot log. Null if no bar was found.</summary>
    (IReadOnlyList<(double Time, int Height)> Samples, double FullHeight)? Seen { get; }
}
