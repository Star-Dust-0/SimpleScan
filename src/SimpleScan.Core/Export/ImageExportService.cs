using System.IO;
using SimpleScan.Core.Models;
using SimpleScan.Core.Processing;

namespace SimpleScan.Core.Export;

public class ImageExportService : IImageExportService
{
    public async Task<IReadOnlyList<string>> ExportImagesAsync(
        IReadOnlyList<ScannedPage> pages,
        string targetDirectory,
        string baseFileName,
        ExportImageFormat format = ExportImageFormat.Jpeg,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        if (pages == null || pages.Count == 0)
        {
            throw new ArgumentException("There are no pages to export.", nameof(pages));
        }

        if (!Directory.Exists(targetDirectory))
        {
            Directory.CreateDirectory(targetDirectory);
        }

        string ext = format == ExportImageFormat.Png ? "png" : "jpg";
        var outputPaths = new List<string>();

        try
        {
            int count = pages.Count;
            for (int i = 0; i < count; i++)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report($"Saving image {i + 1} of {count}...");

                var page = pages[i];
                byte[] processedBytes = await ImageProcessingHelper.RotateImageAsync(
                    page.RawImageBytes,
                    page.RotationDegrees,
                    ext);

                string fileName = count == 1
                    ? $"{baseFileName}.{ext}"
                    : $"{baseFileName}_{i + 1:D2}.{ext}";

                // Never overwrite an existing image: pick the next free name instead.
                string fullPath = MakeUniquePath(targetDirectory, fileName);
                await File.WriteAllBytesAsync(fullPath, processedBytes, ct);
                outputPaths.Add(fullPath);
            }
        }
        catch
        {
            // A failed export must not leave a partial set of images behind.
            foreach (var written in outputPaths)
            {
                try { File.Delete(written); } catch { }
            }

            throw;
        }

        progress?.Report("Images saved successfully.");
        return outputPaths;
    }

    private static string MakeUniquePath(string directory, string fileName)
    {
        string path = Path.Combine(directory, fileName);
        if (!File.Exists(path)) return path;

        string name = Path.GetFileNameWithoutExtension(fileName);
        string extension = Path.GetExtension(fileName);

        for (int i = 1; i < 1000; i++)
        {
            path = Path.Combine(directory, $"{name} ({i}){extension}");
            if (!File.Exists(path)) return path;
        }

        throw new IOException($"Could not find a free file name for {fileName}.");
    }
}
