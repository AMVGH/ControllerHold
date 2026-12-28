using System.IO;

/// <summary>Where settings and logs are kept.</summary>
static class AppFiles
{
    private static readonly string[] SettingsFiles = ["profiles.json", "mappings.json", "keys.json", "bar.json", "keep-xbox-driver"];

    /// <summary>
    /// Next to the program if settings are already there, otherwise in the user's own app data, so
    /// that the program can be started from the Downloads folder without leaving files around it.
    /// </summary>
    public static string Folder { get; } = FindFolder();

    public static string At(string name) => Path.Combine(Folder, name);

    private static string FindFolder()
    {
        string beside = AppContext.BaseDirectory;
        if (File.Exists(Path.Combine(beside, "profiles.json")) || File.Exists(Path.Combine(beside, "mappings.json"))) return beside;

        string data = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string own = Path.Combine(data, "Inputsmith");
        try
        {
            if (!Directory.Exists(own)) TakeOver(Path.Combine(data, "ControllerHold"), own);
            return own;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return beside;
        }
    }

    /// <summary>Copies the settings from when the program was called Controller Hold.</summary>
    private static void TakeOver(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in SettingsFiles.Select(name => Path.Combine(from, name)).Where(File.Exists))
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
    }
}