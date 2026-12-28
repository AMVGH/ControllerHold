using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>Keeps the profiles in profiles.json.</summary>
static class ProfileStore
{
    private static readonly string FilePath = AppFiles.At("profiles.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        IgnoreReadOnlyProperties = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static ProfileBook Load()
    {
        var book = Read<ProfileBook>("profiles.json");
        var profiles = (book?.Profiles ?? []).OfType<Profile>().Where(p => !string.IsNullOrWhiteSpace(p.Name))
            .DistinctBy(p => p.Name).Select(Repair).ToList();
        if (profiles.Count == 0)
        {
            KeepUnreadable();
            var first = FromOldFiles();
            return new ProfileBook(first.Name, true, [first]);
        }
        string picked = profiles.Any(p => p.Name == book!.Picked) ? book!.Picked : profiles[0].Name;
        return new ProfileBook(picked, book!.SwitchesByItself, profiles);
    }

    /// <summary>Writes a new file first, so that a crash cannot leave half of one.</summary>
    public static void Save(ProfileBook book)
    {
        string half = FilePath + ".new";
        File.WriteAllText(half, JsonSerializer.Serialize(book, Options));
        File.Move(half, FilePath, true);
    }

    /// <summary>Versions before profiles kept one setup in three files. They stay where they are.</summary>
    private static Profile FromOldFiles() => Repair(Profile.Plain("Default") with
    {
        Buttons = Read<List<Mapping>>("mappings.json") ?? [],
        Keys = Read<List<KeyMapping>>("keys.json") ?? [],
        Bar = Read<Bar>("bar.json"),
    });

    /// <summary>Puts back whatever is missing or out of range.</summary>
    private static Profile Repair(Profile p) => p with
    {
        Program = string.IsNullOrWhiteSpace(p.Program) ? null : p.Program,

        // Going through the defaults guarantees exactly one valid row per button.
        Buttons = Mapping.Defaults.Select(d => p.Buttons?.FirstOrDefault(m => IsValid(m, d.Source)) ?? d).ToList(),
        Keys = (p.Keys ?? []).Where(IsValid).Where(m => !m.IsPlain).DistinctBy(m => m.Source).ToList(),
        Tuning = p.Tuning is { IsValid: true } ? p.Tuning : PadTuning.Plain,
        Bar = p.Bar is { IsValid: true } ? p.Bar : null,
    };

    private static bool IsValid(Mapping? m, PadButton source) =>
        m is not null && m.Source == source && Enum.IsDefined(m.Output) && Enum.IsDefined(m.Mode)
        && AreTimesValid(m.DurationMs, m.RapidMs) && MacroStep<XboxButton>.IsValid(m.Macro);

    private static bool IsValid(KeyMapping? m) =>
        m is not null && IsKey(m.Source) && IsKey(m.Output) && Enum.IsDefined(m.Mode)
        && AreTimesValid(m.DurationMs, m.RapidMs) && MacroStep<KeyCode>.IsValid(m.Macro);

    private static bool IsKey(KeyCode key) => key != KeyCode.None && Enum.IsDefined(key);

    private static bool AreTimesValid(int durationMs, int rapidMs) =>
        durationMs is >= Mapping.MinDurationMs and <= Mapping.MaxDurationMs && rapidMs is >= Mapping.MinRapidMs and <= Mapping.MaxRapidMs;

    private static T? Read<T>(string name) where T : class
    {
        try
        {
            string path = AppFiles.At(name);
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Someone may want to repair the file by hand, so the next save must not replace it.</summary>
    private static void KeepUnreadable()
    {
        try
        {
            if (File.Exists(FilePath)) File.Copy(FilePath, AppFiles.At("profiles-unreadable.json"), true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Nothing more can be done.
        }
    }
}