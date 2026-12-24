using System.IO;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SimpleScan.Core.Models;
using SimpleScan.Core.Processing;

namespace SimpleScan.Core.Export;

public class PdfExportService : IPdfExportService
{
    // One font per rounded size instead of one per word: a 300 DPI A4 page holds
    // hundreds of words and XFont construction parses the font file.
    private static readonly Dictionary<double, XFont?> FontCache = new();
    private static readonly object FontCacheLock = new();

    private static XFont? FontFor(double fontSize)
    {
        double key = Math.Round(fontSize * 2, MidpointRounding.AwayFromZero) / 2;

        lock (FontCacheLock)
        {
            if (FontCache.TryGetValue(key, out var cached)) return cached;
        }

        XFont? font = null;
        foreach (var family in new[] { "Arial", "Segoe UI", "Tahoma", "Microsoft Sans Serif" })
        {
            try
            {
                font = new XFont(family, key);
                break;
            }
            catch
            {
                // Try the next installed family.
            }
        }

        lock (FontCacheLock)
        {
            FontCache[key] = font;
        }

        return font;
    }

    /// <summary>
    /// The pixel size of the page before it was rotated. A page records its captured size, which is
    /// the size the OCR boxes were measured against; when that is missing the turned size is
    /// inverted for a quarter turn.
    /// </summary>
    private static (int Width, int Height) SourcePixelSize(ScannedPage page, int rotatedWidth, int rotatedHeight)
    {
        if (page.PixelWidth > 0 && page.PixelHeight > 0)
        {
            return (page.PixelWidth, page.PixelHeight);
        }

        bool quarterTurn = page.RotationDegrees is 90 or 270;
        return quarterTurn ? (rotatedHeight, rotatedWidth) : (rotatedWidth, rotatedHeight);
    }

    /// <summary>Sheet sizes in points, portrait.</summary>
    private static (double Width, double Height) PageSizeInPoints(ScanPageSize pageSize) => pageSize switch
    {
        ScanPageSize.Letter => (612, 792),
        ScanPageSize.Legal => (612, 1008),
        _ => (595, 842)
    };

