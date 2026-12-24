using SimpleScan.Core.Models;
using SimpleScan.Core.Processing;

namespace SimpleScan.Tests;

/// <summary>
/// The OCR boxes are measured on the scan as it was captured. These tests pin down that a box on a
/// non-square page lands inside the page after a quarter, half or three-quarter turn.
/// </summary>
public class OcrTextTransformTests
{
    private const double SourceWidth = 1200;
    private const double SourceHeight = 1800;

    private static readonly OcrRect Box = new(100, 200, 300, 40);

    [Fact]
    public void NoRotation_LeavesTheBoxAlone()
    {
        var transform = new OcrTextTransform(0, SourceWidth, SourceHeight);

        Assert.Equal(SourceWidth, transform.RotatedWidth);
        Assert.Equal(SourceHeight, transform.RotatedHeight);
        Assert.Equal(Box, transform.Map(Box));
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void QuarterTurns_KeepTheBoxInsideTheRotatedPage(int rotation)
    {
        var transform = new OcrTextTransform(rotation, SourceWidth, SourceHeight);
        var mapped = transform.Map(Box);

        Assert.InRange(mapped.X, 0, transform.RotatedWidth);
        Assert.InRange(mapped.Y, 0, transform.RotatedHeight);
        Assert.InRange(mapped.X + mapped.Width, 0, transform.RotatedWidth);
        Assert.InRange(mapped.Y + mapped.Height, 0, transform.RotatedHeight);
    }

    [Fact]
    public void QuarterTurn_SwapsThePageSides()
    {
        var transform = new OcrTextTransform(90, SourceWidth, SourceHeight);

        Assert.Equal(SourceHeight, transform.RotatedWidth);
        Assert.Equal(SourceWidth, transform.RotatedHeight);
    }

    [Fact]
    public void QuarterTurn_MapsTheTopLeftCornerToTheTopRight()
    {
        var transform = new OcrTextTransform(90, SourceWidth, SourceHeight);

        // The top-left of the scan becomes the top-right of the page after a clockwise turn.
        var mapped = transform.Map(new OcrRect(0, 0, 100, 20));

        Assert.Equal(SourceHeight - 20, mapped.X, 6);
        Assert.Equal(0, mapped.Y, 6);
        Assert.Equal(20, mapped.Width, 6);
        Assert.Equal(100, mapped.Height, 6);
    }

    [Fact]
    public void HalfTurn_MirrorsTheBox()
    {
        var transform = new OcrTextTransform(180, SourceWidth, SourceHeight);
        var mapped = transform.Map(Box);

        Assert.Equal(SourceWidth - (Box.X + Box.Width), mapped.X, 6);
        Assert.Equal(SourceHeight - (Box.Y + Box.Height), mapped.Y, 6);
    }

    [Fact]
    public void ThreeQuarterTurn_MapsTheCornerBackIntoThePage()
    {
        var transform = new OcrTextTransform(270, SourceWidth, SourceHeight);
        var mapped = transform.Map(new OcrRect(0, 0, 100, 20));

        Assert.Equal(0, mapped.X, 6);
        Assert.Equal(SourceWidth - 100, mapped.Y, 6);
    }
}
