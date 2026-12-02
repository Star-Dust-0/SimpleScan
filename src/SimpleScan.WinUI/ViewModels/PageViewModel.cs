using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using SimpleScan.Core.Models;
using SimpleScan.Core.Processing;
using Windows.Storage.Streams;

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

    public string PageLabel => $"Page {DisplayPageNumber}";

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

    public async Task LoadImagesAsync() => await LoadFromAsync(_model.RawImageBytes);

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

    private async Task RefreshAsync()
    {
        byte[] processed = await ImageProcessingHelper.RotateImageAsync(_model.RawImageBytes, _model.RotationDegrees, "png");
        await LoadFromAsync(processed);
        OnPropertyChanged(nameof(RotationDegrees));
    }

    private async Task LoadFromAsync(byte[] bytes)
    {
        PreviewImage = await CreateImageAsync(bytes, PreviewDecodeWidth);
        ThumbnailImage = await CreateImageAsync(bytes, ThumbnailDecodeWidth);
    }

    private static async Task<ImageSource> CreateImageAsync(byte[] bytes, int decodeWidth)
    {
        var bitmap = new BitmapImage
        {
            DecodePixelType = DecodePixelType.Physical,
            DecodePixelWidth = decodeWidth
        };

        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(bytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
        }

        stream.Seek(0);
        await bitmap.SetSourceAsync(stream);
        return bitmap;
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
