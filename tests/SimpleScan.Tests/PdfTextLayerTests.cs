using SimpleScan.Core.Export;
using SimpleScan.Core.Models;
using UglyToad.PdfPig;

namespace SimpleScan.Tests;

public class PdfTextLayerTests
{
    private static OcrResult SampleOcr() => new(
        "Invoice total 42.50",
        new List<OcrLine>
        {
            new("Invoice total 42.50", new List<OcrWord>
            {
                new("Invoice", new OcrRect(20, 20, 90, 24)),
                new("total", new OcrRect(120, 20, 70, 24)),
                new("42.50", new OcrRect(200, 20, 80, 24))
            }, new OcrRect(20, 20, 260, 24))
        },
        "en-US");

    private static string ExtractText(string pdfPath)
    {
        using var document = PdfDocument.Open(pdfPath);
        return string.Join(" ", document.GetPages().Select(p => p.Text));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(270)]
    public async Task ExportedPdf_ContainsSearchableTextLayer(int rotationDegrees)
    {
        byte[] pngBytes = await TestImageGenerator.CreateSamplePngAsync(600, 800);

        var page = new ScannedPage(pngBytes, 1, 300, 600, 800) { Ocr = SampleOcr() };
        for (int i = 0; i < rotationDegrees / 90; i++) page.RotateClockwise();

        string tempPdf = Path.Combine(Path.GetTempPath(), $"textlayer_{Guid.NewGuid():N}.pdf");
        try
        {
            await new PdfExportService().ExportToPdfAsync(new[] { page }, tempPdf, embedOcrText: true);

            string text = ExtractText(tempPdf);
            Assert.Contains("Invoice", text, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("42.50", text);
        }
        finally
        {
            if (File.Exists(tempPdf)) File.Delete(tempPdf);
        }
    }

    [Fact]
    public async Task ExportedPdf_WithoutOcr_HasNoTextLayer()
    {
        byte[] pngBytes = await TestImageGenerator.CreateSamplePngAsync(300, 400);
        var page = new ScannedPage(pngBytes, 1, 300, 300, 400);

        string tempPdf = Path.Combine(Path.GetTempPath(), $"noocr_{Guid.NewGuid():N}.pdf");
        try
        {
            await new PdfExportService().ExportToPdfAsync(new[] { page }, tempPdf, embedOcrText: false);
            Assert.DoesNotContain("Invoice", ExtractText(tempPdf), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (File.Exists(tempPdf)) File.Delete(tempPdf);
        }
    }
}
