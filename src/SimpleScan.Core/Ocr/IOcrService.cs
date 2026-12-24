using System.IO;
using SimpleScan.Core.Models;

namespace SimpleScan.Core.Ocr;

public interface IOcrService
{
    bool IsOcrSupported();

    IReadOnlyList<string> GetAvailableLanguages();

    Task<OcrResult> RecognizeTextAsync(byte[] imageBytes, string? languageTag = null, CancellationToken ct = default);

    /// <summary>
    /// Recognizes text on a page that is already on disk. The default reads the file first; the
    /// Windows engine overrides it and reads the page through a file stream.
    /// </summary>
    async Task<OcrResult> RecognizeTextFromFileAsync(string imageFilePath, string? languageTag = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(imageFilePath) || !File.Exists(imageFilePath))
        {
            return OcrResult.Empty(languageTag ?? "en-US");
        }

        return await RecognizeTextAsync(await File.ReadAllBytesAsync(imageFilePath, ct), languageTag, ct);
    }
}
