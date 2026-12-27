using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using SimpleScan.Core.Models;
using SimpleScan.WinUI.Services;
using SimpleScan.Core.Processing;
using Windows.Graphics.Imaging;

namespace SimpleScan.WinUI.ViewModels;

public sealed class PageViewModel : INotifyPropertyChanged
{
    // A 600 DPI A4 scan is about 7000 x 9900 pixels. Decoding that at full size costs roughly
    // 139 MB per page, so the preview and the thumbnail decode to the size they are shown at.
    private const int PreviewDecodeWidth = 1600;
    private const int ThumbnailDecodeWidth = 220;

    private readonly ScannedPage _model;
    private ImageSource? _previewImage;
    private ImageSource? _thumbnailImage;
    private bool _isSelected;
    private int _displayPageNumber;

    public ScannedPage Model => _model;

    public Guid Id => _model.Id;

    public int DisplayPageNumber
    {
        get => _displayPageNumber;
        set
        {
            if (SetField(ref _displayPageNumber, value)) OnPropertyChanged(nameof(PageLabel));
        }
    }

    public string PageLabel => Loc.Format("Page_Label", "Page {0}", DisplayPageNumber);

    public int RotationDegrees => _model.RotationDegrees;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }

    public ImageSource? PreviewImage
    {
        get => _previewImage;
        private set => SetField(ref _previewImage, value);
    }

    public ImageSource? ThumbnailImage
    {
        get => _thumbnailImage;
        private set => SetField(ref _thumbnailImage, value);
    }

    public bool HasOcr => _model.Ocr != null && _model.Ocr.HasText;

    public string OcrText => _model.Ocr?.FullText ?? string.Empty;

    public PageViewModel(ScannedPage model, int displayPageNumber)
    {
        _model = model;
        _displayPageNumber = displayPageNumber;
    }

    public async Task LoadImagesAsync()
    {
        PreviewImage = await DecodeAsync(_model, PreviewDecodeWidth);
        ThumbnailImage = await DecodeAsync(_model, ThumbnailDecodeWidth);
    }

    public async Task RotateClockwiseAsync()
    {
        _model.RotateClockwise();
        await RefreshAsync();
    }

    public async Task RotateCounterClockwiseAsync()
    {
        _model.RotateCounterClockwise();
        await RefreshAsync();
    }

    /// <summary>
    /// Turns the preview without re-encoding the page. The rotation is applied by the decoder while
    /// it builds the small image, so a rotate click never touches the full-resolution file.
    /// </summary>
    private async Task RefreshAsync()
    {
        var preview = await DecodeAsync(_model, PreviewDecodeWidth);
        var thumbnail = await DecodeAsync(_model, ThumbnailDecodeWidth);

        if (preview != null) PreviewImage = preview;
        if (thumbnail != null) ThumbnailImage = thumbnail;

        OnPropertyChanged(nameof(RotationDegrees));
    }

    private static async Task<ImageSource?> DecodeAsync(ScannedPage page, int decodeWidth)
    {
        try
        {
            byte[]? bytes = page.IsFileBacked ? null : await page.ReadImageBytesAsync();
            using var stream = await ImageProcessingHelper.OpenReadAsync(bytes, page.ImageFilePath);

            var decoder = await BitmapDecoder.CreateAsync(stream);
            if (decoder.PixelWidth == 0 || decoder.PixelHeight == 0) return null;

            double longest = Math.Max(decoder.PixelWidth, decoder.PixelHeight);
            double scale = Math.Min(1.0, decodeWidth / longest);

            var transform = new BitmapTransform
            {
                ScaledWidth = (uint)Math.Max(1, Math.Round(decoder.PixelWidth * scale)),
                ScaledHeight = (uint)Math.Max(1, Math.Round(decoder.PixelHeight * scale)),
                Rotation = page.RotationDegrees switch
                {
                    90 => BitmapRotation.Clockwise90Degrees,
                    180 => BitmapRotation.Clockwise180Degrees,
                    270 => BitmapRotation.Clockwise270Degrees,
                    _ => BitmapRotation.None
                }
            };

            // Copy pixels synchronously into a WriteableBitmap before disposing the SoftwareBitmap.
            // SoftwareBitmapSource keeps referencing the SoftwareBitmap for lazy GPU surface uploads
            // (AsyncCopyToSurfaceTask), so disposing the SoftwareBitmap early triggers RO_E_CLOSED
            // (0x80000013) and a native 0xC000027B fail-fast when switching views or pages.
            using var bitmap = await decoder.GetSoftwareBitmapAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Premultiplied,
                transform,
                ExifOrientationMode.IgnoreExifOrientation,
                ColorManagementMode.ColorManageToSRgb);

            var source = new WriteableBitmap(bitmap.PixelWidth, bitmap.PixelHeight);
            bitmap.CopyToBuffer(source.PixelBuffer);
            source.Invalidate();
            return source;
        }
        catch (Exception ex)
        {
            SimpleScan.WinUI.App.Log($"Page {page.PageNumber}: the preview could not be built ({ex.Message}).");
            return null;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}
