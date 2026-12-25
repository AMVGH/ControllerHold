using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>Keeps the mappings in mappings.json next to the program.</summary>
static class Settings
{
    private static readonly string FilePath = Path.Combine(AppContext.BaseDirectory, "mappings.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static IReadOnlyList<Mapping> Load()
    {
        List<Mapping> saved = [];
        try
        {
            if (File.Exists(FilePath))
                saved = JsonSerializer.Deserialize<List<Mapping>>(File.ReadAllText(FilePath), Options) ?? [];
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Unreadable settings: start from the defaults.
        }

        // Going through the defaults guarantees exactly one valid row per button.
        return Mapping.Defaults.Select(d => saved.FirstOrDefault(m => IsValid(m, d.Source)) ?? d).ToList();
    }

    public static void Save(IReadOnlyList<Mapping> mappings) =>
        File.WriteAllText(FilePath, JsonSerializer.Serialize(mappings, Options));

    private static bool IsValid(Mapping? m, PadButton source) =>
        m is not null
        && m.Source == source
        && Enum.IsDefined(m.Output)
        && Enum.IsDefined(m.Mode)
        && m.DurationMs is >= Mapping.MinDurationMs and <= Mapping.MaxDurationMs;
}
