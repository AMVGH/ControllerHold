using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>What still has to be done before a controller works in games.</summary>
enum SetupStep { None, InstallOutput, InstallHiding, HideController }

/// <summary>
/// Installs the two drivers that controllers need and hides the real controller from games.
/// Only runs when the user asks for it.
/// </summary>
static class Setup
{
    private const int DeclinedByUser = 1223;
    private const int RestartNeeded = 3010;

    private sealed record Installer(string Name, Uri From, string Sha256);

    // The checksums are the ones Microsoft's winget lists for these versions.
    private static readonly Installer Output = new("ViGEmBus",
        new Uri("https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe"),
        "89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A");

    private static readonly Installer Hiding = new("HidHide",
        new Uri("https://github.com/nefarius/HidHide/releases/download/v1.5.230.0/HidHide_1.5.230_x64.exe"),
        "F4BBBCB82E6258641B887C74BC81C4C5F66E4AA811808DFC304347687B7605F6");

    private static readonly string HidHide = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe");

    /// <summary>The next step for the connected controller. Can take a moment, so not for the window's thread.</summary>
    public static SetupStep Next(EngineStatus status)
    {
        if (status.OutputMissing) return SetupStep.InstallOutput;

        // Nothing else can read a controller that uses the WinUSB driver.
        if (status.Controller == PadKind.None || status.OnWinUsb) return SetupStep.None;
        if (!File.Exists(HidHide)) return SetupStep.InstallHiding;

        try
        {
            string now = Ask("--cloak-state", "--app-list", "--dev-list");
            bool hidden = now.Contains("--cloak-on") && Has(now, Environment.ProcessPath!)
                && DevicesOf(status).All(d => Has(now, d));
            return hidden ? SetupStep.None : SetupStep.HideController;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or JsonException)
        {
            return SetupStep.None;
        }
    }

    /// <summary>Does one step. Returns what to tell the user.</summary>
    public static async Task<string> Run(SetupStep step, EngineStatus status)
    {
        try
        {
            switch (step)
            {
                case SetupStep.InstallOutput:
                    await Install(Output);
                    return "ViGEmBus installed";

                case SetupStep.InstallHiding:
                    await Install(Hiding);
                    return "HidHide installed. Restart Windows, then open Controller Hold again to finish";

                case SetupStep.HideController:
                    var devices = DevicesOf(status);
                    if (devices.Count == 0) return "The controller was not found. Plug it in again and retry";
                    Ask(["--app-reg", Environment.ProcessPath!, .. devices.SelectMany(d => new[] { "--dev-hide", d }), "--cloak-on"]);
                    return Next(status) == SetupStep.None
                        ? "Real controller hidden. Restart your game if it is open"
                        : "The controller could not be hidden. See the README for the manual steps";
            }
        }
        catch (Win32Exception e) when (e.NativeErrorCode == DeclinedByUser)
        {
            return "Setup was cancelled";
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or TaskCanceledException
            or Win32Exception or InvalidOperationException or JsonException)
        {
            return "Setup did not finish. " + e.Message;
        }
        return "";
    }

    /// <summary>Downloads an installer from its maker, checks that it is the expected file and runs it.</summary>
    private static async Task Install(Installer installer)
    {
        string folder = Directory.CreateTempSubdirectory("ControllerHold").FullName;
        try
        {
            string file = Path.Combine(folder, installer.Name + ".exe");
            using (var web = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
                await File.WriteAllBytesAsync(file, await web.GetByteArrayAsync(installer.From));

            // Kept open for reading until the end, so the file cannot be swapped after the check.
            using var locked = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (System.Convert.ToHexString(await SHA256.HashDataAsync(locked)) != installer.Sha256)
                throw new InvalidOperationException($"The {installer.Name} download was not the expected file.");

            using var process = Process.Start(new ProcessStartInfo(file) { UseShellExecute = true })
                ?? throw new InvalidOperationException($"The {installer.Name} installer did not start.");
            await process.WaitForExitAsync();
            if (process.ExitCode is not (0 or RestartNeeded))
                throw new InvalidOperationException($"The {installer.Name} installer ended with code {process.ExitCode}.");
        }
        finally
        {
            try { Directory.Delete(folder, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>The Windows names of everything that the connected controller shows to games.</summary>
    private static List<string> DevicesOf(EngineStatus status) =>
        status.HidPath is { } path ? [InstanceId(path)] : status.Controller == PadKind.Xbox ? RealXboxDevices(Ask("--dev-gaming")) : [];

    /// <summary>Turns \\?\hid#vid_054c&amp;pid_09cc#7&amp;25&amp;0#{...} into HID\VID_054C&amp;PID_09CC\7&amp;25&amp;0.</summary>
    public static string InstanceId(string path) =>
        string.Join('\\', path[4..].Split('#').SkipLast(1)).ToUpperInvariant();

    /// <summary>
    /// Finds Xbox controllers in HidHide's list, each with the USB device it belongs to. Leaves out
    /// virtual ones, which must stay visible: their number is only two digits.
    /// </summary>
    public static List<string> RealXboxDevices(string gamingJson)
    {
        var found = new List<string>();
        using var json = JsonDocument.Parse(gamingJson);
        foreach (var device in json.RootElement.EnumerateArray().SelectMany(group => group.GetProperty("devices").EnumerateArray()))
        {
            string id = device.GetProperty("deviceInstancePath").GetString() ?? "";
            string parent = device.GetProperty("baseContainerDeviceInstancePath").GetString() ?? "";
            if (!device.GetProperty("present").GetBoolean() || !id.Contains("IG_", StringComparison.OrdinalIgnoreCase)
                || parent == "" || Regex.IsMatch(parent, @"\\\d{1,2}$")) continue;
            found.Add(id);
            found.Add(parent);
        }
        return found.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static bool Has(string list, string item) => list.Contains($"\"{item}\"", StringComparison.OrdinalIgnoreCase);

    private static string Ask(params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(HidHide, arguments)
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        })!;
        string answer = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 ? answer : throw new InvalidOperationException($"HidHide ended with code {process.ExitCode}.");
    }
}
