using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using SimpleScan.Core.Export;
using SimpleScan.Core.Models;
using SimpleScan.Core.Scanning;
using SimpleScan.WinUI.Services;
using SimpleScan.WinUI.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace SimpleScan.WinUI.Pages;

/// <summary>
/// The workspace: scanner and settings on the left, the page and its pages on the right.
/// Every action here is also a keyboard shortcut, and every control reflects what the scanner
/// says it can do.
/// </summary>
public sealed partial class ScanPage : Page
{
    private MainViewModel? _vm;
    private bool _loadingControls;
    private bool _syncingPageSelection;

    public ScanPage()
    {
        InitializeComponent();
        Loaded += OnPageLoaded;
        Unloaded += OnPageUnloaded;
    }

    private MainViewModel? VM => _vm;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        if (_vm != null)
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
            _vm.PagesResetting -= OnPagesResetting;
            _vm.PagesReset -= OnPagesReset;
        }

        if (e.Parameter is MainViewModel viewModel)
        {
            _vm = viewModel;
            DataContext = viewModel;
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
            viewModel.PagesResetting += OnPagesResetting;
            viewModel.PagesReset += OnPagesReset;
        }

        ApplyLocalizedStrings();
        BuildChoiceLists();
        SyncControlsFromViewModel();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
            _vm.PagesResetting -= OnPagesResetting;
            _vm.PagesReset -= OnPagesReset;
        }

        DetachPageLists();
    }

    private void OnPagesResetting(object? sender, EventArgs e) => DetachPageLists();

    private void OnPagesReset(object? sender, EventArgs e) => UpdateVisualState();

    private void DetachPageLists()
    {
        _syncingPageSelection = true;
        try
        {
            PageStrip.SelectedItem = null;
            PageStrip.ItemsSource = null;
            PagesGrid.SelectedItem = null;
            PagesGrid.ItemsSource = null;
        }
        finally
        {
            _syncingPageSelection = false;
        }
    }

    private void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        UpdatePreviewCanvasBounds();
        UpdateVisualState();
    }

    private void OnPageUnloaded(object sender, RoutedEventArgs e) { }

    private void ApplyLocalizedStrings()
    {
        AutoOrientSwitch.Header = Loc.Get("AutoOrient_Header", "Auto orient");
        OcrSwitch.Header = Loc.Get("OcrSwitch_Header", "Recognize text (OCR)");
        OcrLanguageCombo.PlaceholderText = Loc.Get("OcrLanguage_Placeholder", "No OCR language installed");
        OcrUnavailableText.Text = Loc.Get("OcrUnavailable_Text", "Windows OCR is not available on this PC.");
        CancelButton.Content = Loc.Get("Common_Cancel", "Cancel");

        ToolTipService.SetToolTip(RefreshScannersButton, Loc.Get("Tooltip_RefreshScanners", "Look for scanners again"));
        ToolTipService.SetToolTip(ScanOptionsButton, Loc.Get("Tooltip_MoreScanOptions", "More scan options"));
        ToolTipService.SetToolTip(CancelButton, Loc.Get("Tooltip_CancelScan", "Stop waiting for this scan"));
        ToolTipService.SetToolTip(RotateLeftButton, Loc.Get("Tooltip_RotateLeft", "Rotate left"));
        ToolTipService.SetToolTip(RotateRightButton, Loc.Get("Tooltip_RotateRight", "Rotate right"));
        ToolTipService.SetToolTip(DeletePageButton, Loc.Get("Tooltip_DeletePage", "Delete page"));
        ToolTipService.SetToolTip(SingleViewButton, Loc.Get("Tooltip_SingleView", "Single page"));
        ToolTipService.SetToolTip(BookletViewButton, Loc.Get("Tooltip_BookletView", "Two pages"));
        ToolTipService.SetToolTip(GridViewButton, Loc.Get("Tooltip_GridView", "Page grid"));
        ToolTipService.SetToolTip(ZoomOutButton, Loc.Get("Tooltip_ZoomOut", "Zoom out"));
        ToolTipService.SetToolTip(ZoomInButton, Loc.Get("Tooltip_ZoomIn", "Zoom in"));
        ToolTipService.SetToolTip(FitButton, Loc.Get("Tooltip_FitWindow", "Fit to window"));
        ToolTipService.SetToolTip(ClearAllButton, Loc.Get("Tooltip_ClearAll", "Remove every page from this document"));
        ToolTipService.SetToolTip(AddPageButton, Loc.Get("Tooltip_AddPage", "Scan another page"));
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.AvailableDpis) or nameof(MainViewModel.AvailableColorModes)
            or nameof(MainViewModel.SupportsFeeder) or nameof(MainViewModel.SupportsDuplex))
        {
            BuildChoiceLists();
            SyncDpiSelection();
        }

        if (e.PropertyName == nameof(MainViewModel.SelectedDpi)) SyncDpiSelection();

        UpdateVisualState();
    }

    // ------------------------------------------------------------- choice lists

    private void BuildChoiceLists()
    {
        if (VM == null) return;

        _loadingControls = true;
        try
        {
            SourceCombo.Items.Clear();
            SourceCombo.Items.Add(NewChoice(Loc.Get("Source_Flatbed", "Flatbed"), "flatbed"));
            if (VM.SupportsFeeder || VM.SelectedSource == DocumentSource.Feeder)
            {
                SourceCombo.Items.Add(NewChoice(Loc.Get("Source_Feeder", "Document feeder"), "feeder"));
            }

            SelectChoice(SourceCombo, VM.SelectedSource == DocumentSource.Feeder ? "feeder" : "flatbed");

            ColorModeCombo.Items.Clear();
            IReadOnlyList<ScanColorMode> modes = VM.AvailableColorModes.Count > 0
                ? VM.AvailableColorModes
                : ScannerCapabilities.Unknown.SupportedColorModes;
            foreach (var mode in modes)
            {
                ColorModeCombo.Items.Add(NewChoice(ColorModeName(mode), mode.ToString()));
            }

            SelectChoice(ColorModeCombo, VM.SelectedColorMode.ToString());

            PageSizeCombo.Items.Clear();
            PageSizeCombo.Items.Add(NewChoice(Loc.Get("PageSize_A4", "A4"), ScanPageSize.A4.ToString()));
            PageSizeCombo.Items.Add(NewChoice(Loc.Get("PageSize_Letter", "Letter"), ScanPageSize.Letter.ToString()));
            PageSizeCombo.Items.Add(NewChoice(Loc.Get("PageSize_Legal", "Legal"), ScanPageSize.Legal.ToString()));
            PageSizeCombo.Items.Add(NewChoice(Loc.Get("PageSize_Auto", "Auto"), ScanPageSize.Auto.ToString()));
            SelectChoice(PageSizeCombo, VM.SelectedPageSize.ToString());

            ItemTypeCombo.Items.Clear();
            ItemTypeCombo.Items.Add(NewChoice(Loc.Get("ItemType_Document", "Document"), ScanItemType.Document.ToString()));
            ItemTypeCombo.Items.Add(NewChoice(Loc.Get("ItemType_Text", "Text"), ScanItemType.Text.ToString()));
            ItemTypeCombo.Items.Add(NewChoice(Loc.Get("ItemType_Photo", "Photo"), ScanItemType.Photo.ToString()));
            SelectChoice(ItemTypeCombo, VM.SelectedItemType.ToString());

            PageSidesCombo.Items.Clear();
            PageSidesCombo.Items.Add(NewChoice(Loc.Get("Sides_One", "1-sided"), ScanPageSides.OneSided.ToString()));
            PageSidesCombo.Items.Add(NewChoice(Loc.Get("Sides_Two", "2-sided"), ScanPageSides.TwoSided.ToString()));
            SelectChoice(PageSidesCombo, VM.SelectedPageSides.ToString());

            OutputSizeCombo.Items.Clear();
            OutputSizeCombo.Items.Add(NewChoice(Loc.Get("OutputSize_Same", "Same as input"), ScanPageSize.Auto.ToString()));
            OutputSizeCombo.Items.Add(NewChoice(Loc.Get("PageSize_A4", "A4"), ScanPageSize.A4.ToString()));
            OutputSizeCombo.Items.Add(NewChoice(Loc.Get("PageSize_Letter", "Letter"), ScanPageSize.Letter.ToString()));
            OutputSizeCombo.Items.Add(NewChoice(Loc.Get("PageSize_Legal", "Legal"), ScanPageSize.Legal.ToString()));
            SelectChoice(OutputSizeCombo, VM.SelectedOutputPageSize.ToString());

            OutputOrientationCombo.Items.Clear();
            OutputOrientationCombo.Items.Add(NewChoice(Loc.Get("Orientation_Portrait", "Portrait"), ScanOrientation.Portrait.ToString()));
            OutputOrientationCombo.Items.Add(NewChoice(Loc.Get("Orientation_Landscape", "Landscape"), ScanOrientation.Landscape.ToString()));
            SelectChoice(OutputOrientationCombo, VM.SelectedOutputOrientation.ToString());
        }
        finally
        {
            _loadingControls = false;
        }
    }

    private static ComboBoxItem NewChoice(string text, string tag) => new() { Content = text, Tag = tag };

    private static void SelectChoice(ComboBox combo, string tag)
    {
        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem choice && string.Equals(choice.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = choice;
                return;
            }
        }

        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    private static string? SelectedTag(ComboBox combo) => (combo.SelectedItem as ComboBoxItem)?.Tag as string;

    private static string ColorModeName(ScanColorMode mode) => mode switch
    {
        ScanColorMode.Grayscale => Loc.Get("ColorMode_Grayscale", "Grayscale"),
        ScanColorMode.BlackAndWhite => Loc.Get("ColorMode_BlackAndWhite", "Black & white"),
        _ => Loc.Get("ColorMode_Color", "Color")
    };

    /// <summary>
    /// The resolution list is bound, but rebuilding it clears the combo's selection, so the chosen
    /// value is put back by hand.
    /// </summary>
    private void SyncDpiSelection()
    {
        if (VM == null) return;
        DpiCombo.SelectedItem = VM.SelectedDpi;
    }

    private void SyncControlsFromViewModel()
    {
        if (VM == null) return;

        _loadingControls = true;
        try
        {
            SelectChoice(SourceCombo, VM.SelectedSource == DocumentSource.Feeder ? "feeder" : "flatbed");
            SelectChoice(ColorModeCombo, VM.SelectedColorMode.ToString());
            SelectChoice(PageSizeCombo, VM.SelectedPageSize.ToString());
            SelectChoice(ItemTypeCombo, VM.SelectedItemType.ToString());
            SelectChoice(PageSidesCombo, VM.SelectedPageSides.ToString());
            SelectChoice(OutputSizeCombo, VM.SelectedOutputPageSize.ToString());
            SelectChoice(OutputOrientationCombo, VM.SelectedOutputOrientation.ToString());
        }
        finally
        {
            _loadingControls = false;
        }

        SyncDpiSelection();
        UpdateVisualState();
    }

    // ---------------------------------------------------------------- settings

    private void OnSourceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingControls || VM == null) return;
        VM.SelectedSource = SelectedTag(SourceCombo) == "feeder" ? DocumentSource.Feeder : DocumentSource.Flatbed;
    }

    private void OnColorModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingControls || VM == null) return;
        if (Enum.TryParse<ScanColorMode>(SelectedTag(ColorModeCombo), out var mode)) VM.SelectedColorMode = mode;
    }

    private void OnPageSizeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingControls || VM == null) return;
        if (Enum.TryParse<ScanPageSize>(SelectedTag(PageSizeCombo), out var size)) VM.SelectedPageSize = size;
    }

    private void OnItemTypeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingControls || VM == null) return;
        if (Enum.TryParse<ScanItemType>(SelectedTag(ItemTypeCombo), out var type))
        {
            VM.SelectedItemType = type;
            SelectChoice(ColorModeCombo, VM.SelectedColorMode.ToString());
        }
    }

    private void OnPageSidesChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingControls || VM == null) return;
        if (Enum.TryParse<ScanPageSides>(SelectedTag(PageSidesCombo), out var sides)) VM.SelectedPageSides = sides;
    }

    private void OnOutputSizeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingControls || VM == null) return;
        if (Enum.TryParse<ScanPageSize>(SelectedTag(OutputSizeCombo), out var size)) VM.SelectedOutputPageSize = size;
    }

    private void OnOutputOrientationChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingControls || VM == null) return;
        if (Enum.TryParse<ScanOrientation>(SelectedTag(OutputOrientationCombo), out var orientation))
        {
            VM.SelectedOutputOrientation = orientation;
        }
    }

    // ----------------------------------------------------------------- scanning

    private async void OnRefreshScannersClick(object sender, RoutedEventArgs e)
    {
        if (VM == null) return;
        try
        {
            await VM.RefreshScannersAsync();
            BuildChoiceLists();
            SyncControlsFromViewModel();
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notices.Error(ex.Message);
        }
    }

    private async void OnScanClick(object sender, RoutedEventArgs e) => await RunScanAsync();

    private async void OnPreviewScanClick(object sender, RoutedEventArgs e)
    {
        if (VM == null) return;
        MainWindow.Instance?.ClearNotice();
        try
        {
            await VM.ScanPreviewAsync();
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notices.Error(ex.Message);
        }

        UpdateVisualState();
    }

    private async void OnScanFeederClick(object sender, RoutedEventArgs e)
    {
        if (VM == null) return;
        if (!VM.SupportsFeeder)
        {
            Notices.Warning(Loc.Get("Status_NoFeeder", "This scanner does not offer a document feeder."));
            return;
        }

        VM.SelectedSource = DocumentSource.Feeder;
        SelectChoice(SourceCombo, "feeder");
        await RunScanAsync();
    }

    private async Task RunScanAsync()
    {
        if (VM == null) return;
        MainWindow.Instance?.ClearNotice();
        try
        {
            await VM.ScanPageAsync();
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notices.Error(ex.Message);
        }

        UpdateVisualState();
    }

    private void OnCancelScanClick(object sender, RoutedEventArgs e)
    {
        VM?.CancelScan();
        UpdateVisualState();
    }

    // ------------------------------------------------------------------ export

    private async void OnSavePdfClick(object sender, RoutedEventArgs e) => await SavePdfAsync();

    private async Task SavePdfAsync()
    {
        if (VM == null || !VM.HasPages || VM.IsBusy) return;
        MainWindow.Instance?.ClearNotice();

        try
        {
            string targetPath;
            if (VM.PromptSaveLocation)
            {
                string? path = await PickPdfPathAsync(VM.SuggestedPdfName());
                if (string.IsNullOrEmpty(path)) return;
                targetPath = path!;
            }
            else
            {
                targetPath = Path.Combine(VM.EnsureSaveDirectory(), VM.SuggestedPdfName());
            }

            await VM.SaveAsPdfAsync(targetPath);
            await DialogHost.ShowAsync(XamlRoot,
                Loc.Get("Dialog_PdfSaved", "PDF saved"),
                Loc.Get("Dialog_SavedTo", "The document was saved to:") + "\n" + targetPath,
                Loc.Get("Common_OK", "OK"));
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notices.Error(Loc.Get("Status_PdfFailed", "Could not save the PDF: ") + ex.Message);
        }

        UpdateVisualState();
    }

    /// <summary>The format Settings asks for, so the buttons and the shortcut agree with it.</summary>
    private ExportImageFormat DefaultExportImageFormat()
        => string.Equals(VM?.ImageFormat, "png", StringComparison.OrdinalIgnoreCase)
            ? ExportImageFormat.Png
            : ExportImageFormat.Jpeg;

    private async void OnSaveImagesClick(object sender, RoutedEventArgs e) => await SaveImagesAsync(DefaultExportImageFormat());

    private async void OnSaveImagesAsJpgClick(object sender, RoutedEventArgs e) => await SaveImagesAsync(ExportImageFormat.Jpeg);

    private async void OnSaveImagesAsPngClick(object sender, RoutedEventArgs e) => await SaveImagesAsync(ExportImageFormat.Png);

    private async Task SaveImagesAsync(ExportImageFormat format)
    {
        if (VM == null || !VM.HasPages || VM.IsBusy) return;
        MainWindow.Instance?.ClearNotice();

        try
        {
            string targetFolder;
            if (VM.PromptSaveLocation)
            {
                string? folder = await PickFolderAsync(Loc.Get("Dialog_ChooseImageFolder", "Choose a folder for the scanned images"));
                if (string.IsNullOrEmpty(folder)) return;
                targetFolder = folder!;
            }
            else
            {
                targetFolder = VM.EnsureSaveDirectory();
            }

            var exported = await VM.SaveAsImagesAsync(targetFolder, format);
            string summary = exported.Count == 1
                ? Loc.Get("Dialog_OneImageSavedTo", "1 image saved to:")
                : Loc.Format("Dialog_ManyImagesSavedTo", "{0} images saved to:", exported.Count);

            await DialogHost.ShowAsync(XamlRoot,
                Loc.Get("Dialog_ImagesSaved", "Images saved"),
                summary + "\n" + targetFolder,
                Loc.Get("Common_OK", "OK"));
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notices.Error(Loc.Get("Status_ImagesFailed", "Could not save the images: ") + ex.Message);
        }

        UpdateVisualState();
    }

    private void OnCopyTextClick(object sender, RoutedEventArgs e) => CopyRecognizedText();

    private void CopyRecognizedText()
    {
        if (VM == null) return;

        string text = VM.BuildOcrText();
        if (string.IsNullOrWhiteSpace(text))
        {
            Notices.Show(Loc.Get("Status_NoText", "No recognized text yet. Turn on text recognition and scan a page first."));
            return;
        }

        try
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
            Clipboard.Flush();
            Notices.Success(Loc.Get("Status_TextCopied", "Recognized text copied to the clipboard."));
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notices.Error(Loc.Get("Status_CopyFailed", "Could not copy the text: ") + ex.Message);
        }
    }

    private async void OnShareClick(object sender, RoutedEventArgs e)
    {
        if (VM == null || !VM.HasPages || VM.IsBusy) return;

        try
        {
            // The share sheet needs a file, so the document is written to the session folder first
            // and the person's own save folder is left alone.
            string folder = Path.Combine(Path.GetTempPath(), "SimpleScan", "share");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, VM.SuggestedPdfName());

            await VM.SaveAsPdfAsync(path);

            var window = MainWindow.Instance;
            if (window == null || !window.ShareFile(path))
            {
                Notices.Warning(Loc.Get("Status_ShareFailed", "Windows did not open the share sheet. The PDF is saved at: ") + path);
            }
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notices.Error(Loc.Get("Status_ShareError", "Could not share the document: ") + ex.Message);
        }

        UpdateVisualState();
    }

    /// <summary>
    /// Prints the pages through the Windows print dialog. The pages are decoded first, then drawn on
    /// the printer's device context in order; the dialog picks the printer, the copies and the
    /// orientation.
    /// </summary>
    private async void OnPrintClick(object sender, RoutedEventArgs e)
    {
        if (VM == null || !VM.HasPages || VM.IsBusy) return;

        try
        {
            var window = MainWindow.Instance;
            if (window == null) return;

            Notices.Show(Loc.Get("Status_PrintLoading", "Preparing the pages for printing..."));
            var pages = await PrinterService.LoadPagesAsync(VM.Pages.Select(p => p.Model).ToList());
            if (pages.Count == 0) return;

            // The dialog is the window's, so it opens here; the pages are drawn on a background thread
            // so a long document does not freeze the window while it prints.
            var choice = PrinterService.ShowPrintDialog(WindowNative.GetWindowHandle(window), pages.Count);
            if (choice.Cancelled) return;

            if (choice.Session == null)
            {
                Notices.Error(Loc.Get("Status_PrintFailed", "The document could not be printed: ") + choice.Error);
                return;
            }

            PrintOutcome outcome = PrintOutcome.Failed("The print job did not start.");
            bool wasBusy = VM.IsBusy;
            VM.IsBusy = true;
            try
            {
                using var session = choice.Session;
                outcome = await Task.Run(() => PrinterService.RenderPages(session, pages, "SimpleScan document"));
            }
            finally
            {
                VM.IsBusy = wasBusy;
                UpdateVisualState();
            }

            if (outcome.Printed)
            {
                Notices.Success(Loc.Get("Status_PrintSent", "The document was sent to the printer."));
            }
            else
            {
                Notices.Error(Loc.Get("Status_PrintFailed", "The document could not be printed: ") + outcome.Error);
            }
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notices.Error(Loc.Get("Status_PrintFailed", "The document could not be printed: ") + ex.Message);
        }
    }

    // -------------------------------------------------------------------- pages

    private async void OnRotateLeftClick(object sender, RoutedEventArgs e) => await RotateAsync(clockwise: false);

    private async void OnRotateRightClick(object sender, RoutedEventArgs e) => await RotateAsync(clockwise: true);

    private async Task RotateAsync(bool clockwise)
    {
        if (VM == null || !VM.HasSelectedPage || VM.IsBusy) return;
        try
        {
            await VM.RotateSelectedPageAsync(clockwise);
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notices.Error(Loc.Get("Status_RotateFailed", "Could not rotate the page: ") + ex.Message);
        }

        UpdateVisualState();
    }

    private void OnDeletePageClick(object sender, RoutedEventArgs e)
    {
        if (VM == null || !VM.HasSelectedPage || VM.IsBusy) return;
        VM.DeletePage(VM.SelectedPage);
    }

    private async void OnClearAllPagesClick(object sender, RoutedEventArgs e)
    {
        if (VM == null || !VM.HasPages || VM.IsBusy) return;

        bool confirmed = await DialogHost.ConfirmAsync(XamlRoot,
            Loc.Get("Dialog_ClearTitle", "Clear document"),
            Loc.Get("Dialog_ClearBody", "Remove all scanned pages from this document? This cannot be undone."),
            Loc.Get("Dialog_ClearConfirm", "Clear document"),
            Loc.Get("Common_Cancel", "Cancel"));

        if (confirmed) VM.ClearAllPages();
    }

    private void OnGridPageDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (VM == null) return;
        if (sender is FrameworkElement { DataContext: PageViewModel page })
        {
            VM.SelectedPage = page;
            VM.PreviewViewMode = "single";
            UpdateVisualState();
        }
    }

    private void OnPageStripSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingPageSelection || VM == null) return;
        if (PageStrip.SelectedItem is PageViewModel page && !ReferenceEquals(VM.SelectedPage, page))
        {
            VM.SelectedPage = page;
        }
    }

    private void OnPagesGridSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingPageSelection || VM == null || PagesGrid.Visibility != Visibility.Visible) return;
        if (PagesGrid.SelectedItem is PageViewModel page && !ReferenceEquals(VM.SelectedPage, page))
        {
            VM.SelectedPage = page;
        }
    }

    private PageViewModel? MenuPage(object sender) =>
        (sender as FrameworkElement)?.DataContext as PageViewModel;

    private async void OnPageRotateLeftClick(object sender, RoutedEventArgs e)
    {
        if (VM == null || VM.IsBusy) return;
        var page = MenuPage(sender);
        if (page == null) return;
        VM.SelectedPage = page;
        await RotateAsync(clockwise: false);
    }

    private async void OnPageRotateRightClick(object sender, RoutedEventArgs e)
    {
        if (VM == null || VM.IsBusy) return;
        var page = MenuPage(sender);
        if (page == null) return;
        VM.SelectedPage = page;
        await RotateAsync(clockwise: true);
    }

    private void OnPageDeleteClick(object sender, RoutedEventArgs e)
    {
        if (VM == null || VM.IsBusy) return;
        VM.DeletePage(MenuPage(sender));
    }

    private async void OnPageSaveClick(object sender, RoutedEventArgs e)
    {
        if (VM == null || VM.IsBusy) return;
        var page = MenuPage(sender);
        if (page == null) return;

        VM.SelectedPage = page;
        MainWindow.Instance?.ClearNotice();

        try
        {
            string targetFolder;
            if (VM.PromptSaveLocation)
            {
                string? folder = await PickFolderAsync(Loc.Get("Dialog_ChooseImageFolder", "Choose a folder for the scanned images"));
                if (string.IsNullOrEmpty(folder)) return;
                targetFolder = folder!;
            }
            else
            {
                targetFolder = VM.EnsureSaveDirectory();
            }

            // One page, not the whole document: this menu sits on a single thumbnail.
            var exported = await VM.SaveSinglePageAsImageAsync(page, targetFolder, DefaultExportImageFormat());
            await DialogHost.ShowAsync(XamlRoot,
                Loc.Get("Dialog_ImageSaved", "Image saved"),
                Loc.Get("Dialog_SavedTo", "The document was saved to:") + "\n" + exported,
                Loc.Get("Common_OK", "OK"));
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notices.Error(Loc.Get("Status_ImagesFailed", "Could not save the images: ") + ex.Message);
        }

        UpdateVisualState();
    }

    private void OnPageCopyTextClick(object sender, RoutedEventArgs e)
    {
        if (VM == null) return;
        var page = MenuPage(sender);
        if (page == null) return;

        if (string.IsNullOrWhiteSpace(page.OcrText))
        {
            Notices.Show(Loc.Get("Status_NoText", "No recognized text yet. Turn on text recognition and scan a page first."));
            return;
        }

        try
        {
            var package = new DataPackage();
            package.SetText(page.OcrText);
            Clipboard.SetContent(package);
            Clipboard.Flush();
            Notices.Success(Loc.Get("Status_TextCopied", "Recognized text copied to the clipboard."));
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notices.Error(Loc.Get("Status_CopyFailed", "Could not copy the text: ") + ex.Message);
        }
    }

    // --------------------------------------------------------------------- view

    private void OnViewModeClick(object sender, RoutedEventArgs e)
    {
        if (VM == null) return;
        if (sender is FrameworkElement element && element.Tag is string mode) VM.PreviewViewMode = mode;
        UpdateVisualState();
    }

    private void OnZoomInClick(object sender, RoutedEventArgs e) => ZoomBy(1.25);

    private void OnZoomOutClick(object sender, RoutedEventArgs e) => ZoomBy(1 / 1.25);

    private void OnFitClick(object sender, RoutedEventArgs e)
    {
        if (VM == null || VM.PreviewViewMode == "grid" || !VM.HasDisplayedPage) return;
        try
        {
            PreviewScroller.ChangeView(0, 0, 1.0f);
            ZoomText.Text = "100%";
        }
        catch (Exception ex)
        {
            App.Log("Fit zoom failed: " + ex.Message);
        }
    }

    private void ZoomBy(double factor)
    {
        if (VM == null || VM.PreviewViewMode == "grid" || !VM.HasDisplayedPage) return;
        if (PreviewScroller.Visibility != Visibility.Visible) return;

        try
        {
            double next = Math.Clamp(PreviewScroller.ZoomFactor * factor,
                PreviewScroller.MinZoomFactor, PreviewScroller.MaxZoomFactor);
            PreviewScroller.ChangeView(null, null, (float)next);
            ZoomText.Text = $"{next * 100:0}%";
        }
        catch (Exception ex)
        {
            App.Log("Zoom failed: " + ex.Message);
        }
    }

    private void OnPreviewViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
    {
        if (ZoomText != null) ZoomText.Text = $"{PreviewScroller.ZoomFactor * 100:0}%";
    }

    private void OnPreviewScrollerSizeChanged(object sender, SizeChangedEventArgs e) => UpdatePreviewCanvasBounds();

    private void UpdatePreviewCanvasBounds()
    {
        if (PreviewScroller == null || PreviewCanvas == null) return;
        if (PreviewScroller.ActualWidth <= 40 || PreviewScroller.ActualHeight <= 40) return;

        double maxWidth = Math.Max(120, PreviewScroller.ActualWidth - 32);
        double maxHeight = Math.Max(120, PreviewScroller.ActualHeight - 32);
        PreviewCanvas.MaxWidth = maxWidth;
        PreviewCanvas.MaxHeight = maxHeight;
    }

    private static string FormatPageCount(int count)
    {
        if (count == 1) return Loc.Get("Status_PageCountOne", "1 page");
        if (count == 2 && Loc.IsRightToLeft) return Loc.Get("Status_PageCountTwo", "صفحتان");
        if (count > 10 && Loc.IsRightToLeft) return Loc.Format("Status_PageCountMany", "{0} صفحة", count);
        return Loc.Format("Status_PageCount", "{0} pages", count);
    }

    private void UpdateVisualState()
    {
        if (VM == null) return;

        bool hasPages = VM.HasPages;
        bool hasSelection = VM.HasSelectedPage && VM.SelectedPage != null;
        bool gridMode = VM.PreviewViewMode == "grid";
        bool bookletMode = VM.PreviewViewMode == "booklet";

        // A preview scan is a page on the canvas too, even before the first real page exists: the
        // image and the empty state follow what is actually displayed, not the page count.
        bool hasDisplayed = VM.DisplayedPage != null;
        bool showGrid = gridMode && hasPages;
        bool showPreview = !showGrid && hasDisplayed;

        EmptyState.Visibility = hasDisplayed ? Visibility.Collapsed : Visibility.Visible;
        PreviewScroller.Visibility = showPreview ? Visibility.Visible : Visibility.Collapsed;
        PreviewFirstBorder.Visibility = showPreview ? Visibility.Visible : Visibility.Collapsed;

        _syncingPageSelection = true;
        try
        {
            var validSelection = VM.SelectedPage != null && VM.Pages.Contains(VM.SelectedPage)
                ? VM.SelectedPage
                : null;

            if (!ReferenceEquals(PageStrip.ItemsSource, VM.Pages))
            {
                PageStrip.ItemsSource = VM.Pages;
            }

            if (!ReferenceEquals(PageStrip.SelectedItem, validSelection))
            {
                PageStrip.SelectedItem = validSelection;
            }

            if (showGrid)
            {
                PagesGrid.Visibility = Visibility.Visible;
                if (!ReferenceEquals(PagesGrid.ItemsSource, VM.Pages))
                {
                    PagesGrid.ItemsSource = VM.Pages;
                }

                if (!ReferenceEquals(PagesGrid.SelectedItem, validSelection))
                {
                    PagesGrid.SelectedItem = validSelection;
                }
            }
            else
            {
                if (PagesGrid.ItemsSource != null)
                {
                    PagesGrid.SelectedItem = null;
                    PagesGrid.ItemsSource = null;
                }

                PagesGrid.Visibility = Visibility.Collapsed;
            }
        }
        finally
        {
            _syncingPageSelection = false;
        }

        PageIndicator.Text = hasSelection
            ? Loc.Format("Status_PageOf", "Page {0} of {1}", VM.SelectedPage!.DisplayPageNumber, VM.Pages.Count)
            : VM.PreviewPage != null
                ? Loc.Get("Status_Preview", "Preview")
                : Loc.Get("Status_NoPages", "No pages");

        PageCountText.Text = hasPages
            ? FormatPageCount(VM.Pages.Count)
            : Loc.Get("Status_NoPagesYet", "No pages yet");

        var nextImage = bookletMode && hasSelection ? NextPageImage() : null;
        bool showSecondPage = bookletMode && nextImage != null;
        PreviewSecondColumn.Width = showSecondPage ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        PreviewSecondBorder.Visibility = showSecondPage ? Visibility.Visible : Visibility.Collapsed;
        PreviewSecondImage.Source = showSecondPage ? nextImage : null;

        bool canZoom = showPreview && !VM.IsBusy;
        ZoomOutButton.IsEnabled = canZoom;
        ZoomInButton.IsEnabled = canZoom;
        FitButton.IsEnabled = canZoom;
        ZoomText.Opacity = canZoom ? 1.0 : 0.45;
        if (string.IsNullOrWhiteSpace(ZoomText.Text)) ZoomText.Text = $"{PreviewScroller.ZoomFactor * 100:0}%";

        RotateLeftButton.IsEnabled = hasSelection && !VM.IsBusy;
        RotateRightButton.IsEnabled = hasSelection && !VM.IsBusy;
        DeletePageButton.IsEnabled = hasSelection && !VM.IsBusy;
        ClearAllButton.IsEnabled = (hasPages || VM.PreviewPage != null) && !VM.IsBusy;
        SavePdfButton.IsEnabled = hasPages && !VM.IsBusy;
        SaveImagesButton.IsEnabled = hasPages && !VM.IsBusy;
        CopyTextButton.IsEnabled = hasPages && !VM.IsBusy;
        ShareButton.IsEnabled = hasPages && !VM.IsBusy;
        PrintButton.IsEnabled = hasPages && !VM.IsBusy;
        ScanButton.IsEnabled = VM.CanStartScan;
        ScanOptionsButton.IsEnabled = VM.CanStartScan;
        EmptyScanButton.IsEnabled = VM.CanStartScan;
        AddPageButton.IsEnabled = VM.CanStartScan;
        CancelButton.Visibility = VM.IsScanning ? Visibility.Visible : Visibility.Collapsed;
        CancelButton.IsEnabled = VM.IsScanning && !VM.IsCancelling;
        RefreshScannersButton.IsEnabled = !VM.IsBusy;

        SourceCombo.IsEnabled = !VM.IsBusy && (VM.SupportsFeeder || VM.SelectedSource == DocumentSource.Flatbed);
        ColorModeCombo.IsEnabled = !VM.IsBusy;
        DpiCombo.IsEnabled = !VM.IsBusy;
        PageSizeCombo.IsEnabled = !VM.IsBusy;
        ItemTypeCombo.IsEnabled = !VM.IsBusy;
        PageSidesCombo.IsEnabled = !VM.IsBusy && VM.SupportsDuplex;
        OutputSizeCombo.IsEnabled = !VM.IsBusy;
        OutputOrientationCombo.IsEnabled = !VM.IsBusy;
        OcrSwitch.IsEnabled = !VM.IsBusy && VM.OcrAvailable;
        OcrLanguageCombo.IsEnabled = !VM.IsBusy && VM.OcrAvailable;
        OcrUnavailableText.Visibility = VM.OcrAvailable ? Visibility.Collapsed : Visibility.Visible;

        PreviewScanItem.IsEnabled = VM.SupportsPreview;
        FeederScanItem.IsEnabled = VM.SupportsFeeder;

        SingleViewButton.IsChecked = VM.PreviewViewMode == "single";
        BookletViewButton.IsChecked = bookletMode;
        GridViewButton.IsChecked = gridMode;
    }

    /// <summary>The page that faces the selected one in booklet view, when there is one.</summary>
    private ImageSource? NextPageImage()
    {
        if (VM == null) return null;
        var selected = VM.SelectedPage;
        if (selected == null) return null;

        int index = VM.Pages.IndexOf(selected);
        return index >= 0 && index + 1 < VM.Pages.Count ? VM.Pages[index + 1].PreviewImage : null;
    }

    // ------------------------------------------------------------------ pickers

    private async Task<string?> PickPdfPathAsync(string suggestedName)
    {
        var window = MainWindow.Instance;
        if (window == null) return null;

        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = Path.GetFileNameWithoutExtension(suggestedName)
        };

        picker.FileTypeChoices.Add("PDF document", new List<string> { ".pdf" });
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(window));

        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    private async Task<string?> PickFolderAsync(string description)
    {
        var window = MainWindow.Instance;
        if (window == null) return null;

        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(window));

        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    // -------------------------------------------------------------- accelerators

    private void OnScanAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (VM?.CanStartScan != true) return;
        args.Handled = true;
        _ = RunScanAsync();
    }

    private void OnSavePdfAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (VM == null || !VM.HasPages || VM.IsBusy) return;
        args.Handled = true;
        _ = SavePdfAsync();
    }

    private void OnSaveImagesAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (VM == null || !VM.HasPages || VM.IsBusy) return;
        args.Handled = true;
        _ = SaveImagesAsync(DefaultExportImageFormat());
    }

    private void OnCopyTextAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        // Ctrl+C belongs to a text box when one has focus.
        if (FocusManager.GetFocusedElement(XamlRoot) is TextBox) return;
        if (VM == null || !VM.HasPages || VM.IsBusy) return;
        args.Handled = true;
        CopyRecognizedText();
    }

    private void OnRotateRightAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (VM == null || !VM.HasSelectedPage || VM.IsBusy) return;
        args.Handled = true;
        _ = RotateAsync(clockwise: true);
    }

    private void OnRotateLeftAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (VM == null || !VM.HasSelectedPage || VM.IsBusy) return;
        args.Handled = true;
        _ = RotateAsync(clockwise: false);
    }

    private void OnDeleteAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (FocusManager.GetFocusedElement(XamlRoot) is TextBox or ComboBox) return;
        if (VM == null || !VM.HasSelectedPage || VM.IsBusy) return;
        args.Handled = true;
        VM.DeletePage(VM.SelectedPage);
    }

    private void OnZoomInAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (VM == null || VM.PreviewViewMode == "grid" || !VM.HasDisplayedPage) return;
        args.Handled = true;
        ZoomBy(1.25);
    }

    private void OnZoomOutAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (VM == null || VM.PreviewViewMode == "grid" || !VM.HasDisplayedPage) return;
        args.Handled = true;
        ZoomBy(1 / 1.25);
    }

    private void OnFitAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (VM == null || VM.PreviewViewMode == "grid" || !VM.HasDisplayedPage) return;
        args.Handled = true;
        OnFitClick(sender, new RoutedEventArgs());
    }

    private void OnEscapeAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (VM?.IsScanning != true) return;
        args.Handled = true;
        VM.CancelScan();
        UpdateVisualState();
    }
}
