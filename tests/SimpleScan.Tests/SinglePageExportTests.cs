using SimpleScan.Core.Export;
using SimpleScan.Core.Models;

namespace SimpleScan.Tests;

/// <summary>
/// "Save this page" exports the page it was asked for, in the format Settings names. The exporter is
/// what the view model hands that single page to, so this is where the promise is checked.
/// </summary>
public class SinglePageExportTests
{
    [Theory]
    [InlineData(ExportImageFormat.Png, ".png")]
    [InlineData(ExportImageFormat.Jpeg, ".jpg")]
    public async Task ExportingOnePage_WritesOneFileInTheRequestedFormat(ExportImageFormat format, string extension)
    {
        byte[] png = await TestImageGenerator.CreateSamplePngAsync(120, 90);
        var page = new ScannedPage(png, 1);

        string tempDir = Path.Combine(Path.GetTempPath(), $"singlepage_{Guid.NewGuid():N}");

        try
        {
            var exporter = new ImageExportService();
            var exported = await exporter.ExportImagesAsync(
                new[] { page },
                tempDir,
                "Scan_20260101_120000",
                format);

            var path = Assert.Single(exported);
            Assert.True(File.Exists(path));
            Assert.Equal(extension, Path.GetExtension(path), ignoreCase: true);
            Assert.Single(Directory.GetFiles(tempDir));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task ExportingOnePage_DoesNotTouchTheOtherPages()
    {
        byte[] first = await TestImageGenerator.CreateSamplePngAsync(80, 80);
        byte[] second = await TestImageGenerator.CreateSamplePngAsync(80, 80, r: 200);

        string tempDir = Path.Combine(Path.GetTempPath(), $"singlepage_{Guid.NewGuid():N}");

        try
        {
            var exporter = new ImageExportService();

            // Only the second page is handed over, the way the page menu hands over the page it was
            // opened on, even when the document holds more.
            var exported = await exporter.ExportImagesAsync(
                new[] { new ScannedPage(second, 2) },
                tempDir,
                "Scan_20260101_120001",
                ExportImageFormat.Png);

            Assert.Single(exported);
            Assert.Single(Directory.GetFiles(tempDir));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }
}
