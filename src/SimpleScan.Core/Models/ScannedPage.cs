using System.IO;
using SimpleScan.Core.Processing;

namespace SimpleScan.Core.Models;

/// <summary>
/// One scanned page. The pixels live in the session folder on disk, not in a byte array: a raw
/// 600 DPI A4 bitmap is 100-140 MB, so twenty pages held in RAM would cost more than two gigabytes.
/// </summary>
public class ScannedPage
{
    private byte[]? _inMemoryBytes;

    public Guid Id { get; } = Guid.NewGuid();

    public int PageNumber { get; set; }

    /// <summary>The file in the session folder that holds this page. Null for an in-memory page.</summary>
    public string? ImageFilePath { get; private set; }

    public int Dpi { get; set; } = 300;

    public int PixelWidth { get; set; }

    public int PixelHeight { get; set; }

    public int RotationDegrees { get; private set; } = 0;

    public OcrResult? Ocr { get; set; }

    /// <summary>True when the page reads its pixels from the session folder.</summary>
    public bool IsFileBacked => !string.IsNullOrEmpty(ImageFilePath) && File.Exists(ImageFilePath);

    /// <summary>A page whose pixels are already somewhere the app can read from disk.</summary>
    public ScannedPage(string imageFilePath, int pageNumber = 1, int dpi = 300, int width = 0, int height = 0)
    {
        ImageFilePath = imageFilePath;
        PageNumber = pageNumber;
        Dpi = dpi;
        PixelWidth = width;
        PixelHeight = height;
    }

    /// <summary>A page held in memory. Used by tests and by callers that already have the bytes.</summary>
    public ScannedPage(byte[] imageBytes, int pageNumber = 1, int dpi = 300, int width = 0, int height = 0)
    {
        _inMemoryBytes = imageBytes;
        PageNumber = pageNumber;
        Dpi = dpi;
        PixelWidth = width;
        PixelHeight = height;
    }

    /// <summary>Points the page at the file that now holds its pixels and drops the memory copy.</summary>
    public void AttachImageFile(string imageFilePath)
    {
        ImageFilePath = imageFilePath;
        _inMemoryBytes = null;
    }

    /// <summary>Detaches the page from its file, so deleting the file cannot break the page.</summary>
    public void DetachImageFile() => ImageFilePath = null;

    public async Task<byte[]> ReadImageBytesAsync(CancellationToken ct = default)
    {
        if (IsFileBacked)
        {
            return await File.ReadAllBytesAsync(ImageFilePath!, ct);
        }

        return _inMemoryBytes ?? Array.Empty<byte>();
    }

    /// <summary>
    /// The page turned by the requested amount, encoded in the requested format. A file-backed page
    /// is read from disk, so the preview never has to keep a full-resolution copy in memory.
    /// </summary>
    public async Task<byte[]> GetRotatedImageAsync(int rotationDegrees, string format, int jpegQuality = 90, CancellationToken ct = default)
    {
        if (IsFileBacked)
        {
            return await ImageProcessingHelper.RotateImageFileAsync(ImageFilePath!, rotationDegrees, format, jpegQuality);
        }

        byte[] bytes = await ReadImageBytesAsync(ct);
        return await ImageProcessingHelper.RotateImageAsync(bytes, rotationDegrees, format, jpegQuality);
    }

    public void RotateClockwise()
    {
        RotationDegrees = (RotationDegrees + 90) % 360;
    }

    public void RotateCounterClockwise()
    {
        RotationDegrees = (RotationDegrees + 270) % 360;
    }

    public void ResetRotation()
    {
        RotationDegrees = 0;
    }
}
