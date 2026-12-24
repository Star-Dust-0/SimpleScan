using System.ComponentModel;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using SimpleScan.Core.Configuration;
using SimpleScan.Core.Export;
using SimpleScan.Core.Models;
using SimpleScan.Core.Ocr;
using SimpleScan.Core.Scanning;
using SimpleScan.Core.Storage;
using SimpleScan.WinUI.Services;
using SimpleScan.WinUI.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace SimpleScan.WinUI;

public sealed partial class MainWindow : Window
{
    private readonly IntPtr _hwnd;
    private readonly TaskbarProgress _taskbar;
    private bool _dialogOpen;
    private UpdateCheckResult? _availableUpdate;
    private readonly Microsoft.UI.Xaml.DispatcherTimer _updateTimer = new();

    public MainViewModel VM { get; }

    public MainWindow()
    {
        InitializeComponent();

        Title = "SimpleScan";
        _hwnd = WindowNative.GetWindowHandle(this);

        VM = new MainViewModel(
            new CompositeScannerService(),
            new WindowsOcrService(),
            new PdfExportService(),
            new ImageExportService(),
            new SettingsService(),
            new ScanSessionStore());

        _taskbar = new TaskbarProgress(_hwnd);

        RootGrid.DataContext = VM;
        VM.UiDispatch = action => DispatcherQueue.TryEnqueue(() => action());
        SettingsDialog.DataContext = VM;

        ApplyBackdrop();
        ExtendsContentIntoTitleBar = true;
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Collapsed;
        SetTitleBar(AppTitleBar);

        try
        {
            AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "icon.ico"));
        }
        catch
        {
            // The window icon is cosmetic.
        }

        SizeAndCenterWindow();
        AppWindow.Changed += (_, _) => UpdateMaximizeGlyph();
        VM.PropertyChanged += OnViewModelPropertyChanged;
        RootGrid.Loaded += OnRootLoaded;
        Closed += (_, _) =>
        {
            // Never leave a scanner busy: stop waiting for a transfer that is still running.
            VM.CancelScan();
            _updateTimer.Stop();

            // A setting changed in the last moment is still inside its debounce window.
            VM.FlushSettings();
            VM.Shutdown();
            _taskbar.Dispose();
            App.Log("Window closed.");
        };

        // A dialog builds its content when it opens, so the language is applied again there.
        SettingsDialog.Opened += (_, _) => { ApplyLanguage(); FitDialogScroll(); };
        SizeChanged += (_, _) => FitDialogScroll();
        AboutDialog.Opened += (_, _) => ApplyLanguage();

        StartUpdateChecks();
    }

    /// <summary>
    /// Checks once 45 seconds after launch and then every six hours, when automatic checks are on.
    /// It only reports a newer version; downloading and installing still ask the person first.
    /// </summary>
    private void StartUpdateChecks()
    {
        _updateTimer.Interval = TimeSpan.FromSeconds(45);
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Stop();
            _updateTimer.Interval = TimeSpan.FromHours(6);
            _updateTimer.Start();
            if (!VM.AutoCheckUpdates) return;
            await RunUpdateCheckAsync(automatic: true);
        };

        if (VM.AutoCheckUpdates) _updateTimer.Start();
    }

    private void SizeAndCenterWindow()
    {
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int width = Math.Min(1180, workArea.Width - 80);
        int height = Math.Min(860, workArea.Height - 80);
        int x = workArea.X + (workArea.Width - width) / 2;
        int y = workArea.Y + (workArea.Height - height) / 2;
        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(x, y, width, height));
    }

    private async void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        VersionText.Text = "v" + AppInfo.Version;
        AboutVersionText.Text = $"SimpleScan {AppInfo.Version}";
        SettingsAboutVersionText.Text = $"Version {AppInfo.Version} - MIT License";
        SelectSettingsFromViewModel();
        ApplyLanguage();
        ApplyTheme();
        UpdateVisualState();

        try
        {
            await VM.InitializeAsync();
        }
        catch (Exception ex)
        {
            App.Log(ex);
            ShowNotice("Could not start scanning: " + ex.Message, InfoBarSeverity.Error);
        }

        UpdateVisualState();
    }

    private void SelectSettingsFromViewModel()
    {
        LanguageCombo.SelectedIndex = Localization.IsArabic(VM.Language) ? 0 : 1;
        DpiCombo.SelectedIndex = VM.SelectedDpi switch
        {
            150 => 0,
            200 => 1,
            600 => 3,
            _ => 2
        };

        ItemTypeCombo.SelectedIndex = VM.SelectedItemType switch
        {
            ScanItemType.Text => 1,
            ScanItemType.Photo => 2,
            _ => 0
        };

        PageSidesCombo.SelectedIndex = VM.SelectedPageSides == ScanPageSides.TwoSided ? 1 : 0;

        PageSizeCombo.SelectedIndex = VM.SelectedPageSize switch
        {
            ScanPageSize.Letter => 1,
            ScanPageSize.Legal => 2,
            ScanPageSize.Auto => 3,
            _ => 0
        };

        ColorModeCombo.SelectedIndex = VM.SelectedColorMode switch
        {
            ScanColorMode.Grayscale => 1,
            ScanColorMode.BlackAndWhite => 2,
            _ => 0
        };

        ThemeCombo.SelectedIndex = VM.Theme switch
        {
            "light" => 1,
            "dark" => 2,
            _ => 0
        };

        BackdropCombo.SelectedIndex = VM.Backdrop switch
        {
            "mica" => 0,
            "acrylic" => 2,
            _ => 1
        };
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e) => UpdateVisualState();

    /// <summary>
    /// Applies the chosen language to the window that is already on screen, including the reading
    /// direction, so switching does not need a restart.
    /// </summary>
    private void ApplyLanguage()
    {
        var direction = Localization.Direction(VM.Language);
        RootGrid.FlowDirection = direction;
        Localization.Apply(RootGrid, VM.Language);

        SettingsDialog.Title = Localization.Translate("Settings", VM.Language);
        SettingsDialog.CloseButtonText = Localization.Translate("Done", VM.Language);
        SettingsDialog.FlowDirection = direction;
        if (SettingsDialog.Content is DependencyObject settingsContent) Localization.Apply(settingsContent, VM.Language);

        AboutDialog.Title = Localization.Translate("About SimpleScan", VM.Language);
        AboutDialog.CloseButtonText = Localization.Translate("Close", VM.Language);
        AboutDialog.FlowDirection = direction;
        if (AboutDialog.Content is DependencyObject aboutContent) Localization.Apply(aboutContent, VM.Language);
    }

    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LanguageCombo.SelectedIndex < 0) return;
        VM.Language = LanguageCombo.SelectedIndex == 1 ? Localization.English : Localization.Arabic;
        ApplyLanguage();
    }

    private void OnViewModeClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element && element.Tag is string mode) VM.PreviewViewMode = mode;
        UpdateVisualState();
    }

    /// <summary>The page that faces the selected one in booklet view, when there is one.</summary>
    private ImageSource? NextPageImage()
    {
        var selected = VM.SelectedPage;
        if (selected == null) return null;
        int index = VM.Pages.IndexOf(selected);
        return index >= 0 && index + 1 < VM.Pages.Count ? VM.Pages[index + 1].PreviewImage : null;
    }

    private void UpdateVisualState()
    {
        bool hasPages = VM.HasPages;
        bool hasSelection = VM.HasSelectedPage && VM.SelectedPage != null;

        EmptyState.Visibility = hasPages || VM.PreviewViewMode == "grid" ? Visibility.Collapsed : Visibility.Visible;
        PreviewImage.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
        PreviewScroller.Visibility = hasSelection && VM.PreviewViewMode != "grid" ? Visibility.Visible : Visibility.Collapsed;

        PageIndicator.Text = hasSelection ? PageIndicatorText() : Localization.Translate("No pages", VM.Language);

        // The Pages card stays visible with no pages, so the add-page card is always reachable.
        PagesCard.Visibility = Visibility.Visible;
        PageCountText.Text = hasPages ? PagesCountText(VM.Pages.Count) : Localization.Translate("No pages yet", VM.Language);

        string viewMode = VM.PreviewViewMode;
        bool gridMode = viewMode == "grid";
        bool bookletMode = viewMode == "booklet";
        // The toolbar lives in the preview card, so the card stays and only its body swaps.
        PreviewCard.Visibility = Visibility.Visible;
        PagesGridCard.Visibility = gridMode ? Visibility.Visible : Visibility.Collapsed;
        SingleViewButton.IsChecked = viewMode == "single";
        GridViewButton.IsChecked = gridMode;
        BookletViewButton.IsChecked = bookletMode;
        FitViewButton.IsChecked = viewMode == "fit";
        PreviewScroller.ZoomMode = viewMode == "single" ? ZoomMode.Enabled : ZoomMode.Disabled;
        PreviewSecondColumn.Width = bookletMode ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        PreviewSecondImage.Visibility = bookletMode && hasSelection ? Visibility.Visible : Visibility.Collapsed;
        if (bookletMode) PreviewSecondImage.Source = NextPageImage();

        RotateLeftButton.IsEnabled = hasSelection && !VM.IsBusy;
        RotateRightButton.IsEnabled = hasSelection && !VM.IsBusy;
        DeletePageButton.IsEnabled = hasSelection && !VM.IsBusy;
        ClearButton.IsEnabled = hasPages && !VM.IsBusy;
        SavePdfButton.IsEnabled = hasPages && !VM.IsBusy;
        SaveImagesButton.IsEnabled = hasPages && !VM.IsBusy;
        CopyTextButton.IsEnabled = hasPages && !VM.IsBusy;
        ShareButton.IsEnabled = hasPages && !VM.IsBusy;
        PrintButton.IsEnabled = hasPages && !VM.IsBusy;
        ScanButton.IsEnabled = VM.CanScan && VM.SelectedScanner != null;
        AddPageCard.IsEnabled = VM.CanScan && VM.SelectedScanner != null;
        CancelButton.Visibility = VM.IsScanning ? Visibility.Visible : Visibility.Collapsed;
        EmptyScanButton.IsEnabled = VM.CanScan && VM.SelectedScanner != null;
        RefreshScannersButton.IsEnabled = !VM.IsBusy;
        DpiCombo.IsEnabled = !VM.IsBusy;
        ColorModeCombo.IsEnabled = !VM.IsBusy;
        OcrToggle.IsEnabled = !VM.IsBusy && VM.OcrAvailable;
        OcrUnavailableText.Visibility = VM.OcrAvailable ? Visibility.Collapsed : Visibility.Visible;
        SourceCombo.IsEnabled = !VM.IsBusy;
        ItemTypeCombo.IsEnabled = !VM.IsBusy;
        PageSidesCombo.IsEnabled = !VM.IsBusy;
        PageSizeCombo.IsEnabled = !VM.IsBusy;
        AutoOrientCheck.IsEnabled = !VM.IsBusy;
        MoreSettingsButton.IsEnabled = !VM.IsBusy;

        BusyRing.IsActive = VM.IsBusy;
        BusyRing.Visibility = VM.IsBusy ? Visibility.Visible : Visibility.Collapsed;

        // The taskbar shows the same work as the status ring, so a scan can be watched from the taskbar.
        if (VM.IsBusy) _taskbar.SetIndeterminate();
        else _taskbar.Clear();
    }

    private void ApplyTheme()
    {
        RootGrid.RequestedTheme = VM.Theme switch
        {
            "light" => ElementTheme.Light,
            "dark" => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
    }

    /// <summary>Page counters follow the chosen language instead of staying English.</summary>
    private string PagesCountText(int count) => Localization.IsArabic(VM.Language)
        ? (count == 1 ? "صفحة واحدة" : $"{count} صفحات")
        : (count == 1 ? "1 page" : $"{count} pages");

    private string PageIndicatorText() => Localization.IsArabic(VM.Language)
        ? $"صفحة {VM.SelectedPage!.DisplayPageNumber} من {VM.Pages.Count}"
        : $"Page {VM.SelectedPage!.DisplayPageNumber} of {VM.Pages.Count}";

    private void ShowNotice(string message, InfoBarSeverity severity)
    {
        NoticeBar.Message = Localization.Translate(message, VM.Language);
        NoticeBar.Severity = severity;
        NoticeBar.Title = severity switch
        {
            InfoBarSeverity.Error => "Something went wrong",
            InfoBarSeverity.Warning => "Warning",
            InfoBarSeverity.Success => "Done",
            _ => "Notice"
        };
        NoticeBar.Visibility = Visibility.Visible;
        NoticeBar.IsOpen = true;
    }

    private async Task ShowMessageAsync(string title, string message)
    {
        if (_dialogOpen)
        {
            ShowNotice(message, InfoBarSeverity.Success);
            return;
        }
        _dialogOpen = true;
        try
        {
            var dialog = new ContentDialog
            {
                Title = Localization.Translate(title, VM.Language),
                Content = new TextBlock
                {
                    Text = Localization.Translate(message, VM.Language),
                    TextWrapping = TextWrapping.Wrap,
                    FlowDirection = Localization.Direction(VM.Language)
                },
                CloseButtonText = Localization.Translate("OK", VM.Language),
                DefaultButton = ContentDialogButton.Close,
                FlowDirection = Localization.Direction(VM.Language),
                XamlRoot = RootGrid.XamlRoot
            };
            await dialog.ShowAsync();
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private async Task<bool> ConfirmAsync(string title, string message, string primaryText)
    {
        if (_dialogOpen) return false;
        _dialogOpen = true;
        try
        {
            var dialog = new ContentDialog
            {
                Title = Localization.Translate(title, VM.Language),
                Content = new TextBlock
                {
                    Text = Localization.Translate(message, VM.Language),
                    TextWrapping = TextWrapping.Wrap,
                    FlowDirection = Localization.Direction(VM.Language)
                },
                PrimaryButtonText = Localization.Translate(primaryText, VM.Language),
                CloseButtonText = Localization.Translate("Cancel", VM.Language),
                DefaultButton = ContentDialogButton.Close,
                FlowDirection = Localization.Direction(VM.Language),
                XamlRoot = RootGrid.XamlRoot
            };
            var result = await dialog.ShowAsync();
            return result == ContentDialogResult.Primary;
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    // ---- title bar ----
    private void OnMinimizeClick(object sender, RoutedEventArgs e)
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter) presenter.Minimize();
    }

    private void OnMaximizeClick(object sender, RoutedEventArgs e)
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            if (presenter.State == OverlappedPresenterState.Maximized) presenter.Restore();
            else presenter.Maximize();
            UpdateMaximizeGlyph();
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void UpdateMaximizeGlyph()
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            MaximizeCaptionGlyph.Glyph = presenter.State == OverlappedPresenterState.Maximized ? "\uE923" : "\uE922";
        }
    }

    // ---- scanning ----
    private async void OnRefreshScannersClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await VM.RefreshScannersAsync();
        }
        catch (Exception ex)
        {
            App.Log(ex);
            ShowNotice(ex.Message, InfoBarSeverity.Error);
        }
    }

    private async void OnScanPageClick(object sender, RoutedEventArgs e)
    {
        NoticeBar.IsOpen = false;
        NoticeBar.Visibility = Visibility.Collapsed;
        CancelButton.IsEnabled = true;
        try
        {
            await VM.ScanPageAsync();
        }
        catch (Exception ex)
        {
            App.Log(ex);
            ShowNotice(ex.Message, InfoBarSeverity.Error);
        }

        UpdateVisualState();
    }

    private void OnCancelScanClick(object sender, RoutedEventArgs e)
    {
        VM.CancelScan();
        CancelButton.IsEnabled = false;
    }

    // ---- detailed settings flyout ----
    private void OnDetailsFlyoutOpening(object? sender, object e)
    {
        SyncDetailsFromViewModel();
        FitDialogScroll();
    }

    /// <summary>Keeps the Settings dialog and the More settings flyout inside the window, scrolling when it is short.</summary>
    private void FitDialogScroll()
    {
        double height = RootGrid.ActualHeight;
        if (height <= 0) return;
        SettingsScroll.MaxHeight = Math.Max(160, height - 190);
        DetailsScroll.MaxHeight = Math.Max(160, height - 120);
    }

    private void OnCloseDetailsClick(object sender, RoutedEventArgs e)
    {
        MoreSettingsButton.Flyout?.Hide();

        // The flyout may have changed a value the compact panel shows.
        SelectSettingsFromViewModel();
    }

    private void SyncDetailsFromViewModel()
    {
        DetailItemTypeCombo.SelectedIndex = VM.SelectedItemType switch
        {
            ScanItemType.Text => 1,
            ScanItemType.Photo => 2,
            _ => 0
        };

        DetailPageSidesCombo.SelectedIndex = VM.SelectedPageSides == ScanPageSides.TwoSided ? 1 : 0;
        DetailSourceCombo.SelectedIndex = VM.SelectedSource == DocumentSource.Feeder ? 1 : 0;

        DetailDpiCombo.SelectedIndex = VM.SelectedDpi switch
        {
            150 => 0,
            200 => 1,
            600 => 3,
            _ => 2
        };

        DetailInputSizeCombo.SelectedIndex = VM.SelectedPageSize switch
        {
            ScanPageSize.Letter => 1,
            ScanPageSize.Legal => 2,
            ScanPageSize.Auto => 3,
            _ => 0
        };

        DetailOutputSizeCombo.SelectedIndex = VM.SelectedOutputPageSize switch
        {
            ScanPageSize.A4 => 1,
            ScanPageSize.Letter => 2,
            ScanPageSize.Legal => 3,
            _ => 0
        };

        DetailOrientationCombo.SelectedIndex = VM.SelectedOutputOrientation == ScanOrientation.Landscape ? 1 : 0;
    }

    private void OnDetailItemTypeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DetailItemTypeCombo.SelectedIndex < 0) return;
        VM.SelectedItemType = DetailItemTypeCombo.SelectedIndex switch
        {
            1 => ScanItemType.Text,
            2 => ScanItemType.Photo,
            _ => ScanItemType.Document
        };
    }

    private void OnDetailPageSidesChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DetailPageSidesCombo.SelectedIndex < 0) return;
        VM.SelectedPageSides = DetailPageSidesCombo.SelectedIndex == 1 ? ScanPageSides.TwoSided : ScanPageSides.OneSided;
    }

    private void OnDetailSourceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DetailSourceCombo.SelectedIndex < 0) return;
        VM.SelectedSource = DetailSourceCombo.SelectedIndex == 1 ? DocumentSource.Feeder : DocumentSource.Flatbed;
    }

    private void OnDetailDpiChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DetailDpiCombo.SelectedIndex < 0) return;
        VM.SelectedDpi = DetailDpiCombo.SelectedIndex switch
        {
            0 => 150,
            1 => 200,
            3 => 600,
            _ => 300
        };
    }

    private void OnDetailInputSizeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DetailInputSizeCombo.SelectedIndex < 0) return;
        VM.SelectedPageSize = DetailInputSizeCombo.SelectedIndex switch
        {
            1 => ScanPageSize.Letter,
            2 => ScanPageSize.Legal,
            3 => ScanPageSize.Auto,
            _ => ScanPageSize.A4
        };
    }

    private void OnDetailOutputSizeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DetailOutputSizeCombo.SelectedIndex < 0) return;
        VM.SelectedOutputPageSize = DetailOutputSizeCombo.SelectedIndex switch
        {
            1 => ScanPageSize.A4,
            2 => ScanPageSize.Letter,
            3 => ScanPageSize.Legal,
            _ => ScanPageSize.Auto
        };
    }

    private void OnDetailOrientationChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DetailOrientationCombo.SelectedIndex < 0) return;
        VM.SelectedOutputOrientation = DetailOrientationCombo.SelectedIndex == 1
            ? ScanOrientation.Landscape
            : ScanOrientation.Portrait;
    }

    private void OnDpiChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DpiCombo.SelectedIndex < 0) return;
        VM.SelectedDpi = DpiCombo.SelectedIndex switch
        {
            0 => 150,
            1 => 200,
            3 => 600,
            _ => 300
        };
    }

    private void OnItemTypeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ItemTypeCombo.SelectedIndex < 0) return;
        VM.SelectedItemType = ItemTypeCombo.SelectedIndex switch
        {
            1 => ScanItemType.Text,
            2 => ScanItemType.Photo,
            _ => ScanItemType.Document
        };

        // The item type may have moved the resolution and color mode; show what it chose.
        SelectResolutionAndColor();
    }

    private void OnPageSidesChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PageSidesCombo.SelectedIndex < 0) return;
        VM.SelectedPageSides = PageSidesCombo.SelectedIndex == 1 ? ScanPageSides.TwoSided : ScanPageSides.OneSided;
    }

    private void OnPageSizeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PageSizeCombo.SelectedIndex < 0) return;
        VM.SelectedPageSize = PageSizeCombo.SelectedIndex switch
        {
            1 => ScanPageSize.Letter,
            2 => ScanPageSize.Legal,
            3 => ScanPageSize.Auto,
            _ => ScanPageSize.A4
        };
    }

    private void SelectResolutionAndColor()
    {
        DpiCombo.SelectedIndex = VM.SelectedDpi switch
        {
            150 => 0,
            200 => 1,
            600 => 3,
            _ => 2
        };

        ColorModeCombo.SelectedIndex = VM.SelectedColorMode switch
        {
            ScanColorMode.Grayscale => 1,
            ScanColorMode.BlackAndWhite => 2,
            _ => 0
        };
    }

    private void OnColorModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ColorModeCombo.SelectedIndex < 0) return;
        VM.SelectedColorMode = ColorModeCombo.SelectedIndex switch
        {
            1 => ScanColorMode.Grayscale,
            2 => ScanColorMode.BlackAndWhite,
            _ => ScanColorMode.Color
        };
    }

    // ---- page actions ----
    private async void OnRotateLeftClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await VM.RotateSelectedPageAsync(clockwise: false);
        }
        catch (Exception ex)
        {
            App.Log(ex);
            ShowNotice("Could not rotate the page: " + ex.Message, InfoBarSeverity.Error);
        }
    }

    private async void OnRotateRightClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await VM.RotateSelectedPageAsync(clockwise: true);
        }
        catch (Exception ex)
        {
            App.Log(ex);
            ShowNotice("Could not rotate the page: " + ex.Message, InfoBarSeverity.Error);
        }
    }

    private void OnDeletePageClick(object sender, RoutedEventArgs e) => VM.DeletePage(VM.SelectedPage);

    private async void OnClearAllPagesClick(object sender, RoutedEventArgs e)
    {
        if (!VM.HasPages) return;
        bool confirmed = await ConfirmAsync(
            "Clear document",
            "Remove all scanned pages from this document? This cannot be undone.",
            "Clear document");
        if (confirmed) VM.ClearAllPages();
    }

    private void OnThumbnailTapped(object sender, TappedRoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PageViewModel page }) VM.SelectedPage = page;
    }

    // ---- export ----
    private async void OnSavePdfClick(object sender, RoutedEventArgs e)
    {
        if (!VM.HasPages) return;
        NoticeBar.IsOpen = false;
        NoticeBar.Visibility = Visibility.Collapsed;

        try
        {
            string targetPath;
            if (VM.PromptSaveLocation)
            {
                var path = await PickPdfPathAsync(VM.SuggestedPdfName());
                if (string.IsNullOrEmpty(path)) return;
                targetPath = path;
            }
            else
            {
                targetPath = Path.Combine(VM.EnsureSaveDirectory(), VM.SuggestedPdfName());
            }

            await VM.SaveAsPdfAsync(targetPath);
            await ShowMessageAsync("PDF saved", Localization.Translate("The document was saved to:", VM.Language) + "\n" + targetPath);
        }
        catch (Exception ex)
        {
            App.Log(ex);
            ShowNotice("Could not save the PDF: " + ex.Message, InfoBarSeverity.Error);
        }

        UpdateVisualState();
    }

    private async void OnSaveImagesClick(object sender, RoutedEventArgs e)
    {
        if (!VM.HasPages) return;
        NoticeBar.IsOpen = false;
        NoticeBar.Visibility = Visibility.Collapsed;

        try
        {
            string targetFolder;
            if (VM.PromptSaveLocation)
            {
                var folder = await PickFolderAsync("Choose a folder for the scanned images");
                if (string.IsNullOrEmpty(folder)) return;
                targetFolder = folder;
            }
            else
            {
                targetFolder = VM.EnsureSaveDirectory();
            }

            var exported = await VM.SaveAsImagesAsync(targetFolder);
            await ShowMessageAsync("Images saved", $"{exported.Count}" + Localization.Translate(" saved to:", VM.Language) + "\n" + targetFolder);
        }
        catch (Exception ex)
        {
            App.Log(ex);
            ShowNotice("Could not save the images: " + ex.Message, InfoBarSeverity.Error);
        }

        UpdateVisualState();
    }

    private async void OnCopyTextClick(object sender, RoutedEventArgs e)
    {
        string text = VM.BuildOcrText();
        if (string.IsNullOrWhiteSpace(text))
        {
            ShowNotice("No recognized text yet. Turn on text recognition and scan a page first.", InfoBarSeverity.Informational);
            return;
        }

        try
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
            Clipboard.Flush();
            ShowNotice("Recognized text copied to the clipboard.", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            App.Log(ex);
            ShowNotice("Could not copy the text: " + ex.Message, InfoBarSeverity.Error);
        }

        await Task.CompletedTask;
    }

    // ---- pickers ----
    private async Task<string?> PickPdfPathAsync(string suggestedName)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = Path.GetFileNameWithoutExtension(suggestedName)
        };
        picker.FileTypeChoices.Add("PDF document", new List<string> { ".pdf" });
        InitializeWithWindow.Initialize(picker, _hwnd);

        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    private async Task<string?> PickFolderAsync(string description)
    {
        var picker = new FolderPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary
        };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, _hwnd);

        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    // ---- dialogs ----
    /// <summary>The window material. Mica Alt is the default, the one the rest of the apps use.</summary>
    private void ApplyBackdrop()
    {
        try
        {
            SystemBackdrop = VM.Backdrop switch
            {
                "mica" => new MicaBackdrop { Kind = MicaKind.Base },
                "acrylic" => new DesktopAcrylicBackdrop(),
                _ => new MicaBackdrop { Kind = MicaKind.BaseAlt }
            };
        }
        catch (Exception ex)
        {
            // An unsupported material must not take the window down with it.
            App.Log(ex);
            SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
        }
    }

    private void OnBackdropChanged(object sender, SelectionChangedEventArgs e)
    {
        if (BackdropCombo.SelectedIndex < 0) return;
        VM.Backdrop = BackdropCombo.SelectedIndex switch
        {
            0 => "mica",
            2 => "acrylic",
            _ => "micaalt"
        };
        ApplyBackdrop();
    }

    // ---- scanner management ----
    private void OnScannerEnabledClick(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { Tag: ScannerPreference preference } box)
        {
            VM.SetScannerEnabled(preference, box.IsChecked == true);
        }
    }

    private void OnScannerDefaultClick(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: ScannerPreference preference })
        {
            VM.SetDefaultScanner(preference);
        }
    }

    private void OnScannerMoveUpClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ScannerPreference preference }) VM.MoveScanner(preference, -1);
    }

    private void OnScannerMoveDownClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ScannerPreference preference }) VM.MoveScanner(preference, 1);
    }

    private async void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        if (_dialogOpen) return;
        _dialogOpen = true;
        try
        {
            await SettingsDialog.ShowAsync();
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private async void OnAboutClick(object sender, RoutedEventArgs e)
    {
        if (_dialogOpen) return;
        _dialogOpen = true;
        try
        {
            await AboutDialog.ShowAsync();
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private void OnChangeFolderClick(object sender, RoutedEventArgs e)
    {
        _ = ChangeDefaultFolderAsync();
    }

    /// <summary>
    /// Opens the folder scans are saved to. It reports a missing folder instead of opening
    /// Explorer on a path that is not there.
    /// </summary>
    private async void OnOpenSaveFolderClick(object sender, RoutedEventArgs e)
    {
        string folder = VM.DefaultSaveDirectory;
        if (string.IsNullOrWhiteSpace(folder) || !System.IO.Directory.Exists(folder))
        {
            ShowNotice("That save location is not there any more. Pick a folder with Browse.", InfoBarSeverity.Warning);
            return;
        }

        try
        {
            // The shell API, not explorer.exe: it opens the folder the way Windows does.
            bool opened = await Windows.System.Launcher.LaunchFolderPathAsync(folder);
            if (!opened)
            {
                ShowNotice("Windows did not open the folder. It is: " + folder, InfoBarSeverity.Warning);
            }
        }
        catch (Exception ex)
        {
            ShowNotice("Could not open the folder: " + ex.Message, InfoBarSeverity.Error);
        }
    }

    /// <summary>Opens the Windows page where OCR language packs are installed.</summary>
    private async void OnOpenOcrSettingsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:regionlanguage"));
        }
        catch (Exception ex)
        {
            ShowNotice("Could not open Windows settings: " + ex.Message, InfoBarSeverity.Error);
        }
    }

    /// <summary>Shares the document as a PDF through the Windows share sheet.</summary>
    private async void OnShareClick(object sender, RoutedEventArgs e)
    {
        if (!VM.HasPages) return;

        try
        {
            // The share sheet needs a file, so the document is written to the session folder first
            // and the person's own save folder is left alone.
            string folder = Path.Combine(Path.GetTempPath(), "SimpleScan", "share");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, VM.SuggestedPdfName());

            await VM.SaveAsPdfAsync(path);
            if (!NativeShell.ShareFile(_hwnd, path, "SimpleScan document"))
            {
                ShowNotice("Windows did not open the share sheet. The PDF is saved at: " + path, InfoBarSeverity.Warning);
            }
        }
        catch (Exception ex)
        {
            App.Log(ex);
            ShowNotice("Could not share the document: " + ex.Message, InfoBarSeverity.Error);
        }
    }

    /// <summary>Prints the pages through the Windows print dialog.</summary>
    private void OnPrintClick(object sender, RoutedEventArgs e)
    {
        if (!VM.HasPages) return;

        var pages = VM.Pages.Select(p => p.Model).ToList();
        if (!NativeShell.PrintPages(_hwnd, pages, "SimpleScan document"))
        {
            ShowNotice("Windows did not open the print dialog.", InfoBarSeverity.Warning);
        }
    }

    private async Task ChangeDefaultFolderAsync()
    {
        var folder = await PickFolderAsync("Choose the default folder for scans");
        if (!string.IsNullOrEmpty(folder)) VM.DefaultSaveDirectory = folder;
    }

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeCombo.SelectedIndex < 0) return;
        VM.Theme = ThemeCombo.SelectedIndex switch
        {
            1 => "light",
            2 => "dark",
            _ => "system"
        };
        ApplyTheme();
    }

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        try
        {
            await RunUpdateCheckAsync(automatic: false);
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private async Task RunUpdateCheckAsync(bool automatic)
    {
        InstallUpdateButton.Visibility = Visibility.Collapsed;
        _availableUpdate = null;
        if (!automatic) UpdateStatusText.Text = "Checking...";

        var result = await UpdateService.CheckAsync(AppInfo.RepositorySlug, AppInfo.Version);
        if (result.Error != null)
        {
            UpdateStatusText.Text = automatic ? $"Could not check for updates: {result.Error}" : result.Error;
            return;
        }

        if (!result.UpdateAvailable)
        {
            UpdateStatusText.Text = automatic
                ? $"Checked {DateTimeOffset.Now:t}. You are on the latest version ({AppInfo.Version})."
                : $"You are on the latest version ({AppInfo.Version}).";
            return;
        }

        _availableUpdate = result;
        bool canInstall = !string.IsNullOrWhiteSpace(result.InstallerUrl);
        UpdateStatusText.Text = canInstall
            ? $"Version {result.LatestVersion} is available."
            : $"Version {result.LatestVersion} is available. This release has no installer, so download it from the releases page.";
        if (canInstall)
        {
            InstallUpdateButton.Content = $"Update to {result.LatestVersion}";
            InstallUpdateButton.Visibility = Visibility.Visible;
        }
    }

    /// <summary>
    /// Downloads the release installer, checks it against the release's SHA256SUMS.txt, and only
    /// runs it after the person confirms. Nothing is installed silently.
    /// </summary>
    private async void OnInstallUpdateClick(object sender, RoutedEventArgs e)
    {
        var update = _availableUpdate;
        if (update == null) return;

        // The button lives inside the Settings dialog, so the confirmation dialog has to wait for
        // that dialog to close first. A ContentDialog cannot open on top of another one.
        try { SettingsDialog.Hide(); } catch { }
        await Task.Yield();

        _dialogOpen = true;
        InstallUpdateButton.IsEnabled = false;
        CheckUpdatesButton.IsEnabled = false;
        try
        {
            var progress = new Progress<string>(text => UpdateStatusText.Text = text);
            var download = await UpdateService.DownloadVerifiedAsync(update, progress);
            if (download.Path == null)
            {
                UpdateStatusText.Text = download.Error ?? "The update could not be downloaded.";
                return;
            }

            UpdateStatusText.Text = $"Version {update.LatestVersion} is downloaded and matches its published checksum.";

            var confirm = new ContentDialog
            {
                Title = Localization.IsArabic(VM.Language)
                    ? $"تثبيت SimpleScan {update.LatestVersion}؟"
                    : $"Install SimpleScan {update.LatestVersion}?",
                Content = Localization.Translate("The installer runs now and SimpleScan closes so its files can be replaced. Your settings and your saved scans stay where they are.", VM.Language),
                PrimaryButtonText = Localization.Translate("Install and restart", VM.Language),
                CloseButtonText = Localization.Translate("Later", VM.Language),
                FlowDirection = Localization.Direction(VM.Language),
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = RootGrid.XamlRoot
            };

            if (await confirm.ShowAsync() != ContentDialogResult.Primary)
            {
                UpdateStatusText.Text = $"Version {update.LatestVersion} is downloaded and ready to install.";
                return;
            }

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(download.Path)
            {
                Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS",
                UseShellExecute = true
            });
            Application.Current.Exit();
        }
        finally
        {
            _dialogOpen = false;
            InstallUpdateButton.IsEnabled = true;
            CheckUpdatesButton.IsEnabled = true;
        }
    }
}
