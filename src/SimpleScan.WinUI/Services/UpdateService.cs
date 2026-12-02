using System.Net.Http;
using System.Text.Json;

namespace SimpleScan.WinUI.Services;

public sealed record UpdateCheckResult(bool UpdateAvailable, string? LatestVersion, string? DownloadUrl, string? Error);

public static class UpdateService
{
    public static async Task<UpdateCheckResult> CheckAsync(string repositorySlug, string currentVersion, CancellationToken ct = default)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("SimpleScan/" + currentVersion);
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

            string json = await http.GetStringAsync($"https://api.github.com/repos/{repositorySlug}/releases/latest", ct);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            string? tag = root.TryGetProperty("tag_name", out var tagElement) ? tagElement.GetString() : null;
            string? htmlUrl = root.TryGetProperty("html_url", out var urlElement) ? urlElement.GetString() : null;

            if (string.IsNullOrWhiteSpace(tag))
                return new UpdateCheckResult(false, null, htmlUrl, "The latest release has no version tag.");

            string latest = tag.TrimStart('v', 'V');
            bool available = TryParseVersion(latest, out var latestVersion)
                             && TryParseVersion(currentVersion, out var current)
                             && latestVersion > current;

            return new UpdateCheckResult(available, latest, htmlUrl, null);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, null, null, "Could not check for updates: " + ex.Message);
        }
    }

    /// <summary>
    /// Compares versions with the same number of parts, so "1.2" and "1.2.0" are the same release
    /// instead of one looking newer than the other.
    /// </summary>
    private static bool TryParseVersion(string? text, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(text)) return false;

        string core = text.Trim().TrimStart('v', 'V');
        int cut = core.IndexOfAny(new[] { '-', '+' });
        if (cut >= 0) core = core[..cut];

        if (!Version.TryParse(core, out var parsed)) return false;

        version = new Version(
            Math.Max(parsed.Major, 0),
            Math.Max(parsed.Minor, 0),
            Math.Max(parsed.Build, 0),
            Math.Max(parsed.Revision, 0));
        return true;
    }
}
