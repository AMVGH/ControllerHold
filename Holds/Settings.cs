using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>Keeps the buttons in mappings.json and the keys in keys.json.</summary>
static class Settings
{
    private static readonly string FilePath = AppFiles.At("mappings.json");

    private static readonly string KeysPath = AppFiles.At("keys.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static IReadOnlyList<Mapping> Load()
    {
        var saved = Read<Mapping>(FilePath);

        // Going through the defaults guarantees exactly one valid row per button.
        return Mapping.Defaults.Select(d => saved.FirstOrDefault(m => IsValid(m, d.Source)) ?? d).ToList();
    }

    /// <summary>The keys that do something else than usual, at most one row per key.</summary>
    public static IReadOnlyList<KeyMapping> LoadKeys() =>
        Read<KeyMapping>(KeysPath).OfType<KeyMapping>()
            .Where(m => IsKey(m.Source) && IsKey(m.Output) && Enum.IsDefined(m.Mode) && IsDuration(m.DurationMs) && !m.IsPlain)
            .DistinctBy(m => m.Source).ToList();

    public static void SaveKeys(IReadOnlyList<KeyMapping> keys) =>
        File.WriteAllText(KeysPath, JsonSerializer.Serialize(keys, Options));

    private static List<T?> Read<T>(string path) where T : class
    {
        try
        {
            if (File.Exists(path)) return JsonSerializer.Deserialize<List<T?>>(File.ReadAllText(path), Options) ?? [];
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Unreadable settings: start from the defaults.
        }
        return [];
    }

    private static bool IsKey(KeyCode key) => key != KeyCode.None && Enum.IsDefined(key);

    private static bool IsDuration(int ms) => ms is >= Mapping.MinDurationMs and <= Mapping.MaxDurationMs;

    public static void Save(IReadOnlyList<Mapping> mappings) =>
        File.WriteAllText(FilePath, JsonSerializer.Serialize(mappings, Options));

    private static bool IsValid(Mapping? m, PadButton source) =>
        m is not null
        && m.Source == source
        && Enum.IsDefined(m.Output)
        && Enum.IsDefined(m.Mode)
        && IsDuration(m.DurationMs);
}
