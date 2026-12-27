using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Navigation;
using SimpleScan.Core.Models;
using SimpleScan.WinUI.Services;
using SimpleScan.WinUI.ViewModels;

using Windows.Storage.Pickers;
using WinRT.Interop;

namespace SimpleScan.WinUI.Pages;

/// <summary>
/// Every setting in one page, in the groups the plan lays out: appearance and language, save and
/// export, text recognition, scanners, updates and about. Nothing here is a placeholder.
/// </summary>
public sealed partial class SettingsPage : Page
{
    private MainViewModel? _vm;
    private bool _loadingControls;

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += OnPageLoaded;
        Unloaded += OnPageUnloaded;
    }

    private MainViewModel? VM => _vm;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        if (_vm != null) _vm.PropertyChanged -= OnViewModelPropertyChanged;

        if (e.Parameter is MainViewModel viewModel)
        {
            _vm = viewModel;
            DataContext = viewModel;
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        SettingsOcrLanguageCombo.PlaceholderText = Loc.Get("OcrLanguage_Placeholder", "No OCR language installed");
        NoScannersSavedText.Text = Loc.Get("Scanners_NoneSaved", "No scanners detected yet.");

        SyncControlsFromViewModel();

        var window = MainWindow.Instance;
        if (window != null)
        {
            window.UpdateStatusChanged -= OnUpdateStatusChanged;
            window.UpdateStatusChanged += OnUpdateStatusChanged;
        }

        VersionText.Text = $"SimpleScan {AppInfo.Version}";

        // An update found before this page opened stays on screen instead of being replaced by
        // "not checked yet".
        string? lastStatus = window?.LastUpdateStatus;
        if (!string.IsNullOrEmpty(lastStatus))
        {
            OnUpdateStatusChanged(lastStatus!, window!.AvailableUpdate);
        }
        else
        {
            UpdateStatusText.Text = Loc.Get("Update_NotChecked", "Not checked yet.");
        }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        if (_vm != null) _vm.PropertyChanged -= OnViewModelPropertyChanged;
        if (MainWindow.Instance != null) MainWindow.Instance.UpdateStatusChanged -= OnUpdateStatusChanged;
    }

    private void OnPageLoaded(object sender, RoutedEventArgs e) => SyncControlsFromViewModel();

    private void OnPageUnloaded(object sender, RoutedEventArgs e) { }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.JpegQuality)) JpegQualityText.Text = $"{VM?.JpegQuality ?? 90}%";
    }

    private void SyncControlsFromViewModel()
    {
        if (VM == null) return;

        _loadingControls = true;
        try
        {
            ThemeCombo.SelectedIndex = VM.Theme switch { "light" => 1, "dark" => 2, _ => 0 };
            BackdropCombo.SelectedIndex = VM.Backdrop switch { "mica" => 0, "acrylic" => 2, _ => 1 };
            LanguageCombo.SelectedIndex = Loc.IsRightToLeft ? 1 : 0;
            ImageFormatCombo.SelectedIndex = string.Equals(VM.ImageFormat, "png", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            JpegQualitySlider.Value = VM.JpegQuality;
            JpegQualityText.Text = $"{VM.JpegQuality}%";
            NoScannersSavedText.Visibility = VM.ScannerSettings.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        finally
        {
            _loadingControls = false;
        }
    }

    // ------------------------------------------------------------- appearance

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingControls || VM == null) return;
        VM.Theme = ThemeCombo.SelectedIndex switch { 1 => "light", 2 => "dark", _ => "system" };
    }

    private void OnBackdropChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingControls || VM == null) return;
        VM.Backdrop = BackdropCombo.SelectedIndex switch { 0 => "mica", 2 => "acrylic", _ => "micaalt" };
    }

    /// <summary>
    /// The language is the Windows application language, so the resource files are chosen by the
    /// system. The new language shows the next time the app opens; the layout mirrors immediately.
    /// </summary>
    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingControls || VM == null) return;

        bool arabic = LanguageCombo.SelectedIndex == 1;
        VM.Language = arabic ? "ar" : "en";

        Loc.SetLanguage(arabic ? "ar" : "en");

        if (MainWindow.Instance?.Content is FrameworkElement root)
        {
            root.FlowDirection = arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        }

        Notices.Show(Loc.Get("Status_LanguageChanged", "The language is saved. Restart SimpleScan to see every label in it."));
    }

    // ------------------------------------------------------------ save/export

    private async void OnBrowseFolderClick(object sender, RoutedEventArgs e)
    {
        if (VM == null) return;

        try
        {
            var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
            picker.FileTypeFilter.Add("*");

            var window = MainWindow.Instance;
            if (window == null) return;
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(window));

            var folder = await picker.PickSingleFolderAsync();
            if (folder != null) VM.DefaultSaveDirectory = folder.Path;
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notices.Error(Loc.Get("Status_FolderFailed", "Could not choose the folder: ") + ex.Message);
        }
    }

    private async void OnOpenFolderClick(object sender, RoutedEventArgs e)
    {
        if (VM == null) return;

        try
        {
            string folder = VM.EnsureSaveDirectory();
            if (!await Windows.System.Launcher.LaunchFolderPathAsync(folder))
            {
                Notices.Warning(Loc.Get("Status_FolderOpenFailed", "Windows did not open the folder. It is: ") + folder);
            }
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notices.Error(Loc.Get("Status_FolderFailed", "Could not choose the folder: ") + ex.Message);
        }
    }

    private void OnImageFormatChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingControls || VM == null) return;
        VM.ImageFormat = ImageFormatCombo.SelectedIndex == 1 ? "png" : "jpg";
    }

    private void OnJpegQualityChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        // The slider coerces its value to the minimum while the page is being built, which fires this
        // before the label below it exists. A missing label is not a reason to fail the page.
        if (JpegQualityText != null) JpegQualityText.Text = $"{(int)e.NewValue}%";
        if (_loadingControls || VM == null) return;
        VM.JpegQuality = (int)e.NewValue;
    }

    // -------------------------------------------------------------------- OCR

    private async void OnOpenOcrSettingsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:regionlanguage"));
        }
        catch (Exception ex)
        {
            Notices.Error(Loc.Get("Status_SettingsOpenFailed", "Could not open Windows settings: ") + ex.Message);
        }
    }

    // --------------------------------------------------------------- scanners

    private void OnScannerEnabledToggled(object sender, RoutedEventArgs e)
    {
        // Building the list sets every toggle once; that is not the user changing a preference.
        if (_loadingControls || VM == null) return;
        if (sender is ToggleSwitch { Tag: ScannerPreference preference } toggle)
        {
            if (preference.Enabled == toggle.IsOn) return;
            VM.SetScannerEnabled(preference, toggle.IsOn);
        }
    }

    private void OnScannerDefaultClick(object sender, RoutedEventArgs e)
    {
        if (VM == null) return;
        if (sender is RadioButton { Tag: ScannerPreference preference })
        {
            VM.SetDefaultScanner(preference);
        }
    }

    private void OnScannerMoveUpClick(object sender, RoutedEventArgs e)
    {
        if (VM == null) return;
        if (sender is Button { Tag: ScannerPreference preference }) VM.MoveScanner(preference, -1);
    }

    private void OnScannerMoveDownClick(object sender, RoutedEventArgs e)
    {
        if (VM == null) return;
        if (sender is Button { Tag: ScannerPreference preference }) VM.MoveScanner(preference, 1);
    }

    // ---------------------------------------------------------------- updates

    private void OnUpdateStatusChanged(string status, UpdateCheckResult? update)
    {
        UpdateStatusText.Text = status;

        if (update?.InstallerUrl == null)
        {
            InstallUpdateButton.Visibility = Visibility.Collapsed;
            return;
        }

        InstallUpdateButton.Content = Loc.Format("Update_Button", $"Update to {{0}}", update.LatestVersion);
        InstallUpdateButton.Visibility = Visibility.Visible;
    }

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e)
    {
        var window = MainWindow.Instance;
        if (window == null) return;

        CheckUpdatesButton.IsEnabled = false;
        try
        {
            await window.RunUpdateCheckAsync(automatic: false);
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private async void OnInstallUpdateClick(object sender, RoutedEventArgs e)
    {
        var window = MainWindow.Instance;
        if (window == null) return;

        InstallUpdateButton.IsEnabled = false;
        CheckUpdatesButton.IsEnabled = false;
        try
        {
            await window.InstallAvailableUpdateAsync(XamlRoot);
        }
        finally
        {
            InstallUpdateButton.IsEnabled = true;
            CheckUpdatesButton.IsEnabled = true;
        }
    }
}
