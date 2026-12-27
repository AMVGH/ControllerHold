using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

/// <summary>
/// Moves Xbox controllers off the Xbox driver, which lets other programs read the real presses.
/// The work is done by switch-driver.ps1, which is part of the program and written out when needed.
/// </summary>
static class DriverFix
{
    private const int DeclinedByUser = 1223;

    private static readonly string Script = AppFiles.At("switch-driver.ps1");

    // Left by "switch-driver.ps1 -Undo", so the choice to keep the Xbox driver is respected.
    private static readonly string KeepXboxDriver = AppFiles.At("keep-xbox-driver");

    /// <summary>Whether a connected controller leaks its real presses and may be switched.</summary>
    public static bool IsNeeded() =>
        !File.Exists(KeepXboxDriver) && UsbXboxPad.ListControllers().Any(c => !c.UsesWinUsb);

    /// <summary>Explains the change and asks whether to make it. A no is remembered.</summary>
    public static bool IsWanted(Window owner)
    {
        var answer = MessageBox.Show(owner,
            "With its usual driver, games can still see the real presses of your Xbox controller, so holds may not work.\n\n"
            + "Controller Hold can give it a plain Windows driver instead. While that is on, the controller only works on this PC "
            + "when Controller Hold is open. Consoles are not affected, and Use Xbox driver in the window changes it back.\n\n"
            + "Close your games first. Windows will then ask for permission. Change the driver now?",
            "Set up your Xbox controller", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Yes) return true;

        try
        {
            File.WriteAllText(KeepXboxDriver, "Delete this file to let ControllerHold change the driver again.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It will ask again next time.
        }
        return false;
    }

    /// <summary>
    /// Switches the driver, or puts the Xbox driver back. Windows asks for permission first, and
    /// this waits for the answer. Returns what went wrong, or null.
    /// </summary>
    public static string? Run(IntPtr window, bool undo = false)
    {
        try
        {
            WriteScript();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "The driver was not changed: " + e.Message;
        }

        var start = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{Script}\" -Auto{(undo ? " -Undo" : "")}",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
            ErrorDialogParentHandle = window,
        };

        try
        {
            using var process = Process.Start(start)!;
            process.WaitForExit();
            return process.ExitCode == 0 ? null : "The driver was not changed: run switch-driver.ps1 to see why";
        }
        catch (Win32Exception e) when (e.NativeErrorCode == DeclinedByUser)
        {
            return "The driver was not changed";
        }
        catch (Win32Exception e)
        {
            return "The driver was not changed: " + e.Message;
        }
    }

    private static void WriteScript()
    {
        // In the source folder the script is already there, and may be newer than this program.
        if (File.Exists(Script) && AppFiles.Folder == AppContext.BaseDirectory) return;
        using var from = Application.GetResourceStream(new Uri("pack://application:,,,/Drivers/switch-driver.ps1")).Stream;
        using var to = File.Create(Script);
        from.CopyTo(to);
    }
}
