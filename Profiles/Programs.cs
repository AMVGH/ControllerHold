using System.Diagnostics;
using System.Runtime.InteropServices;

/// <summary>The programs that profiles can belong to.</summary>
static class Programs
{
    private static uint _lastProcess;
    private static string? _lastName;

    /// <summary>The program whose window is in front, or null if it is this one or not known.</summary>
    public static string? InFront()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint process);
        if (process == 0 || process == Environment.ProcessId) return null;
        if (process == _lastProcess) return _lastName;

        _lastName = Name((int)process);
        _lastProcess = process;
        return _lastName;
    }

    /// <summary>Every program that has a window open, by name.</summary>
    public static IReadOnlyList<string> Open()
    {
        var names = new List<string>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.Id != Environment.ProcessId && process.MainWindowHandle != 0 && process.MainWindowTitle != "") names.Add(process.ProcessName);
                }
                catch (InvalidOperationException)
                {
                    // It closed just now.
                }
            }
        }
        return names.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string? Name(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return process.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);
}