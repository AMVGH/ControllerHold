using System.Collections.Concurrent;

/// <summary>
/// Memory for pictures of the whole zone. Each takes several megabytes, and asking for new memory dozens of times a
/// second makes the program stop now and then to clean up, which can be just when a bar is rising.
/// </summary>
sealed class PictureMemory
{
    private const int MaxSpare = 64;

    private readonly ConcurrentBag<int[]> _spare = [];

    public int[] Take(int size) => _spare.TryTake(out var pixels) && pixels.Length == size ? pixels : new int[size];

    /// <summary>Makes the memory of a picture free again. Nothing may look at the picture after this.</summary>
    public void Return(Frame picture)
    {
        if (_spare.Count < MaxSpare) _spare.Add(picture.Pixels);
    }
}
