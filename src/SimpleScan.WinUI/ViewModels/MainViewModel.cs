using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using SimpleScan.Core.Configuration;
using SimpleScan.Core.Export;
using SimpleScan.Core.Models;
using SimpleScan.Core.Processing;
using SimpleScan.Core.Ocr;
using SimpleScan.Core.Scanning;
using SimpleScan.Core.Storage;
using SimpleScan.WinUI.Services;

namespace SimpleScan.WinUI.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private static readonly TimeSpan ScanTimeout = TimeSpan.FromMinutes(2);

    private readonly IScannerService _scannerService;
    private readonly IOcrService _ocrService;
    private readonly IPdfExportService _pdfExportService;
    private readonly IImageExportService _imageExportService;
    private readonly SettingsService _settingsService;
    private readonly ScanSessionStore _sessionStore;
    private ScannerCapabilities _capabilities = ScannerCapabilities.Unknown;
    private bool _supportsPreview;

    private readonly ScanSettings _settings;
    private ScannerDevice? _selectedScanner;
    private PageViewModel? _selectedPage;
    private PageViewModel? _previewPage;
    private bool _isBusy;
    private bool _isScanning;
    private bool _isCancelling;
    private string _statusMessage = "Looking for scanners...";
    private bool _enableOcr = true;
    private int _selectedDpi = 300;
    private DocumentSource _selectedSource = DocumentSource.Flatbed;
    private ScanItemType _selectedItemType = ScanItemType.Document;
    private ScanPageSides _selectedPageSides = ScanPageSides.OneSided;
    private ScanPageSize _selectedPageSize = ScanPageSize.A4;
    private bool _autoOrient = true;
    private ScanPageSize _outputPageSize = ScanPageSize.Auto;
    private ScanOrientation _outputOrientation = ScanOrientation.Portrait;
    private ScanColorMode _selectedColorMode = ScanColorMode.Color;
    private bool _promptSaveLocation = true;
    private string _defaultSaveDirectory = string.Empty;
    private string _theme = "system";
    private string _backdrop = "micaalt";
    private bool _autoCheckUpdates = true;
    private string _previewViewMode = "single";
    private string _imageFormat = "jpg";
    private int _jpegQuality = 90;
    private string _language = "en";
    private string _selectedOcrLanguage = "en-US";
    private bool _ocrAvailable = true;
    private CancellationTokenSource? _scanCancellation;
    private readonly SemaphoreSlim _settingsGate = new(1, 1);
    private IReadOnlyList<ScannerDevice> _lastDevices = Array.Empty<ScannerDevice>();
    private int _settingsSavePending;
    private bool _refreshingScanners;
    private bool _refreshPending;
    private int _capabilitiesVersion;
    private bool _suppressPageCollectionNotifications;

    public ObservableCollection<ScannerDevice> Scanners { get; } = new();

    public ObservableCollection<PageViewModel> Pages { get; } = new();

    /// <summary>Every scanner the app has seen, with how it is shown and ordered.</summary>
    public ObservableCollection<ScannerPreference> ScannerSettings { get; } = new();

    /// <summary>OCR languages installed on this PC. Empty when Windows OCR has none.</summary>
    public ObservableCollection<string> OcrLanguages { get; } = new();

    /// <summary>The resolutions the active scanner reports. Falls back to the standard four.</summary>
    public ObservableCollection<int> AvailableDpis { get; } = new();

    /// <summary>The colour modes the active scanner reports.</summary>
    public ObservableCollection<ScanColorMode> AvailableColorModes { get; } = new();

    /// <summary>What the active scanner says it can do, asked of the device itself.</summary>
    public ScannerCapabilities Capabilities
    {
        get => _capabilities;
        private set
        {
            if (!SetField(ref _capabilities, value)) return;
            OnPropertyChanged(nameof(SupportsFeeder));
            OnPropertyChanged(nameof(SupportsDuplex));
            OnPropertyChanged(nameof(SupportsPreview));
        }
    }

    public bool SupportsFeeder => _capabilities.SupportsFeeder;

    public bool SupportsDuplex => _capabilities.SupportsDuplex;

    public bool SupportsPreview => _supportsPreview;

    /// <summary>Set by the window so work that finishes off the UI thread can report back safely.</summary>
    public Action<Action>? UiDispatch { get; set; }

    public ScannerDevice? SelectedScanner
    {
        get => _selectedScanner;
        set => ApplySelectedScanner(value, persist: true);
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
            OnPropertyChanged(nameof(DisplayedPage));
        }
    }

    /// <summary>A low-resolution look shown in place of the document until a page is scanned.</summary>
    public PageViewModel? PreviewPage
    {
        get => _previewPage;
        private set
        {
            if (!SetField(ref _previewPage, value)) return;
            OnPropertyChanged(nameof(DisplayedPage));
            OnPropertyChanged(nameof(HasDisplayedPage));
        }
    }

    /// <summary>What the canvas shows: a preview when there is one, otherwise the selected page.</summary>
    public PageViewModel? DisplayedPage => PreviewPage ?? SelectedPage;

    public bool HasDisplayedPage => DisplayedPage != null;

    public bool HasSelectedPage => SelectedPage != null;

    public bool HasPages => Pages.Count > 0;

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (SetField(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(CanScan));
                OnPropertyChanged(nameof(CanStartScan));
            }
        }
    }

    public bool IsScanning
    {
        get => _isScanning;
        private set => SetField(ref _isScanning, value);
    }

    public bool IsCancelling
    {
        get => _isCancelling;
        private set => SetField(ref _isCancelling, value);
    }

    public bool CanScan => !IsBusy;

    /// <summary>
    /// Whether a scan can start now: a scanner is picked and nothing else is running. This is the
    /// one rule the Scan button and the shortcuts both read, so the button cannot disagree with what
    /// pressing it would do.
    /// </summary>
    public bool CanStartScan => !IsBusy && SelectedScanner != null;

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
            SaveSettings();
        }
    }

    public int SelectedDpi
    {
        get => _selectedDpi;
        set
        {
            if (!SetField(ref _selectedDpi, value)) return;
            _settings.Dpi = value;
            SaveSettings();
        }
    }

    public ScanColorMode SelectedColorMode
    {
        get => _selectedColorMode;
        set
        {
            if (!SetField(ref _selectedColorMode, value)) return;
            _settings.ColorMode = value;
            SaveSettings();
        }
    }

    public IReadOnlyList<DocumentSource> DocumentSources { get; } = new[] { DocumentSource.Flatbed, DocumentSource.Feeder };

    public ScanItemType SelectedItemType
    {
        get => _selectedItemType;
        set
        {
            if (!SetField(ref _selectedItemType, value)) return;
            _settings.ItemType = value;
            ApplyItemTypeDefaults(value);
            SaveSettings();
        }
    }

    public ScanPageSize SelectedOutputPageSize
    {
        get => _outputPageSize;
        set
        {
            if (!SetField(ref _outputPageSize, value)) return;
            _settings.OutputPageSize = value;
            SaveSettings();
        }
    }

    public ScanOrientation SelectedOutputOrientation
    {
        get => _outputOrientation;
        set
        {
            if (!SetField(ref _outputOrientation, value)) return;
            _settings.OutputOrientation = value;
            SaveSettings();
        }
    }

    public ScanPageSides SelectedPageSides
    {
        get => _selectedPageSides;
        set
        {
            if (!SetField(ref _selectedPageSides, value)) return;
            _settings.PageSides = value;
            SaveSettings();
        }
    }

    public ScanPageSize SelectedPageSize
    {
        get => _selectedPageSize;
        set
        {
            if (!SetField(ref _selectedPageSize, value)) return;
            _settings.PageSize = value;
            SaveSettings();
        }
    }

    public bool AutoOrient
    {
        get => _autoOrient;
        set
        {
            if (!SetField(ref _autoOrient, value)) return;
            _settings.AutoOrient = value;
            SaveSettings();
        }
    }

    /// <summary>An item type is a starting point, not a lock: it picks a resolution and colour mode.</summary>
    private void ApplyItemTypeDefaults(ScanItemType itemType)
    {
        switch (itemType)
        {
            case ScanItemType.Photo:
                SelectedDpi = 600;
                SelectedColorMode = ScanColorMode.Color;
                break;
            case ScanItemType.Text:
                SelectedDpi = 300;
                SelectedColorMode = ScanColorMode.Grayscale;
                break;
            default:
                SelectedDpi = 300;
                SelectedColorMode = ScanColorMode.Color;
                break;
        }
    }

    public DocumentSource SelectedSource
    {
        get => _selectedSource;
        set
        {
            if (!SetField(ref _selectedSource, value)) return;
            _settings.Source = value;
            SaveSettings();
        }
    }

    public bool OcrAvailable
    {
        get => _ocrAvailable;
        private set => SetField(ref _ocrAvailable, value);
    }

    public string SelectedOcrLanguage
    {
        get => _selectedOcrLanguage;
        set
        {
            if (string.IsNullOrWhiteSpace(value) || !SetField(ref _selectedOcrLanguage, value)) return;
            _settings.OcrLanguage = value;
            SaveSettings();
        }
    }

    public bool PromptSaveLocation
    {
        get => _promptSaveLocation;
        set
        {
            if (!SetField(ref _promptSaveLocation, value)) return;
            _settings.PromptSaveLocation = value;
            SaveSettings();
        }
    }

    public string DefaultSaveDirectory
    {
        get => _defaultSaveDirectory;
        set
        {
            if (!SetField(ref _defaultSaveDirectory, value)) return;
            _settings.DefaultSaveDirectory = value;
            SaveSettings();
            OnPropertyChanged(nameof(DefaultSaveDirectoryDisplay));
        }
    }

    public string DefaultSaveDirectoryDisplay =>
        string.IsNullOrWhiteSpace(DefaultSaveDirectory) ? "Not set" : DefaultSaveDirectory;

    public string Language
    {
        get => _language;
        set
        {
            string normalized = string.Equals(value, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ar";
            if (!SetField(ref _language, normalized)) return;
            _settings.Language = normalized;
            SaveSettings();
        }
    }

    /// <summary>Default format for Save as images: "jpg" or "png".</summary>
    public string ImageFormat
    {
        get => _imageFormat;
        set
        {
            string normalized = string.Equals(value, "png", StringComparison.OrdinalIgnoreCase) ? "png" : "jpg";
            if (!SetField(ref _imageFormat, normalized)) return;
            _settings.ImageFormat = normalized;
            SaveSettings();
        }
    }

    /// <summary>JPEG quality, 1-100.</summary>
    public int JpegQuality
    {
        get => _jpegQuality;
        set
        {
            int clamped = Math.Clamp(value, 1, 100);
            if (!SetField(ref _jpegQuality, clamped)) return;
            _settings.JpegQuality = clamped;
            SaveSettings();
        }
    }

    public string PreviewViewMode
    {
        get => _previewViewMode;
        set
        {
            string normalized = NormalizeViewMode(value);
            if (!SetField(ref _previewViewMode, normalized)) return;
            _settings.PreviewViewMode = normalized;
            SaveSettings();
        }
    }

    /// <summary>Only the four layouts the preview knows; anything else falls back to a single page.</summary>
    /// <summary>Interface text from code, in the language the window is showing.</summary>
    private string L(string text) => Localization.Translate(text, Language);

    private static string NormalizeViewMode(string? mode) => mode is "grid" or "booklet" ? mode : "single";

    public bool AutoCheckUpdates
    {
        get => _autoCheckUpdates;
        set
        {
            if (!SetField(ref _autoCheckUpdates, value)) return;
            _settings.AutoCheckUpdates = value;
            SaveSettings();
        }
    }

    public string Backdrop
    {
        get => _backdrop;
        set
        {
            if (!SetField(ref _backdrop, value)) return;
            _settings.Backdrop = value;
            SaveSettings();
        }
    }

    public string Theme
    {
        get => _theme;
        set
        {
            if (!SetField(ref _theme, value)) return;
            _settings.Theme = value;
            SaveSettings();
        }
    }

    public MainViewModel(
        IScannerService scannerService,
        IOcrService ocrService,
        IPdfExportService pdfExportService,
        IImageExportService imageExportService,
        SettingsService settingsService,
        ScanSessionStore? sessionStore = null)
    {
        _scannerService = scannerService;
        _ocrService = ocrService;
        _pdfExportService = pdfExportService;
        _imageExportService = imageExportService;
        _settingsService = settingsService;
        _sessionStore = sessionStore ?? new ScanSessionStore();

        // A session folder left behind by a crash is removed on the first start of the day.
        _sessionStore.CleanOrphans();

        _settings = _settingsService.LoadSettings();
        SettingsService.Validate(_settings);

        _selectedDpi = _settings.Dpi;
        _selectedColorMode = _settings.ColorMode;
        _selectedSource = _settings.Source;
        _selectedItemType = _settings.ItemType;
        _selectedPageSides = _settings.PageSides;
        _selectedPageSize = _settings.PageSize;
        _autoOrient = _settings.AutoOrient;
        _outputPageSize = _settings.OutputPageSize;
        _outputOrientation = _settings.OutputOrientation;
        _enableOcr = _settings.EnableOcr;
        _promptSaveLocation = _settings.PromptSaveLocation;
        _defaultSaveDirectory = _settings.DefaultSaveDirectory;
        _theme = _settings.Theme;
        _backdrop = _settings.Backdrop;
        _autoCheckUpdates = _settings.AutoCheckUpdates;
        _previewViewMode = NormalizeViewMode(_settings.PreviewViewMode);
        _imageFormat = string.Equals(_settings.ImageFormat, "png", StringComparison.OrdinalIgnoreCase) ? "png" : "jpg";
        _jpegQuality = Math.Clamp(_settings.JpegQuality, 1, 100);
        _language = string.IsNullOrWhiteSpace(_settings.Language) ? "en" : _settings.Language;
        _statusMessage = Localization.Translate("Looking for available scanners...", _language);
        _selectedOcrLanguage = _settings.OcrLanguage;

        LoadScannerSettings();

        foreach (int dpi in ScannerCapabilities.Unknown.SupportedDpis) AvailableDpis.Add(dpi);
        foreach (var mode in ScannerCapabilities.Unknown.SupportedColorModes) AvailableColorModes.Add(mode);

        // Scanners that are plugged in or removed while the app runs are picked up without a refresh.
        _scannerService.DevicesChanged += (_, _) =>
        {
            if (UiDispatch != null) UiDispatch(() => _ = RefreshScannersAsync());
        };

        Pages.CollectionChanged += (_, _) =>
        {
            if (_suppressPageCollectionNotifications) return;
            RenumberPages();
            OnPropertyChanged(nameof(HasPages));
        };
    }

    // Settings change on every keystroke-sized step (a combo box, a toggle); write them a
    // moment later on a worker thread instead of blocking the UI on each change.
    private void SaveSettings()
    {
        if (Interlocked.Exchange(ref _settingsSavePending, 1) == 1) return;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(400);
                Interlocked.Exchange(ref _settingsSavePending, 0);

                await _settingsGate.WaitAsync();
                try
                {
                    if (_settingsService.SaveSettings(_settings)) return;

                    string? error = _settingsService.LastError;
                    if (error != null)
                    {
                        UiDispatch?.Invoke(() => StatusMessage = error);
                    }
                }
                finally
                {
                    _settingsGate.Release();
                }
            }
            catch
            {
                Interlocked.Exchange(ref _settingsSavePending, 0);
            }
        });
    }

    public async Task InitializeAsync()
    {
        LoadOcrLanguages();

        if (_settingsService.LastError != null)
        {
            StatusMessage = _settingsService.LastError;
        }

        await RefreshScannersAsync();
        await LoadDemoPagesIfRequestedAsync();
    }

    /// <summary>
    /// For CI smoke tests and screenshots: when SIMPLESCAN_DEMO_PAGE names one or more semicolon-separated
    /// image files, load them through the same storage, OCR, and preview decode path as a real scan so
    /// every toolbar button can be exercised on a machine without a physical scanner.
    /// </summary>
    private async Task LoadDemoPagesIfRequestedAsync()
    {
        string? raw = Environment.GetEnvironmentVariable("SIMPLESCAN_DEMO_PAGE");
        if (string.IsNullOrWhiteSpace(raw)) return;

        foreach (string candidate in raw.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!File.Exists(candidate)) continue;
            try
            {
                byte[] bytes = await File.ReadAllBytesAsync(candidate);
                var (normalized, width, height) = await AutoOrientNormalizer.NormalizeAsync(bytes, AutoOrient, "png");
                int pageNumber = Pages.Count + 1;
                string stored = await _sessionStore.SavePageAsync(normalized, pageNumber, "png");
                var page = new ScannedPage(stored, pageNumber, SelectedDpi, width, height);

                if (EnableOcr && OcrAvailable)
                {
                    page.Ocr = await _ocrService.RecognizeTextFromFileAsync(stored, SelectedOcrLanguage);
                }

                var vm = new PageViewModel(page, pageNumber);
                Pages.Add(vm);
                SelectedPage = vm;
                await vm.LoadImagesAsync();
            }
            catch (Exception ex)
            {
                SimpleScan.WinUI.App.Log("Demo page failed to load: " + ex);
            }
        }
    }

    private void LoadOcrLanguages()
    {
        OcrLanguages.Clear();

        try
        {
            if (!_ocrService.IsOcrSupported()) OcrAvailable = false;
        }
        catch
        {
            OcrAvailable = false;
        }

        if (!OcrAvailable)
        {
            StatusMessage = L("Windows OCR is not available on this PC. Install a language pack to recognize text.");
            return;
        }

        foreach (var language in _ocrService.GetAvailableLanguages())
        {
            OcrLanguages.Add(language);
        }

        if (OcrLanguages.Count == 0)
        {
            OcrAvailable = false;
            StatusMessage = L("Windows OCR has no recognizer installed. Add one in Windows settings to recognize text.");
            return;
        }

        if (!OcrLanguages.Contains(_selectedOcrLanguage))
        {
            var fallback = OcrLanguages.Contains("en-US") ? "en-US" : OcrLanguages[0];
            _selectedOcrLanguage = fallback;
            _settings.OcrLanguage = fallback;
            OnPropertyChanged(nameof(SelectedOcrLanguage));
            SaveSettings();
        }
    }

    private void LoadScannerSettings()
    {
        ScannerSettings.Clear();
        foreach (var preference in _settings.ScannerPreferences.OrderBy(p => p.Order))
        {
            preference.IsDefault = string.Equals(preference.Id, _settings.DefaultScannerId, StringComparison.OrdinalIgnoreCase);
            ScannerSettings.Add(preference);
        }
    }

    /// <summary>Adds a preference for a scanner seen for the first time and keeps names current.</summary>
    private void RememberScanners(IReadOnlyList<ScannerDevice> devices)
    {
        int nextOrder = _settings.ScannerPreferences.Count == 0
            ? 0
            : _settings.ScannerPreferences.Max(p => p.Order) + 1;

        bool changed = false;
        foreach (var device in devices)
        {
            var preference = _settings.ScannerPreferences.FirstOrDefault(p => p.Id == device.Id);
            if (preference == null)
            {
                _settings.ScannerPreferences.Add(new ScannerPreference
                {
                    Id = device.Id,
                    Name = device.Name,
                    Enabled = true,
                    Order = nextOrder++
                });
                changed = true;
            }
            else if (preference.Name != device.Name)
            {
                preference.Name = device.Name;
                changed = true;
            }
        }

        if (changed)
        {
            SaveSettings();
            LoadScannerSettings();
        }
    }

    /// <summary>Fills the scanner picker from the connected devices, honoring order and hiding.</summary>
    private void FillScannerList()
    {
        ScannerPreference? PreferenceFor(string id) =>
            _settings.ScannerPreferences.FirstOrDefault(p => p.Id == id);

        var visible = _lastDevices
            .Where(d => PreferenceFor(d.Id)?.Enabled != false)
            .OrderBy(d => PreferenceFor(d.Id)?.Order ?? int.MaxValue)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var current = SelectedScanner;
        Scanners.Clear();
        foreach (var device in visible) Scanners.Add(device);

        if (current != null && Scanners.Any(s => s.Id == current.Id))
        {
            ApplySelectedScanner(Scanners.First(s => s.Id == current.Id), persist: false);
        }
        else if (Scanners.Count > 0)
        {
            ApplySelectedScanner(Scanners[0], persist: false);
        }
        else
        {
            ApplySelectedScanner(null, persist: false);
        }
    }

    public void SetScannerEnabled(ScannerPreference preference, bool enabled)
    {
        preference.Enabled = enabled;
        SaveSettings();
        FillScannerList();
    }

    public void SetDefaultScanner(ScannerPreference preference)
    {
        _settings.DefaultScannerId = preference.Id;
        foreach (var item in _settings.ScannerPreferences)
        {
            item.IsDefault = ReferenceEquals(item, preference);
        }
        SaveSettings();
    }

    public void MoveScanner(ScannerPreference preference, int delta)
    {
        var ordered = _settings.ScannerPreferences.OrderBy(p => p.Order).ToList();
        int index = ordered.IndexOf(preference);
        int target = index + delta;
        if (index < 0 || target < 0 || target >= ordered.Count) return;

        (ordered[index], ordered[target]) = (ordered[target], ordered[index]);
        for (int i = 0; i < ordered.Count; i++) ordered[i].Order = i;

        SaveSettings();
        LoadScannerSettings();
        FillScannerList();
    }

    public async Task RefreshScannersAsync()
    {
        if (_refreshingScanners)
        {
            _refreshPending = true;
            return;
        }

        _refreshingScanners = true;
        IsBusy = true;
        StatusMessage = L("Looking for available scanners...");
        try
        {
            do
            {
                _refreshPending = false;
                var devices = await _scannerService.GetDevicesAsync();
                _lastDevices = devices;
                RememberScanners(devices);
                FillScannerList();

                if (Scanners.Count == 0)
                {
                    ApplySelectedScanner(null, persist: false);
                    await LoadCapabilitiesAsync();
                    StatusMessage = devices.Count > 0
                        ? L("Every scanner you found is hidden in Settings. Turn one back on to scan.")
                        : L("No scanners detected. Make sure your printer is turned on and connected by USB or Wi-Fi.");
                    continue;
                }

                // Prefer the default scanner, then the one used last. When it is not connected, show
                // another scanner without overwriting the saved choice, so it comes back when it
                // reconnects.
                var preferred = Scanners.FirstOrDefault(s => s.Id == _settings.DefaultScannerId);
                var saved = Scanners.FirstOrDefault(s => s.Id == _settings.SelectedDeviceId);
                ApplySelectedScanner(preferred ?? saved ?? Scanners[0], persist: false);
                await LoadCapabilitiesAsync();

                if (saved == null && preferred == null && !string.IsNullOrEmpty(_settings.SelectedDeviceId))
                {
                    StatusMessage = L("The scanner you used last is not connected. Using ") + Scanners[0].Name + ".";
                }
            }
            while (_refreshPending);
        }
        catch (Exception ex)
        {
            StatusMessage = L("Could not look for scanners: ") + ex.Message;
        }
        finally
        {
            _refreshingScanners = false;
            IsBusy = false;
        }
    }

    private void ApplySelectedScanner(ScannerDevice? value, bool persist)
    {
        bool changed = !EqualityComparer<ScannerDevice?>.Default.Equals(_selectedScanner, value);
        if (changed)
        {
            _selectedScanner = value;
            OnPropertyChanged(nameof(SelectedScanner));
            OnPropertyChanged(nameof(CanScan));
            OnPropertyChanged(nameof(CanStartScan));
        }

        if (value == null) return;

        if (persist && _settings.SelectedDeviceId != value.Id)
        {
            _settings.SelectedDeviceId = value.Id;
            SaveSettings();
        }

        if (changed)
        {
            StatusMessage = Loc.Get("Status_ReadyScanner", "Ready. Active scanner: ") + value.Name;
            if (persist) _ = LoadCapabilitiesAsync();
        }
    }

    /// <summary>The settings one scan uses, taken from the controls.</summary>
    private ScanSettings BuildScanSettings() => new()
    {
        SelectedDeviceId = SelectedScanner?.Id,
        Dpi = SelectedDpi,
        ColorMode = SelectedColorMode,
        Source = SelectedSource,
        ItemType = SelectedItemType,
        PageSides = SelectedPageSides,
        PageSize = SelectedPageSize,
        AutoOrient = AutoOrient,
        EnableOcr = EnableOcr,
        OcrLanguage = SelectedOcrLanguage
    };

    /// <summary>
    /// A quick low-resolution pass shown in place of the document. It is not added to the pages:
    /// a preview is a look at the framing, not a page to export.
    /// </summary>
    public async Task ScanPreviewAsync()
    {
        if (SelectedScanner == null)
        {
            StatusMessage = L("Select a scanner before scanning.");
            return;
        }

        if (IsBusy) return;

        IsBusy = true;
        IsScanning = true;
        IsCancelling = false;
        var cancellation = new CancellationTokenSource();
        _scanCancellation = cancellation;

        try
        {
            var progress = new Progress<string>(message => StatusMessage = message);
            byte[]? preview = await _scannerService.ScanPreviewAsync(
                SelectedScanner.Id, BuildScanSettings(), progress, cancellation.Token);

            if (preview == null || preview.Length == 0)
            {
                StatusMessage = L("This scanner cannot show a preview. Scan a page instead.");
                return;
            }

            string path = await _sessionStore.SavePageAsync(preview, 0, "png", cancellation.Token);
            var dimensions = await ImageProcessingHelper.GetImageDimensionsFromFileAsync(path);
            var previewPage = new PageViewModel(new ScannedPage(path, 0, SelectedDpi, dimensions.width, dimensions.height), 0);
            await previewPage.LoadImagesAsync();

            PreviewPage = previewPage;
            StatusMessage = L("Preview scanned. Scan again for the full-resolution page.");
        }
        catch (OperationCanceledException)
        {
            StatusMessage = L("Scan cancelled.");
        }
        catch (Exception ex)
        {
            StatusMessage = L("Scan failed: ") + ex.Message;
            throw;
        }
        finally
        {
            IsCancelling = false;
            IsScanning = false;
            IsBusy = false;
            _scanCancellation = null;
            cancellation.Dispose();
        }
    }

    /// <summary>Asks the active scanner what it can do, and drops settings it cannot honour.</summary>
    private async Task LoadCapabilitiesAsync()
    {
        int requestVersion = ++_capabilitiesVersion;
        var scanner = SelectedScanner;
        if (scanner == null)
        {
            ApplyCapabilities(ScannerCapabilities.Unknown);
            return;
        }

        ScannerCapabilities capabilities;
        try
        {
            capabilities = await _scannerService.GetCapabilitiesAsync(scanner.Id);
        }
        catch
        {
            capabilities = ScannerCapabilities.Unknown;
        }

        if (requestVersion != _capabilitiesVersion) return;
        ApplyCapabilities(capabilities);
    }

    private void ApplyCapabilities(ScannerCapabilities capabilities)
    {
        Capabilities = capabilities;
        _supportsPreview = capabilities.SupportsPreview;
        OnPropertyChanged(nameof(SupportsPreview));

        AvailableDpis.Clear();
        foreach (int dpi in capabilities.SupportedDpis) AvailableDpis.Add(dpi);

        AvailableColorModes.Clear();
        foreach (var mode in capabilities.SupportedColorModes) AvailableColorModes.Add(mode);

        if (SelectedSource == DocumentSource.Feeder && !capabilities.SupportsFeeder)
        {
            SelectedSource = DocumentSource.Flatbed;
        }

        if (SelectedPageSides == ScanPageSides.TwoSided && !capabilities.SupportsDuplex)
        {
            SelectedPageSides = ScanPageSides.OneSided;
        }

        if (AvailableDpis.Count > 0 && !AvailableDpis.Contains(SelectedDpi))
        {
            SelectedDpi = AvailableDpis.Contains(300) ? 300 : AvailableDpis[0];
        }

        if (AvailableColorModes.Count > 0 && !AvailableColorModes.Contains(SelectedColorMode))
        {
            SelectedColorMode = AvailableColorModes[0];
        }

        // Clearing the lists drops the combo's selection, so the current values are announced again
        // and the controls pick them back up.
        OnPropertyChanged(nameof(SelectedDpi));
        OnPropertyChanged(nameof(SelectedColorMode));
    }

    public void CancelScan()
    {
        if (!IsScanning) return;
        IsCancelling = true;
        try { _scanCancellation?.Cancel(); } catch (ObjectDisposedException) { }
    }

    /// <summary>
    /// Writes the settings that are still inside their debounce window. The window calls this as it
    /// closes, so a change made a moment before closing is not lost.
    /// </summary>
    public void FlushSettings()
    {
        try
        {
            if (!_settingsGate.Wait(TimeSpan.FromSeconds(3)))
            {
                return;
            }

            try
            {
                Interlocked.Exchange(ref _settingsSavePending, 0);
                _settingsService.SaveSettings(_settings);
            }
            finally
            {
                _settingsGate.Release();
            }
        }
        catch (Exception ex)
        {
            SimpleScan.WinUI.App.Log("Could not save the settings on close: " + ex.Message);
        }
    }

    public async Task ScanPageAsync()
    {
        if (SelectedScanner == null)
        {
            StatusMessage = L("Select a scanner before scanning.");
            return;
        }

        if (IsBusy) return;

        IsBusy = true;
        IsScanning = true;
        IsCancelling = false;
        var cancellation = new CancellationTokenSource();
        _scanCancellation = cancellation;

        // A scanner that stops answering must not leave every control disabled, so the timeout
        // measures silence rather than the whole document: a feeder job reports progress per sheet.
        DateTime lastActivity = DateTime.UtcNow;
        var progress = new Progress<string>(message =>
        {
            lastActivity = DateTime.UtcNow;
            StatusMessage = message;
        });

        try
        {
            var settings = BuildScanSettings();

            var scanTask = _scannerService.ScanPagesAsync(SelectedScanner.Id, settings, progress, cancellation.Token);

            while (!scanTask.IsCompleted)
            {
                await Task.WhenAny(scanTask, Task.Delay(2000));

                if (scanTask.IsCompleted) break;

                if (DateTime.UtcNow - lastActivity > ScanTimeout)
                {
                    _ = scanTask.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);

                    StatusMessage = cancellation.IsCancellationRequested
                        ? L("Scan cancelled. The scanner may still be finishing the current sheet.")
                        : Loc.Get("Status_ScannerTimeout", "The scanner stopped responding. Check that it is switched on and connected, then try again.");
                    return;
                }

                if (cancellation.IsCancellationRequested)
                {
                    _ = scanTask.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                    StatusMessage = L("Scan cancelled. The scanner may still be finishing the current sheet.");
                    return;
                }
            }

            IReadOnlyList<byte[]> images = await scanTask;
            if (images.Count == 0)
            {
                StatusMessage = L("The scanner did not return any pages.");
                return;
            }

            int added = 0;
            string? ocrWarning = null;

            foreach (byte[] imageBytes in images)
            {
                cancellation.Token.ThrowIfCancellationRequested();

                int pageNumber = Pages.Count + 1;

                // Auto orient turns the captured bytes themselves, before anything else reads them.
                // Doing it here means OCR sees upright text, the preview and thumbnail are upright
                // from the first frame, and later manual rotations start again from 0 degrees.
                byte[] pageBytes = imageBytes;
                int width = 0;
                int height = 0;
                try
                {
                    (pageBytes, width, height) = await AutoOrientNormalizer.NormalizeAsync(imageBytes, AutoOrient, "png");
                }
                catch
                {
                    // Dimensions are informational; the scan itself is already safe.
                }

                // The page goes to the session folder straight away: the pixels are already a few
                // megabytes at 300 DPI and would cost gigabytes across a feeder run.
                string imagePath = await _sessionStore.SavePageAsync(pageBytes, pageNumber, "png", cancellation.Token);

                var scannedPage = new ScannedPage(imagePath, pageNumber, SelectedDpi, width, height);

                if (EnableOcr && OcrAvailable)
                {
                    StatusMessage = images.Count > 1
                        ? Loc.Format("Status_OcrRunningPage", "Recognizing text on page {0} with Windows OCR...", pageNumber)
                        : Loc.Get("Status_OcrRunning", "Recognizing text with Windows OCR...");
                    try
                    {
                        scannedPage.Ocr = await _ocrService.RecognizeTextFromFileAsync(imagePath, SelectedOcrLanguage);
                    }
                    catch (Exception ocrEx)
                    {
                        ocrWarning = Loc.Get("Status_OcrSkipped", "Text recognition was skipped: ") + ocrEx.Message;
                        StatusMessage = ocrWarning;
                    }
                }

                var pageViewModel = new PageViewModel(scannedPage, pageNumber);

                // The page is kept even if its preview cannot be decoded; a good scan is worth
                // more than a thumbnail.
                Pages.Add(pageViewModel);
                SelectedPage = pageViewModel;
                PreviewPage = null;
                added++;

                try
                {
                    await pageViewModel.LoadImagesAsync();
                }
                catch (Exception previewEx)
                {
                    StatusMessage = $"Page {pageNumber} scanned, but its preview could not be shown: {previewEx.Message}";
                }
            }

            var lastPage = Pages[^1];
            string ocrNote = lastPage.HasOcr
                ? " " + Loc.Format("Status_TextRecognized", "Text recognized in {0}.", SelectedOcrLanguage)
                : string.Empty;
            string summary = added == 1
                ? Loc.Format("Status_PageScanned", "Page {0} scanned at {1} DPI.", lastPage.DisplayPageNumber, SelectedDpi) + ocrNote
                : Loc.Format("Status_PagesScanned", "{0} pages scanned at {1} DPI.", added, SelectedDpi) + ocrNote;

            StatusMessage = ocrWarning == null ? summary : summary + " " + ocrWarning;
        }
        catch (OperationCanceledException)
        {
            StatusMessage = L("Scan cancelled.");
        }
        catch (Exception ex)
        {
            StatusMessage = L("Scan failed: ") + ex.Message;
            throw;
        }
        finally
        {
            IsCancelling = false;
            IsScanning = false;
            IsBusy = false;
            _scanCancellation = null;
            cancellation.Dispose();
        }
    }

    public async Task RotateSelectedPageAsync(bool clockwise)
    {
        var page = SelectedPage;
        if (page == null || IsBusy) return;

        IsBusy = true;
        try
        {
            if (clockwise) await page.RotateClockwiseAsync();
            else await page.RotateCounterClockwiseAsync();

            StatusMessage = page.HasOcr
                ? Loc.Format("Status_PageRotatedOcr", "Page {0} rotated. Its recognized text is kept.", page.DisplayPageNumber)
                : Loc.Format("Status_PageRotated", "Page {0} rotated.", page.DisplayPageNumber);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Raised immediately before and after removing or clearing pages so WinUI 3 ListView/GridView
    /// controls can detach before incremental Remove/Reset notifications hit native XAML layout.
    /// </summary>
    public event EventHandler? PagesResetting;
    public event EventHandler? PagesReset;

    public void DeletePage(PageViewModel? page)
    {
        if (page == null || IsBusy) return;
        int index = Pages.IndexOf(page);
        if (index < 0) return;

        bool diag = Environment.GetEnvironmentVariable("SIMPLESCAN_DIAG") == "1";
        if (diag) SimpleScan.WinUI.App.Log($"[Diag] DeletePage start: index={index}, count={Pages.Count}");

        // Move selection off the page before removing it so bound ListView/GridView selectors
        // never try to reconcile a removed active container during CollectionChanged.
        if (ReferenceEquals(SelectedPage, page))
        {
            if (Pages.Count <= 1) SelectedPage = null;
            else SelectedPage = index + 1 < Pages.Count ? Pages[index + 1] : Pages[index - 1];
        }

        if (diag) SimpleScan.WinUI.App.Log("[Diag] DeletePage before RemoveAt");
        PagesResetting?.Invoke(this, EventArgs.Empty);
        _suppressPageCollectionNotifications = true;
        try
        {
            Pages.RemoveAt(index);
        }
        finally
        {
            _suppressPageCollectionNotifications = false;
            PagesReset?.Invoke(this, EventArgs.Empty);
        }

        if (diag) SimpleScan.WinUI.App.Log("[Diag] DeletePage after RemoveAt");
        RenumberPages();
        OnPropertyChanged(nameof(HasPages));
        _sessionStore.DeletePage(page.Model.ImageFilePath);

        if (Pages.Count == 0) SelectedPage = null;
        else if (SelectedPage == null) SelectedPage = index < Pages.Count ? Pages[index] : Pages[^1];

        StatusMessage = L("Page deleted.");
        if (diag) SimpleScan.WinUI.App.Log($"[Diag] DeletePage done: count={Pages.Count}");
    }

    public void ClearAllPages()
    {
        if (IsBusy) return;
        if (Pages.Count == 0 && PreviewPage == null) return;

        SelectedPage = null;
        var removed = Pages.ToList();

        PagesResetting?.Invoke(this, EventArgs.Empty);
        _suppressPageCollectionNotifications = true;
        try
        {
            Pages.Clear();
        }
        finally
        {
            _suppressPageCollectionNotifications = false;
            PagesReset?.Invoke(this, EventArgs.Empty);
        }

        OnPropertyChanged(nameof(HasPages));

        foreach (var page in removed) _sessionStore.DeletePage(page.Model.ImageFilePath);
        if (PreviewPage != null)
        {
            _sessionStore.DeletePage(PreviewPage.Model.ImageFilePath);
            PreviewPage = null;
        }

        StatusMessage = L("All pages cleared.");
    }

    /// <summary>Removes the session folder. The window calls this once, as it closes.</summary>
    public void Shutdown()
    {
        try
        {
            _sessionStore.Dispose();
        }
        catch (Exception ex)
        {
            SimpleScan.WinUI.App.Log("Could not clean the session folder: " + ex.Message);
        }
    }

    public string SuggestedPdfName() => $"Scan_{DateTime.Now:yyyyMMdd_HHmmss}.pdf";

    public string SuggestedImageBaseName() => $"Scan_{DateTime.Now:yyyyMMdd_HHmmss}";

    public async Task SaveAsPdfAsync(string targetPath)
    {
        if (Pages.Count == 0) throw new InvalidOperationException("Scan at least one page first.");

        var models = Pages.Select(p => p.Model).ToList();
        IsBusy = true;
        var progress = new Progress<string>(message => StatusMessage = message);
        try
        {
            // PDF composition is CPU work; keeping it off the UI thread keeps the window responsive.
            var outputPageSize = SelectedOutputPageSize;
            var outputOrientation = SelectedOutputOrientation;
            await Task.Run(async () => await _pdfExportService.ExportToPdfAsync(
                models, targetPath, EnableOcr, progress, CancellationToken.None,
                outputPageSize, outputOrientation));
            StatusMessage = Loc.Format("Status_PdfSaved", "PDF saved: {0}", Path.GetFileName(targetPath));
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<IReadOnlyList<string>> SaveAsImagesAsync(string targetFolder, ExportImageFormat? format = null)
    {
        ExportImageFormat resolved = format
            ?? (string.Equals(ImageFormat, "png", StringComparison.OrdinalIgnoreCase) ? ExportImageFormat.Png : ExportImageFormat.Jpeg);
        if (Pages.Count == 0) throw new InvalidOperationException("Scan at least one page first.");

        var models = Pages.Select(p => p.Model).ToList();
        IsBusy = true;
        var progress = new Progress<string>(message => StatusMessage = message);
        try
        {
            var exported = await Task.Run(async () => await _imageExportService.ExportImagesAsync(
                models, targetFolder, SuggestedImageBaseName(), resolved, progress, CancellationToken.None, JpegQuality));

            StatusMessage = Loc.Format("Status_ImagesSavedTo", $"Saved {{0}} images to {{1}}", exported.Count, targetFolder);
            return exported;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Exports one page, for the strip's "Save this page". It goes through the same exporter as the
    /// document export, so the format, the quality and the naming stay in one place; the list it is
    /// given holds that page alone.
    /// </summary>
    public async Task<string> SaveSinglePageAsImageAsync(PageViewModel page, string targetFolder, ExportImageFormat format)
    {
        if (page == null) throw new ArgumentNullException(nameof(page));
        if (string.IsNullOrWhiteSpace(targetFolder)) throw new ArgumentException("Choose a folder first.", nameof(targetFolder));

        IsBusy = true;
        try
        {
            var exported = await Task.Run(async () => await _imageExportService.ExportImagesAsync(
                new[] { page.Model }, targetFolder, SuggestedImageBaseName(), format, null, CancellationToken.None, JpegQuality));

            StatusMessage = Loc.Format("Status_ImageSavedTo", $"Saved {{0}} to {{1}}",
                exported.Count > 0 ? Path.GetFileName(exported[0]) : string.Empty, targetFolder);

            return exported.Count > 0 ? exported[0] : string.Empty;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Recognized text for the whole document, as the copy button promises.</summary>
    public string BuildOcrText()
    {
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
