using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>Asks GitHub which version is the newest.</summary>
static class UpdateCheck
{
    /// <summary>Where people download the newest version.</summary>
    public const string Page = "https://github.com/AMVGH/Inputsmith/releases/latest";

    private const string Source = "https://api.github.com/repos/AMVGH/Inputsmith/releases/latest";

    private sealed record Release([property: JsonPropertyName("tag_name")] string? Tag);

    public static Version Installed { get; } = ThreeParts(typeof(UpdateCheck).Assembly.GetName().Version ?? new Version(0, 0));

    /// <summary>The newest released version, or null if it could not be found out.</summary>
    public static async Task<Version?> Newest(HttpMessageHandler? handler = null)
    {
        using var web = new HttpClient(handler ?? new HttpClientHandler()) { Timeout = TimeSpan.FromSeconds(15) };
        // GitHub refuses requests without a name.
        web.DefaultRequestHeaders.UserAgent.ParseAdd("Inputsmith");
        try
        {
            return Parse((await web.GetFromJsonAsync<Release>(Source))?.Tag);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Reads a tag such as v2.1.0.</summary>
    public static Version? Parse(string? tag) => Version.TryParse(tag?.TrimStart('v', 'V'), out var version) ? ThreeParts(version) : null;

    // 2.1 and 2.1.0.0 would otherwise count as different from 2.1.0.
    private static Version ThreeParts(Version version) => new(version.Major, version.Minor, Math.Max(version.Build, 0));
}
