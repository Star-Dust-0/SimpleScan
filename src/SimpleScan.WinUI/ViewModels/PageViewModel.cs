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
    private readonly ScannedPage _model;
    private ImageSource? _previewImage;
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

    public bool HasOcr => _model.Ocr != null && _model.Ocr.HasText;

    public string OcrText => _model.Ocr?.FullText ?? string.Empty;

    public PageViewModel(ScannedPage model, int displayPageNumber)
    {
        _model = model;
        _displayPageNumber = displayPageNumber;
    }

    public async Task LoadPreviewAsync()
    {
        PreviewImage = await CreateImageAsync(_model.RawImageBytes);
    }

    public async Task RotateClockwiseAsync()
    {
        _model.RotateClockwise();
        await RefreshImageAsync();
    }

    public async Task RotateCounterClockwiseAsync()
    {
        _model.RotateCounterClockwise();
        await RefreshImageAsync();
    }

    public async Task RefreshImageAsync()
    {
        byte[] processed = await ImageProcessingHelper.RotateImageAsync(_model.RawImageBytes, _model.RotationDegrees, "png");
        PreviewImage = await CreateImageAsync(processed);
        OnPropertyChanged(nameof(RotationDegrees));
    }

    private static async Task<ImageSource> CreateImageAsync(byte[] bytes)
    {
        var bitmap = new BitmapImage();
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
