using System.IO;

/// <summary>
/// Records Variable holds, for finding out why one was mistimed. Only in builds made with a local.props
/// that defines DEBUG_MODE, so the download never has it.
/// </summary>
static class DebugMode
{
    /// <summary>Everything that is recorded goes here, so deleting this folder removes all of it.</summary>
    public static readonly string Folder = AppFiles.At("debug");

    // While these files exist, recording goes on after a restart.
    private static readonly string MarkerPath = Path.Combine(Folder, "on");
    private static readonly string DefenseMarkerPath = Path.Combine(Folder, "defense-on");

    private static volatile bool _isOn = IsAvailable && File.Exists(MarkerPath);
    private static volatile bool _recordsDefense = IsAvailable && File.Exists(DefenseMarkerPath);

    public static bool IsAvailable =>
#if DEBUG_MODE
        true;
#else
        false;
#endif

    public static bool IsOn => _isOn;

    /// <summary>Whether to keep what was on screen before presses that were no shots.</summary>
    public static bool RecordsDefense => _isOn && _recordsDefense;

    /// <summary>Works at once. Throws if it cannot be remembered for the next start.</summary>
    public static void Set(bool on)
    {
        if (!IsAvailable || on == _isOn) return;
        _isOn = on;
        Remember(MarkerPath, on);
        if (on) ShotLog.Start();
    }

    /// <inheritdoc cref="Set"/>
    public static void SetRecordsDefense(bool on)
    {
        if (!IsAvailable) return;
        _recordsDefense = on;
        Remember(DefenseMarkerPath, on);
    }

    /// <summary>Deletes the oldest files, so that one more fits. Their names start with the time, so they sort by age.</summary>
    public static void MakeRoom(string pattern, int most)
    {
        foreach (string file in Directory.GetFiles(Folder, pattern).OrderDescending(StringComparer.Ordinal).Skip(most - 1))
            File.Delete(file);
    }

    private static void Remember(string marker, bool on)
    {
        if (on)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(marker, "");
        }
        else if (File.Exists(marker)) File.Delete(marker);
    }
}