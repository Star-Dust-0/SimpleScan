using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace SimpleScan.WinUI.Services;

public sealed record UpdateCheckResult(
    bool UpdateAvailable,
    string? LatestVersion,
    string? ReleaseUrl,
    string? InstallerUrl,
    string? InstallerName,
    string? ChecksumsUrl,
    string? Error);

public sealed record UpdateDownloadResult(string? Path, string? Error);

public static class UpdateService
{
    // One connection pool for the whole app. A new HttpClient per call leaked sockets and could
    // exhaust them; the pooled lifetime keeps DNS changes from being pinned for the session.
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(2)
        };

        return new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(10) };
    }

    private static HttpRequestMessage CreateRequest(string url, string accept, string version)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("SimpleScan/" + version);
        request.Headers.Accept.ParseAdd(accept);
        return request;
    }

    public static async Task<UpdateCheckResult> CheckAsync(string repositorySlug, string currentVersion, CancellationToken ct = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));

            using var request = CreateRequest(
                $"https://api.github.com/repos/{repositorySlug}/releases/latest",
                "application/vnd.github+json",
                currentVersion);

            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            response.EnsureSuccessStatusCode();

            string json = await response.Content.ReadAsStringAsync(timeout.Token);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            string? tag = root.TryGetProperty("tag_name", out var tagElement) ? tagElement.GetString() : null;
            string? htmlUrl = root.TryGetProperty("html_url", out var urlElement) ? urlElement.GetString() : null;

            string? installerUrl = null;
            string? installerName = null;
            string? checksumsUrl = null;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    string? name = asset.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
                    string? url = asset.TryGetProperty("browser_download_url", out var assetUrl) ? assetUrl.GetString() : null;
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url)) continue;

                    if (installerUrl == null && name.EndsWith("-installer-win-x64.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        installerUrl = url;
                        installerName = name;
                    }
                    else if (checksumsUrl == null && name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                    {
                        checksumsUrl = url;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(tag))
                return new UpdateCheckResult(false, null, htmlUrl, installerUrl, installerName, checksumsUrl, "The latest release has no version tag.");

            string latest = tag.TrimStart('v', 'V');
            bool available = TryParseVersion(latest, out var latestVersion)
                             && TryParseVersion(currentVersion, out var current)
                             && latestVersion > current;

            return new UpdateCheckResult(available, latest, htmlUrl, installerUrl, installerName, checksumsUrl, null);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, null, null, null, null, null, "Could not check for updates: " + ex.Message);
        }
    }

    /// <summary>
    /// Downloads the release installer and refuses it unless its SHA-256 matches the line for that
    /// file in the release's SHA256SUMS.txt. Nothing is executed here; the caller asks first.
    /// </summary>
    public static async Task<UpdateDownloadResult> DownloadVerifiedAsync(
        UpdateCheckResult update,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(update.InstallerUrl) || string.IsNullOrWhiteSpace(update.InstallerName))
            return new UpdateDownloadResult(null, "The latest release has no installer to download.");
        if (string.IsNullOrWhiteSpace(update.ChecksumsUrl))
            return new UpdateDownloadResult(null, "The latest release has no SHA256SUMS.txt, so the download cannot be verified.");

        string? partial = null;
        try
        {
            progress?.Report("Checking the published checksums...");
            string checksums;
            using (var checksumRequest = CreateRequest(update.ChecksumsUrl!, "text/plain", update.LatestVersion ?? "0"))
            using (var checksumResponse = await Http.SendAsync(checksumRequest, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                checksumResponse.EnsureSuccessStatusCode();
                checksums = await checksumResponse.Content.ReadAsStringAsync(ct);
            }

            string? expected = FindChecksum(checksums, update.InstallerName);
            if (string.IsNullOrWhiteSpace(expected))
                return new UpdateDownloadResult(null, $"SHA256SUMS.txt has no entry for {update.InstallerName}.");

            string folder = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SimpleScan", "updates");
            Directory.CreateDirectory(folder);
            string target = System.IO.Path.Combine(folder, update.InstallerName!);
            partial = target + ".part";

            progress?.Report("Downloading the update...");
            using (var request = CreateRequest(update.InstallerUrl!, "application/octet-stream", update.LatestVersion ?? "0"))
            using (var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();
                await using var source = await response.Content.ReadAsStreamAsync(ct);
                await using var destination = File.Create(partial);
                await source.CopyToAsync(destination, ct);
            }

            progress?.Report("Checking the download...");
            string actual;
            await using (var stream = File.OpenRead(partial))
            {
                actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
            }

            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(partial);
                return new UpdateDownloadResult(null, "The download does not match its published checksum, so it was deleted.");
            }

            File.Move(partial, target, true);
            return new UpdateDownloadResult(target, null);
        }
        catch (Exception ex)
        {
            try { if (partial != null && File.Exists(partial)) File.Delete(partial); } catch { }
            return new UpdateDownloadResult(null, "Could not download the update: " + ex.Message);
        }
    }

    private static string? FindChecksum(string checksums, string fileName)
    {
        foreach (var line in checksums.Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0) continue;
            int split = trimmed.IndexOfAny(new[] { ' ', '\t' });
            if (split <= 0) continue;
            string hash = trimmed[..split];
            string name = trimmed[(split + 1)..].Trim().TrimStart('*');
            if (name.Equals(fileName, StringComparison.OrdinalIgnoreCase)) return hash;
        }
        return null;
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
