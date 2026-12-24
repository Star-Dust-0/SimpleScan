using System.IO;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace SimpleScan.Core.Processing;

public static class ImageProcessingHelper
{
    public static Task<byte[]> RotateImageAsync(byte[] imageBytes, int rotationDegrees, string outputFormat = "png", int jpegQuality = 90)
        => RotateCoreAsync(imageBytes, null, rotationDegrees, outputFormat, jpegQuality);

    /// <summary>
    /// Turns a page that is already on disk. The page is read through a file stream, so nothing is
    /// copied into memory before the decoder opens it.
    /// </summary>
    public static Task<byte[]> RotateImageFileAsync(string imageFilePath, int rotationDegrees, string outputFormat = "png", int jpegQuality = 90)
        => RotateCoreAsync(null, imageFilePath, rotationDegrees, outputFormat, jpegQuality);

    public static Task<(int width, int height, double dpiX, double dpiY)> GetImageDimensionsAsync(byte[] imageBytes)
        => GetDimensionsCoreAsync(imageBytes, null);

    public static Task<(int width, int height, double dpiX, double dpiY)> GetImageDimensionsFromFileAsync(string imageFilePath)
        => GetDimensionsCoreAsync(null, imageFilePath);

    /// <summary>
    /// Opens a page for reading. A page on disk is opened as a file stream; bytes that only exist in
    /// memory (a fresh scan, or a test) are wrapped without re-encoding.
    /// </summary>
    public static async Task<IRandomAccessStream> OpenReadAsync(byte[]? imageBytes, string? imageFilePath)
    {
        if (!string.IsNullOrEmpty(imageFilePath) && File.Exists(imageFilePath))
        {
            return await FileRandomAccessStream.OpenAsync(imageFilePath, FileAccessMode.Read);
        }

        var stream = new InMemoryRandomAccessStream();
        if (imageBytes is { Length: > 0 })
        {
            using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(imageBytes);
                await writer.StoreAsync();
                await writer.FlushAsync();
            }
        }

        stream.Seek(0);
        return stream;
    }

    private static async Task<byte[]> RotateCoreAsync(byte[]? imageBytes, string? imageFilePath, int rotationDegrees, string outputFormat, int jpegQuality)
    {
        int normalizedRotation = ((rotationDegrees % 360) + 360) % 360;

        // The bytes are always re-encoded: a scanner hands back a BMP, and passing that through
        // unchanged is what made PDFs carry 10-20 MB of raw bitmap per page.
        using var inStream = await OpenReadAsync(imageBytes, imageFilePath);
        var decoder = await BitmapDecoder.CreateAsync(inStream);

        var transform = new BitmapTransform();
        transform.Rotation = normalizedRotation switch
        {
            90 => BitmapRotation.Clockwise90Degrees,
            180 => BitmapRotation.Clockwise180Degrees,
            270 => BitmapRotation.Clockwise270Degrees,
            _ => BitmapRotation.None
        };

        bool isJpeg = string.Equals(outputFormat, "jpg", StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(outputFormat, "jpeg", StringComparison.OrdinalIgnoreCase);

        // The JPEG encoder rejects straight or premultiplied alpha, so alpha is dropped there.
        var alphaMode = isJpeg ? BitmapAlphaMode.Ignore : decoder.BitmapAlphaMode;

        var pixelData = await decoder.GetPixelDataAsync(
            decoder.BitmapPixelFormat,
            alphaMode,
            transform,
            ExifOrientationMode.IgnoreExifOrientation,
            ColorManagementMode.ColorManageToSRgb);

        byte[] pixels = pixelData.DetachPixelData();

        uint rotatedWidth = (normalizedRotation == 90 || normalizedRotation == 270)
            ? decoder.PixelHeight
            : decoder.PixelWidth;

        uint rotatedHeight = (normalizedRotation == 90 || normalizedRotation == 270)
            ? decoder.PixelWidth
            : decoder.PixelHeight;

        using var outStream = new InMemoryRandomAccessStream();
        Guid encoderId = isJpeg ? BitmapEncoder.JpegEncoderId : BitmapEncoder.PngEncoderId;

        // The JPEG encoder takes its quality from a property set; PNG is lossless and ignores it.
        BitmapEncoder encoder;
        if (isJpeg)
        {
            var properties = new BitmapPropertySet
            {
                { "ImageQuality", new BitmapTypedValue(Math.Clamp(jpegQuality, 1, 100) / 100.0, PropertyType.Single) }
            };
            encoder = await BitmapEncoder.CreateAsync(encoderId, outStream, properties);
        }
        else
        {
            encoder = await BitmapEncoder.CreateAsync(encoderId, outStream);
        }
        encoder.SetPixelData(
            decoder.BitmapPixelFormat,
            alphaMode,
            rotatedWidth,
            rotatedHeight,
            decoder.DpiX,
            decoder.DpiY,
            pixels);

        await encoder.FlushAsync();

        var resultBytes = new byte[outStream.Size];
        using var reader = new DataReader(outStream.GetInputStreamAt(0));
        await reader.LoadAsync((uint)outStream.Size);
        reader.ReadBytes(resultBytes);

        return resultBytes;
    }

    private static async Task<(int width, int height, double dpiX, double dpiY)> GetDimensionsCoreAsync(byte[]? imageBytes, string? imageFilePath)
    {
        try
        {
            using var stream = await OpenReadAsync(imageBytes, imageFilePath);
            var decoder = await BitmapDecoder.CreateAsync(stream);
            return ((int)decoder.PixelWidth, (int)decoder.PixelHeight, decoder.DpiX, decoder.DpiY);
        }
        catch
        {
            return (0, 0, 300, 300);
        }
    }
}
