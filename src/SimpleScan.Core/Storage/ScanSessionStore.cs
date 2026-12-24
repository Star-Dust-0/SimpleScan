using System.IO;

namespace SimpleScan.Core.Storage;

/// <summary>
/// The folder one run of the app keeps its pages in. Pages are written there as they arrive and
/// deleted as they are removed, so memory holds a preview, not a 600 DPI bitmap.
/// </summary>
public sealed class ScanSessionStore : IDisposable
{
    /// <summary>A session older than this is left behind by a crash and is safe to remove.</summary>
    public static readonly TimeSpan OrphanAge = TimeSpan.FromHours(24);

    private readonly string _root;
    private bool _disposed;

    public string SessionFolder { get; }

    public ScanSessionStore(string? rootFolder = null)
    {
        _root = string.IsNullOrWhiteSpace(rootFolder)
            ? Path.Combine(Path.GetTempPath(), "SimpleScan")
            : rootFolder!;

        SessionFolder = Path.Combine(_root, "session_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(SessionFolder);
    }

    /// <summary>Writes one page and returns its path.</summary>
    public async Task<string> SavePageAsync(byte[] imageBytes, int pageNumber, string extension = "png", CancellationToken ct = default)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ScanSessionStore));
        if (imageBytes == null || imageBytes.Length == 0)
        {
            throw new ArgumentException("There is no image data to save.", nameof(imageBytes));
        }

        string safeExtension = string.IsNullOrWhiteSpace(extension) ? "png" : extension.TrimStart('.');
        string fileName = $"page_{pageNumber:D3}_{Guid.NewGuid():N}.{safeExtension}";
        string path = Path.Combine(SessionFolder, fileName);

        Directory.CreateDirectory(SessionFolder);
        await File.WriteAllBytesAsync(path, imageBytes, ct);
        return path;
    }

    /// <summary>Deletes one page. Only files inside this session are ever touched.</summary>
    public void DeletePage(string? imageFilePath)
    {
        if (string.IsNullOrWhiteSpace(imageFilePath)) return;
        if (!IsInSession(imageFilePath)) return;

        try
        {
            if (File.Exists(imageFilePath)) File.Delete(imageFilePath);
        }
        catch
        {
            // A page that cannot be deleted now is removed with the session folder later.
        }
    }

    /// <summary>Deletes the session folder. Called when the window closes or the document is cleared.</summary>
    public void DeleteSession()
    {
        try
        {
            if (Directory.Exists(SessionFolder)) Directory.Delete(SessionFolder, recursive: true);
        }
        catch
        {
            // The orphan sweep on the next start removes what is left.
        }
    }

    /// <summary>
    /// Removes session folders left behind by a crash. A folder that is still being written by
    /// another copy of the app is young, so it is left alone.
    /// </summary>
    public int CleanOrphans(DateTime? now = null)
    {
        int removed = 0;
        DateTime reference = now ?? DateTime.UtcNow;

        try
        {
            if (!Directory.Exists(_root)) return 0;

            foreach (string folder in Directory.GetDirectories(_root, "session_*"))
            {
                if (string.Equals(folder, SessionFolder, StringComparison.OrdinalIgnoreCase)) continue;

                try
                {
                    var age = reference - Directory.GetLastWriteTimeUtc(folder);
                    if (age < OrphanAge) continue;

                    Directory.Delete(folder, recursive: true);
                    removed++;
                }
                catch
                {
                    // A folder in use by another copy stays until it is old enough and free.
                }
            }
        }
        catch
        {
            // A temp folder that cannot be read is not worth failing a scan over.
        }

        return removed;
    }

    private bool IsInSession(string path)
    {
        try
        {
            string full = Path.GetFullPath(path);
            string folder = Path.GetFullPath(SessionFolder) + Path.DirectorySeparatorChar;
            return full.StartsWith(folder, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DeleteSession();
    }
}
