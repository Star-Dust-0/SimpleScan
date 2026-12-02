using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using SimpleScan.Core.Configuration;
using SimpleScan.Core.Export;
using SimpleScan.Core.Models;
using SimpleScan.Core.Ocr;
using SimpleScan.Core.Scanning;

namespace SimpleScan.WinUI.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly IScannerService _scannerService;
    private readonly IOcrService _ocrService;
    private readonly IPdfExportService _pdfExportService;
    private readonly IImageExportService _imageExportService;
    private readonly SettingsService _settingsService;

    private readonly ScanSettings _settings;
    private ScannerDevice? _selectedScanner;
    private PageViewModel? _selectedPage;
    private bool _isBusy;
    private string _statusMessage = "Looking for scanners...";
    private bool _enableOcr = true;
    private int _selectedDpi = 300;
    private ScanColorMode _selectedColorMode = ScanColorMode.Color;
    private bool _promptSaveLocation = true;
    private string _defaultSaveDirectory = string.Empty;
    private string _theme = "system";

    public ObservableCollection<ScannerDevice> Scanners { get; } = new();

    public ObservableCollection<PageViewModel> Pages { get; } = new();

    public ScannerDevice? SelectedScanner
    {
        get => _selectedScanner;
        set
        {
            if (!SetField(ref _selectedScanner, value)) return;
            OnPropertyChanged(nameof(CanScan));
            if (value != null)
            {
                _settings.SelectedDeviceId = value.Id;
                _settingsService.SaveSettings(_settings);
                StatusMessage = $"Ready. Active scanner: {value.Name}";
            }
        }
    }

    public PageViewModel? SelectedPage
    {
        get => _selectedPage;
        set
        {
            if (_selectedPage != null) _selectedPage.IsSelected = false;
            if (!SetField(ref _selectedPage, value)) return;
            if (_selectedPage != null) _selectedPage.IsSelected = true;
            OnPropertyChanged(nameof(HasSelectedPage));
        }
    }

    public bool HasSelectedPage => SelectedPage != null;

    public bool HasPages => Pages.Count > 0;

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (SetField(ref _isBusy, value)) OnPropertyChanged(nameof(CanScan));
        }
    }

    public bool CanScan => !IsBusy;

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetField(ref _statusMessage, value);
    }

    public bool EnableOcr
    {
        get => _enableOcr;
        set
        {
            if (!SetField(ref _enableOcr, value)) return;
            _settings.EnableOcr = value;
            _settingsService.SaveSettings(_settings);
        }
    }

    public int SelectedDpi
    {
        get => _selectedDpi;
        set
        {
            if (!SetField(ref _selectedDpi, value)) return;
            _settings.Dpi = value;
            _settingsService.SaveSettings(_settings);
        }
    }

    public ScanColorMode SelectedColorMode
    {
        get => _selectedColorMode;
        set
        {
            if (!SetField(ref _selectedColorMode, value)) return;
            _settings.ColorMode = value;
            _settingsService.SaveSettings(_settings);
        }
    }

    public bool PromptSaveLocation
    {
        get => _promptSaveLocation;
        set
        {
            if (!SetField(ref _promptSaveLocation, value)) return;
            _settings.PromptSaveLocation = value;
            _settingsService.SaveSettings(_settings);
        }
    }

    public string DefaultSaveDirectory
    {
        get => _defaultSaveDirectory;
        set
        {
            if (!SetField(ref _defaultSaveDirectory, value)) return;
            _settings.DefaultSaveDirectory = value;
            _settingsService.SaveSettings(_settings);
            OnPropertyChanged(nameof(DefaultSaveDirectoryDisplay));
        }
    }

    public string DefaultSaveDirectoryDisplay =>
        string.IsNullOrWhiteSpace(DefaultSaveDirectory) ? "Not set" : DefaultSaveDirectory;

    public string Theme
    {
        get => _theme;
        set
        {
            if (!SetField(ref _theme, value)) return;
            _settings.Theme = value;
            _settingsService.SaveSettings(_settings);
        }
    }

    public MainViewModel(
        IScannerService scannerService,
        IOcrService ocrService,
        IPdfExportService pdfExportService,
        IImageExportService imageExportService,
        SettingsService settingsService)
    {
        _scannerService = scannerService;
        _ocrService = ocrService;
        _pdfExportService = pdfExportService;
        _imageExportService = imageExportService;
        _settingsService = settingsService;

        _settings = _settingsService.LoadSettings();
        _selectedDpi = _settings.Dpi;
        _selectedColorMode = _settings.ColorMode;
        _enableOcr = _settings.EnableOcr;
        _promptSaveLocation = _settings.PromptSaveLocation;
        _defaultSaveDirectory = _settings.DefaultSaveDirectory;
        _theme = string.IsNullOrWhiteSpace(_settings.Theme) ? "system" : _settings.Theme;

        Pages.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasPages));
            RenumberPages();
        };
    }

    public async Task InitializeAsync()
    {
        await RefreshScannersAsync();
    }

    public async Task RefreshScannersAsync()
    {
        IsBusy = true;
        StatusMessage = "Looking for available scanners...";
        try
        {
            var devices = await _scannerService.GetDevicesAsync();
            Scanners.Clear();
            foreach (var device in devices) Scanners.Add(device);

            if (Scanners.Count > 0)
            {
                var target = Scanners.FirstOrDefault(s => s.Id == _settings.SelectedDeviceId)
                             ?? Scanners.FirstOrDefault(s => s.IsDefault)
                             ?? Scanners[0];
                SelectedScanner = target;
            }
            else
            {
                SelectedScanner = null;
                StatusMessage = "No scanners detected. Make sure your printer is turned on and connected by USB or Wi-Fi.";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = "Could not look for scanners: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ScanPageAsync()
    {
        if (SelectedScanner == null)
        {
            StatusMessage = "Select a scanner before scanning.";
            return;
        }

        IsBusy = true;
        var progress = new Progress<string>(message => StatusMessage = message);
        try
        {
            var settings = new ScanSettings
            {
                SelectedDeviceId = SelectedScanner.Id,
                Dpi = SelectedDpi,
                ColorMode = SelectedColorMode,
                EnableOcr = EnableOcr
            };

            byte[] imageBytes = await _scannerService.ScanPageAsync(SelectedScanner.Id, settings, progress);
            int pageNumber = Pages.Count + 1;
            var scannedPage = new ScannedPage(imageBytes, pageNumber, SelectedDpi);

            if (EnableOcr)
            {
                StatusMessage = "Recognizing text with Windows OCR...";
                try
                {
                    var ocr = await _ocrService.RecognizeTextAsync(imageBytes, _settings.OcrLanguage);
                    scannedPage.Ocr = ocr;
                }
                catch (Exception ocrEx)
                {
                    StatusMessage = "Warning: text recognition was skipped (" + ocrEx.Message + ")";
                }
            }

            var pageViewModel = new PageViewModel(scannedPage, pageNumber);
            await pageViewModel.LoadPreviewAsync();
            Pages.Add(pageViewModel);
            SelectedPage = pageViewModel;

            StatusMessage = $"Page {pageNumber} scanned at {SelectedDpi} DPI.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Scan cancelled.";
        }
        catch (Exception ex)
        {
            StatusMessage = "Scan failed: " + ex.Message;
            throw;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void DeletePage(PageViewModel? page)
    {
        if (page == null) return;
        int index = Pages.IndexOf(page);
        Pages.Remove(page);

        if (Pages.Count > 0) SelectedPage = index < Pages.Count ? Pages[index] : Pages[^1];
        else SelectedPage = null;

        StatusMessage = "Page deleted.";
    }

    public void ClearAllPages()
    {
        if (Pages.Count == 0) return;
        Pages.Clear();
        SelectedPage = null;
        StatusMessage = "All pages cleared.";
    }

    public string SuggestedPdfName() => $"Scan_{DateTime.Now:yyyyMMdd_HHmmss}.pdf";

    public string SuggestedImageBaseName() => $"Scan_{DateTime.Now:yyyyMMdd_HHmmss}";

    public async Task SaveAsPdfAsync(string targetPath)
    {
        if (Pages.Count == 0) throw new InvalidOperationException("Scan at least one page first.");

        IsBusy = true;
        var progress = new Progress<string>(message => StatusMessage = message);
        try
        {
            var models = Pages.Select(p => p.Model).ToList();
            await _pdfExportService.ExportToPdfAsync(models, targetPath, EnableOcr, progress);
            StatusMessage = $"PDF saved: {Path.GetFileName(targetPath)}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<IReadOnlyList<string>> SaveAsImagesAsync(string targetFolder)
    {
        if (Pages.Count == 0) throw new InvalidOperationException("Scan at least one page first.");

        IsBusy = true;
        var progress = new Progress<string>(message => StatusMessage = message);
        try
        {
            Directory.CreateDirectory(targetFolder);
            var models = Pages.Select(p => p.Model).ToList();
            var exported = await _imageExportService.ExportImagesAsync(
                models, targetFolder, SuggestedImageBaseName(), ExportImageFormat.Jpeg, progress);
            StatusMessage = $"Saved {exported.Count} images to {targetFolder}";
            return exported;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public string BuildOcrText()
    {
        if (SelectedPage is { HasOcr: true }) return SelectedPage.OcrText;

        var pagesWithText = Pages.Where(p => p.HasOcr).ToList();
        if (pagesWithText.Count == 0) return string.Empty;
        if (pagesWithText.Count == 1) return pagesWithText[0].OcrText;

        return string.Join("\n\n--- Page break ---\n\n", pagesWithText.Select(p => p.OcrText));
    }

    public string EnsureSaveDirectory()
    {
        if (string.IsNullOrWhiteSpace(DefaultSaveDirectory))
        {
            DefaultSaveDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "Scanned Documents");
        }

        if (!Directory.Exists(DefaultSaveDirectory)) Directory.CreateDirectory(DefaultSaveDirectory);
        return DefaultSaveDirectory;
    }

    private void RenumberPages()
    {
        for (int i = 0; i < Pages.Count; i++)
        {
            Pages[i].DisplayPageNumber = i + 1;
            Pages[i].Model.PageNumber = i + 1;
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
