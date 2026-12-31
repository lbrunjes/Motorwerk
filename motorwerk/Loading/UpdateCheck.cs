using System.Text.Json;

namespace Motorwerk;

/// <summary>A published Motorwerk release: its version and the web page to download it from.</summary>
sealed record Release(Version Version, string Tag, string Url);

/// <summary>
/// Asks GitHub for the latest Motorwerk release, once per run, in the background. Discover mode shows a notice when
/// it is newer than the running engine. Any failure (offline, rate limited, no releases) just means no notice.
/// Internal, so games can't use it to reach the network.
/// </summary>
static class UpdateCheck
{
    static readonly Lock gate = new();
    static Task<Release?>? latest;

    /// <summary>
    /// The latest release of <paramref name="repo"/> ("owner/name") if it is newer than this engine, else null.
    /// The first call starts the request; later calls get the same task.
    /// </summary>
    internal static Task<Release?> Newer(string repo)
    {
        lock (gate)
        {
            latest ??= Task.Run(() => Fetch(repo));
            return latest;
        }
    }

    static async Task<Release?> Fetch(string repo)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            // GitHub's API needs a User-Agent; send only the engine's name and version.
            http.DefaultRequestHeaders.UserAgent.ParseAdd($"Motorwerk/{Log.EngineVersion}");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            using var json = JsonDocument.Parse(await http.GetStringAsync($"https://api.github.com/repos/{repo}/releases/latest"));
            var tag = json.RootElement.GetProperty("tag_name").GetString() ?? "";
            var url = json.RootElement.GetProperty("html_url").GetString() ?? $"https://github.com/{repo}/releases/latest";
            if (Parse(tag) is not { } version)
            {
                Log.Warn($"Update check: couldn't read the version of release \"{tag}\"");
                return null;
            }
            var newer = Parse(Log.EngineVersion) is { } current && version > current;
            Log.Info($"Update check: latest release is {tag}" + (newer ? $", newer than {Log.EngineVersion}: {url}" : ", nothing newer"));
            return newer ? new Release(version, tag, url) : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Log.Info($"Update check skipped: {e.Message}");
            return null;
        }
    }

    /// <summary>Reads "v1.2.3", "1.2.3" or "1.2.3-beta" (the part after '-' or '+' is ignored); null if it isn't a version.</summary>
    internal static Version? Parse(string text)
    {
        var core = text.Trim().TrimStart('v', 'V').Split('-', '+')[0];
        return Version.TryParse(core.Contains('.') ? core : core + ".0", out var version) ? version : null;
    }
}
