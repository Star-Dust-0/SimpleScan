namespace SimpleScan.Core.Processing;

/// <summary>
/// Turns a page that was captured sideways so it stands upright before anything reads it. Doing it
/// on the pixels, once, is what keeps OCR on upright text and the preview right from the first frame.
/// </summary>
public static class AutoOrientNormalizer
{
    /// <summary>A page wider than it is tall came off the glass sideways.</summary>
    public static bool ShouldRotate(int pixelWidth, int pixelHeight)
        => pixelWidth > 0 && pixelHeight > 0 && pixelWidth > pixelHeight;

    /// <summary>
    /// The page turned upright, with its new size. A page that is already upright, or auto orient
    /// being off, returns the same bytes and the size they already have.
    /// </summary>
    public static async Task<(byte[] Bytes, int Width, int Height)> NormalizeAsync(
        byte[] imageBytes, bool autoOrient, string format = "png")
    {
        if (imageBytes == null || imageBytes.Length == 0)
        {
            return (imageBytes ?? Array.Empty<byte>(), 0, 0);
        }

        var (width, height, _, _) = await ImageProcessingHelper.GetImageDimensionsAsync(imageBytes);
        if (!autoOrient || !ShouldRotate(width, height))
        {
            return (imageBytes, width, height);
        }

        byte[] rotated = await ImageProcessingHelper.RotateImageAsync(imageBytes, 90, format);
        var (rotatedWidth, rotatedHeight, _, _) = await ImageProcessingHelper.GetImageDimensionsAsync(rotated);
        return (rotated, rotatedWidth, rotatedHeight);
    }
}
