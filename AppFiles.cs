using System.IO;

/// <summary>Where settings and logs are kept.</summary>
static class AppFiles
{
    /// <summary>
    /// Next to the program if settings are already there, otherwise in the user's own app data, so
    /// that the program can be started from the Downloads folder without leaving files around it.
    /// </summary>
    public static string Folder { get; } = FindFolder();

    public static string At(string name) => Path.Combine(Folder, name);

    private static string FindFolder()
    {
        string beside = AppContext.BaseDirectory;
        if (File.Exists(Path.Combine(beside, "mappings.json"))) return beside;

        string own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ControllerHold");
        try
        {
            Directory.CreateDirectory(own);
            return own;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return beside;
        }
    }
}
