using SimpleScan.Core.Models;

namespace SimpleScan.Core.Processing;

/// <summary>
/// Maps OCR word boxes from the scanned image onto the page after rotation, so the
/// invisible text layer still lines up when a page was rotated before export.
/// </summary>
public readonly struct OcrTextTransform
{
    private readonly int _rotation;
    private readonly double _sourceWidth;
    private readonly double _sourceHeight;

    public OcrTextTransform(int rotationDegrees, double sourceWidth, double sourceHeight)
    {
        _rotation = ((rotationDegrees % 360) + 360) % 360;
        _sourceWidth = sourceWidth;
        _sourceHeight = sourceHeight;
    }

    public double RotatedWidth => _rotation is 90 or 270 ? _sourceHeight : _sourceWidth;

    public double RotatedHeight => _rotation is 90 or 270 ? _sourceWidth : _sourceHeight;

    public OcrRect Map(OcrRect rect)
    {
        return _rotation switch
        {
            90 => new OcrRect(_sourceHeight - (rect.Y + rect.Height), rect.X, rect.Height, rect.Width),
            180 => new OcrRect(_sourceWidth - (rect.X + rect.Width), _sourceHeight - (rect.Y + rect.Height), rect.Width, rect.Height),
            270 => new OcrRect(rect.Y, _sourceWidth - (rect.X + rect.Width), rect.Height, rect.Width),
            _ => rect
        };
    }
}
