using SimpleScan.Core.Export;
using SimpleScan.Core.Models;
using UglyToad.PdfPig;

namespace SimpleScan.Tests;

public class PdfPageSizeTests
{
    private static async Task<(double Width, double Height)> ExportAndMeasureAsync(
        ScanPageSize outputPageSize, ScanOrientation orientation)
    {
        byte[] pngBytes = await TestImageGenerator.CreateSamplePngAsync(600, 800);
        var page = new ScannedPage(pngBytes, 1, 300, 600, 800);

        string tempPdf = Path.Combine(Path.GetTempPath(), $"pagesize_{Guid.NewGuid():N}.pdf");
        try
        {
            await new PdfExportService().ExportToPdfAsync(
                new[] { page }, tempPdf, embedOcrText: false,
                outputPageSize: outputPageSize, orientation: orientation);

            using var document = PdfDocument.Open(tempPdf);
            var first = document.GetPage(1);
            return (first.Width, first.Height);
        }
        finally
        {
            if (File.Exists(tempPdf)) File.Delete(tempPdf);
        }
    }

    [Fact]
    public async Task AutoSize_FollowsTheScan()
    {
        var (width, height) = await ExportAndMeasureAsync(ScanPageSize.Auto, ScanOrientation.Portrait);

        // 600 x 800 pixels at 300 DPI is 2 x 2.67 inches, so 144 x 192 points.
        Assert.Equal(144, width, 1);
        Assert.Equal(192, height, 1);
    }

    [Fact]
    public async Task FixedA4_UsesTheSheetSize()
    {
        var (width, height) = await ExportAndMeasureAsync(ScanPageSize.A4, ScanOrientation.Portrait);

        Assert.Equal(595, width, 1);
        Assert.Equal(842, height, 1);
    }

    [Fact]
    public async Task FixedA4_Landscape_SwapsTheSheet()
    {
        var (width, height) = await ExportAndMeasureAsync(ScanPageSize.A4, ScanOrientation.Landscape);

        Assert.Equal(842, width, 1);
        Assert.Equal(595, height, 1);
    }
}
