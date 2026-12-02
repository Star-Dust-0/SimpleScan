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
            bool available = Version.TryParse(latest, out var latestVersion)
                             && Version.TryParse(currentVersion, out var current)
                             && latestVersion > current;

            return new UpdateCheckResult(available, latest, htmlUrl, null);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, null, null, "Could not check for updates: " + ex.Message);
        }
    }
}
