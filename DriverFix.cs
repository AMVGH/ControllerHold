using System.ComponentModel;
using System.Diagnostics;
using System.IO;

/// <summary>
/// Moves Xbox controllers off the Xbox driver, which lets other programs read the real presses.
/// The work is done by switch-driver.ps1, next to the program.
/// </summary>
static class DriverFix
{
    private const int DeclinedByUser = 1223;

    private static readonly string Script = Path.Combine(AppContext.BaseDirectory, "switch-driver.ps1");

    // Left by "switch-driver.ps1 -Undo", so the choice to keep the Xbox driver is respected.
    private static readonly string KeepXboxDriver = Path.Combine(AppContext.BaseDirectory, "keep-xbox-driver");

    /// <summary>Whether a connected controller leaks its real presses and may be switched.</summary>
    public static bool IsNeeded() =>
        !File.Exists(KeepXboxDriver) && UsbXboxPad.ListControllers().Any(c => !c.UsesWinUsb);

    /// <summary>
    /// Switches the driver. Windows asks for permission first, and this waits for the answer.
    /// Returns what went wrong, or null.
    /// </summary>
    public static string? Run(IntPtr window)
    {
        if (!File.Exists(Script)) return "Real presses may reach games: switch-driver.ps1 is missing";

        var start = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{Script}\" -Auto",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
            ErrorDialogParentHandle = window,
        };

        try
        {
            using var process = Process.Start(start)!;
            process.WaitForExit();
            return process.ExitCode == 0 ? null : "Real presses may reach games: run switch-driver.ps1 to see why";
        }
        catch (Win32Exception e) when (e.NativeErrorCode == DeclinedByUser)
        {
            return "Real presses may reach games: reopen to change the driver";
        }
        catch (Win32Exception e)
        {
            return "Real presses may reach games: " + e.Message;
        }
    }
}