    public async Task ExportToPdfAsync(
        IReadOnlyList<ScannedPage> pages,
        string outputPath,
        bool embedOcrText = true,
        IProgress<string>? progress = null,
        CancellationToken ct = default,
        ScanPageSize outputPageSize = ScanPageSize.Auto,
        ScanOrientation orientation = ScanOrientation.Portrait)
    {
        if (pages == null || pages.Count == 0)
        {
            throw new ArgumentException("There are no pages to export to PDF.", nameof(pages));
        }

        progress?.Report("Creating PDF document...");

        string? dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        using var document = new PdfDocument();
        var liveImages = new List<XImage>();
        var liveStreams = new List<Stream>();
        document.Info.Title = Path.GetFileNameWithoutExtension(outputPath);
        document.Info.Creator = "SimpleScan for Windows";

        int totalPages = pages.Count;
        for (int i = 0; i < totalPages; i++)
        {
            ct.ThrowIfCancellationRequested();
            var page = pages[i];
            progress?.Report($"Processing page {i + 1} of {totalPages}...");

            byte[] processedBytes = await ImageProcessingHelper.RotateImageAsync(
                page.RawImageBytes,
                page.RotationDegrees,
                "jpg");

            var (pixelWidth, pixelHeight, dpiX, dpiY) = await ImageProcessingHelper.GetImageDimensionsAsync(processedBytes);

            // processedBytes are already turned, so these are the on-page pixel sizes. The OCR boxes
            // were measured on the scan before it was turned, so the text layer is mapped from the
            // pre-rotation size instead. Passing the turned size swapped width and height a second
            // time for 90 and 270 degrees and pushed the invisible text off its words.
            var (sourceWidth, sourceHeight) = SourcePixelSize(page, pixelWidth, pixelHeight);

            // The resolution the user scanned at is authoritative. A BMP straight from the
            // driver often carries a 96 DPI stamp, which would otherwise turn an A4 sheet into
            // a 26 x 36 inch PDF page.
            if (page.Dpi > 0)
            {
                dpiX = page.Dpi;
                dpiY = page.Dpi;
            }
            else
            {
                if (dpiX <= 0) dpiX = 300;
                if (dpiY <= 0) dpiY = 300;
            }

            // PDF dimensions in points (72 points per inch)
            double pointWidth = (pixelWidth / dpiX) * 72.0;
            double pointHeight = (pixelHeight / dpiY) * 72.0;

            if (pointWidth <= 0) pointWidth = 595; // A4 standard fallback
            if (pointHeight <= 0) pointHeight = 842;

            // A fixed output size fits the scan inside the chosen sheet, keeping its shape.
            bool fixedPageSize = outputPageSize != ScanPageSize.Auto;
            if (fixedPageSize)
            {
                (pointWidth, pointHeight) = PageSizeInPoints(outputPageSize);
                if (orientation == ScanOrientation.Landscape)
                {
                    (pointWidth, pointHeight) = (pointHeight, pointWidth);
                }
            }

            var pdfPage = document.AddPage();
            pdfPage.Width = new XUnit(pointWidth, XGraphicsUnit.Point);
            pdfPage.Height = new XUnit(pointHeight, XGraphicsUnit.Point);

            using (var gfx = XGraphics.FromPdfPage(pdfPage))
            {
                var imageStream = new MemoryStream(processedBytes);
                var xImage = XImage.FromStream(imageStream);
                liveStreams.Add(imageStream);
                liveImages.Add(xImage);

                double drawWidth = pointWidth;
                double drawHeight = pointHeight;
                double offsetX = 0;
                double offsetY = 0;

                if (fixedPageSize && pixelWidth > 0 && pixelHeight > 0)
                {
                    double fit = Math.Min(pointWidth / pixelWidth, pointHeight / pixelHeight);
                    drawWidth = pixelWidth * fit;
                    drawHeight = pixelHeight * fit;
                    offsetX = (pointWidth - drawWidth) / 2;
                    offsetY = (pointHeight - drawHeight) / 2;
                }

                gfx.DrawImage(xImage, offsetX, offsetY, drawWidth, drawHeight);

                // Embed the invisible text layer. Coordinates come from the unrotated scan,
                // so they are mapped into the rotated page before scaling to points.
                if (embedOcrText && page.Ocr != null && page.Ocr.HasText)
                {
                    progress?.Report($"Embedding searchable text on page {i + 1}...");

                    var transform = new OcrTextTransform(page.RotationDegrees, sourceWidth, sourceHeight);
                    double scaleX = drawWidth / transform.RotatedWidth;
                    double scaleY = drawHeight / transform.RotatedHeight;

                    var transparentBrush = new XSolidBrush(XColor.FromArgb(0, 0, 0, 0));
                    int writtenWords = 0;
                    int skippedWords = 0;

                    foreach (var line in page.Ocr.Lines)
                    {
                        foreach (var word in line.Words)
                        {
                            if (string.IsNullOrWhiteSpace(word.Text))
                            {
                                continue;
                            }

                            var rect = transform.Map(word.BoundingRect);
                            double x = offsetX + rect.X * scaleX;
                            double y = offsetY + rect.Y * scaleY;
                            double w = rect.Width * scaleX;
                            double h = rect.Height * scaleY;
                            double fontSize = Math.Max(4, h * 0.85);

                            var font = FontFor(fontSize);
                            if (font == null)
                            {
                                skippedWords++;
                                continue;
                            }

                            try
                            {
                                gfx.DrawString(word.Text, font, transparentBrush, new XPoint(x, y + h * 0.8));
                                writtenWords++;
                            }
                            catch
                            {
                                skippedWords++;
                            }
                        }
                    }

                    if (skippedWords > 0)
                    {
                        progress?.Report($"Page {i + 1}: text layer written for {writtenWords} words, {skippedWords} could not be embedded.");
                    }
                }
            }
        }

        ct.ThrowIfCancellationRequested();
        progress?.Report("Saving the PDF file...");

        // Write beside the destination and move it into place, so a failed export never
        // leaves a half-written PDF where a good one used to be.
        string tempPath = outputPath + ".saving";
        try
        {
            document.Save(tempPath);
            File.Move(tempPath, outputPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { }
            }

            foreach (var image in liveImages)
            {
                try { image.Dispose(); } catch { }
            }
            liveImages.Clear();

            foreach (var stream in liveStreams)
            {
                try { stream.Dispose(); } catch { }
            }
            liveStreams.Clear();
        }

        progress?.Report("PDF saved.");
    }
}
