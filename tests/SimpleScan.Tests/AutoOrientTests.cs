using SimpleScan.Core.Processing;

namespace SimpleScan.Tests;

public class AutoOrientTests
{
    [Theory]
    [InlineData(1800, 1200, true)]
    [InlineData(1200, 1800, false)]
    [InlineData(1000, 1000, false)]
    [InlineData(0, 0, false)]
    public void ShouldRotate_OnlyForLandscapePages(int width, int height, bool expected)
        => Assert.Equal(expected, AutoOrientNormalizer.ShouldRotate(width, height));

    [Fact]
    public async Task Normalize_TurnsALandscapePageUpright()
    {
        byte[] landscape = await TestImageGenerator.CreateSamplePngAsync(400, 200);

        var (bytes, width, height) = await AutoOrientNormalizer.NormalizeAsync(landscape, autoOrient: true);

        Assert.Equal(200, width);
        Assert.Equal(400, height);
        Assert.NotSame(landscape, bytes);
        Assert.True(bytes.Length > 0);
    }

    [Fact]
    public async Task Normalize_LeavesAnUprightPageUntouched()
    {
        byte[] portrait = await TestImageGenerator.CreateSamplePngAsync(200, 400);

        var (bytes, width, height) = await AutoOrientNormalizer.NormalizeAsync(portrait, autoOrient: true);

        Assert.Equal(200, width);
        Assert.Equal(400, height);
        Assert.Same(portrait, bytes);
    }

    [Fact]
    public async Task Normalize_DoesNothingWhenTheSettingIsOff()
    {
        byte[] landscape = await TestImageGenerator.CreateSamplePngAsync(400, 200);

        var (bytes, width, height) = await AutoOrientNormalizer.NormalizeAsync(landscape, autoOrient: false);

        Assert.Equal(400, width);
        Assert.Equal(200, height);
        Assert.Same(landscape, bytes);
    }
}
