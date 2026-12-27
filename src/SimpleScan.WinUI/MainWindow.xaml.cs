using System.ComponentModel;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using SimpleScan.Core.Configuration;
using SimpleScan.Core.Export;
using SimpleScan.Core.Models;
using SimpleScan.Core.Ocr;
using SimpleScan.Core.Scanning;
using SimpleScan.Core.Storage;
using SimpleScan.WinUI.Pages;
using SimpleScan.WinUI.Services;
using SimpleScan.WinUI.ViewModels;
using Microsoft.UI;
using Windows.UI;
using WinRT.Interop;

namespace SimpleScan.WinUI;

/// <summary>
/// The window: a native title bar, the status bar, and a frame that holds the workspace and the
/// settings page. Everything a page needs from the window goes through here.
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly IntPtr _hwnd;
    private readonly CompositeScannerService _scannerService;
    private readonly TaskbarProgress _taskbar;
    private readonly DispatcherTimer _updateTimer = new();
    private UpdateCheckResult? _availableUpdate;

    public MainViewModel VM { get; }

    public static MainWindow? Instance { get; private set; }

    /// <summary>Raised with a status line and the update the line is about, when there is one.</summary>
    public event Action<string, UpdateCheckResult?>? UpdateStatusChanged;

    public UpdateCheckResult? AvailableUpdate => _availableUpdate;

    /// <summary>The newest update status line, so opening Settings does not forget one already shown.</summary>
    public string? LastUpdateStatus { get; private set; }

    private void RaiseUpdateStatus(string status, UpdateCheckResult? update)
    {
        LastUpdateStatus = status;
        UpdateStatusChanged?.Invoke(status, update);
    }

    public MainWindow()
    {
        InitializeComponent();
        Instance = this;

        Title = "SimpleScan";
        _hwnd = WindowNative.GetWindowHandle(this);
        _scannerService = new CompositeScannerService();

        VM = new MainViewModel(
            _scannerService,
            new WindowsOcrService(),
            new PdfExportService(),
            new ImageExportService(),
            new SettingsService(),
            new ScanSessionStore());

        RootGrid.DataContext = VM;
        RootGrid.FlowDirection = Loc.Direction;
        VM.UiDispatch = action => DispatcherQueue.TryEnqueue(() => action());
        _taskbar = new TaskbarProgress(_hwnd);

        ToolTipService.SetToolTip(BackButton, Loc.Get("Tooltip_Back", "Back"));
        ToolTipService.SetToolTip(SettingsButton, Loc.Get("Tooltip_Settings", "Settings"));

        ApplyBackdrop();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        ConfigureTitleBar();

        try
        {
            AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "icon.ico"));
        }
        catch
        {
            // The window icon is cosmetic.
        }

        SizeAndCenterWindow();

        // The rail's action bar is pinned under the settings, so the window is not allowed to shrink
        // past the point where the bar and the window controls around it still fit.
        WindowSizing.SetMinimumSize(_hwnd, 900, 560);

        VM.PropertyChanged += OnViewModelPropertyChanged;
        ContentFrame.Navigated += OnFrameNavigated;
        RootGrid.Loaded += OnRootLoaded;
        RootGrid.ActualThemeChanged += (_, _) => SyncTitleBarColors();
        Notices.Raised += OnNoticeRaised;

        Closed += (_, _) =>
        {
            // Never leave a scanner busy, a setting unwritten or a session folder behind.
            VM.CancelScan();
            _updateTimer.Stop();
            VM.FlushSettings();
            VM.Shutdown();
            _scannerService.Dispose();
            _taskbar.Dispose();
            Notices.Raised -= OnNoticeRaised;
            Instance = null;
            App.Log("Window closed.");
        };

        NavigateToWorkspace();
        StartUpdateChecks();
    }

    // ------------------------------------------------------------ title bar

    /// <summary>
    /// Keeps the native caption buttons transparent so the backdrop shows through, and matches
    /// their glyph colour to the theme. Snap Layouts and the close hover are Windows' own.
    /// </summary>
    private void ConfigureTitleBar()
    {
        try
        {
            var titleBar = AppWindow.TitleBar;
            titleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
            titleBar.ButtonBackgroundColor = Colors.Transparent;
            titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
            SyncTitleBarColors();
        }
        catch (Exception ex)
        {
            App.Log("The title bar could not be configured: " + ex.Message);
        }
    }

    private void SyncTitleBarColors()
    {
        try
        {
            bool dark = RootGrid.ActualTheme == ElementTheme.Dark;
            var titleBar = AppWindow.TitleBar;
            titleBar.ButtonForegroundColor = dark ? Colors.White : Colors.Black;
            titleBar.ButtonHoverForegroundColor = dark ? Colors.White : Colors.Black;
            titleBar.ButtonInactiveForegroundColor = dark ? Colors.Gray : Colors.DimGray;
            titleBar.ButtonHoverBackgroundColor = dark
                ? Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)
                : Color.FromArgb(0x14, 0x00, 0x00, 0x00);
        }
        catch
        {
            // A theme change must never take the window down.
        }
    }

    private void SizeAndCenterWindow()
    {
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int width = Math.Min(1240, workArea.Width - 80);
        int height = Math.Min(880, workArea.Height - 80);
        int x = workArea.X + (workArea.Width - width) / 2;
        int y = workArea.Y + (workArea.Height - height) / 2;
        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(x, y, width, height));
    }

    // ----------------------------------------------------------- navigation

    private void NavigateToWorkspace() => ContentFrame.Navigate(typeof(ScanPage), VM);

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        if (ContentFrame.CurrentSourcePageType == typeof(SettingsPage))
        {
            if (ContentFrame.CanGoBack) ContentFrame.GoBack(new DrillInNavigationTransitionInfo());
            return;
        }

        ContentFrame.Navigate(typeof(SettingsPage), VM, new DrillInNavigationTransitionInfo());
    }

    /// <summary>
    /// Ctrl+comma opens Settings, the way the rest of Windows does. The comma key has no VirtualKey
    /// name, so it is matched by its virtual-key code and Ctrl is read from the keyboard state.
    /// </summary>
    private void OnRootKeyDown(object sender, KeyRoutedEventArgs e)
    {
        const int VkOemComma = 188;
        if ((int)e.Key != VkOemComma) return;

        var control = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control);
        if (!control.HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down)) return;

        e.Handled = true;
        OnSettingsClick(sender, new RoutedEventArgs());
    }

    /// <summary>Escape leaves Settings. A scan in progress keeps Escape for itself.</summary>
    private void OnEscapeAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ContentFrame.CurrentSourcePageType != typeof(SettingsPage)) return;
        args.Handled = true;
        if (ContentFrame.CanGoBack) ContentFrame.GoBack(new DrillInNavigationTransitionInfo());
        else NavigateToWorkspace();
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        if (ContentFrame.CanGoBack) ContentFrame.GoBack(new DrillInNavigationTransitionInfo());
        else NavigateToWorkspace();
    }

    private void OnFrameNavigated(object sender, NavigationEventArgs e)
    {
        bool onSettings = ContentFrame.CurrentSourcePageType == typeof(SettingsPage);
        BackButton.Visibility = onSettings ? Visibility.Visible : Visibility.Collapsed;
        SettingsButton.Visibility = onSettings ? Visibility.Collapsed : Visibility.Visible;

        RootGrid.FlowDirection = Loc.Direction;
        ApplyTheme();
    }

    // ------------------------------------------------------------- lifecycle

    private async void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        VersionText.Text = "v" + AppInfo.Version;
        ApplyTheme();

        try
        {
            await VM.InitializeAsync();
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notices.Error(Loc.Get("Status_ScanStartFailed", "Could not start scanning: ") + ex.Message);
        }

        UpdateVisualState();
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

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.Theme)) ApplyTheme();
        if (e.PropertyName == nameof(MainViewModel.Backdrop)) ApplyBackdrop();
        if (e.PropertyName == nameof(MainViewModel.AutoCheckUpdates))
        {
            if (VM.AutoCheckUpdates && !_updateTimer.IsEnabled) _updateTimer.Start();
            else if (!VM.AutoCheckUpdates && _updateTimer.IsEnabled) _updateTimer.Stop();
        }
        UpdateVisualState();
    }

    private void UpdateVisualState()
    {
        BusyRing.IsActive = VM.IsBusy;
        BusyRing.Visibility = VM.IsBusy ? Visibility.Visible : Visibility.Collapsed;

        if (VM.IsBusy) _taskbar.SetIndeterminate();
        else _taskbar.Clear();
    }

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

    // ---------------------------------------------------------------- notices

    private void OnNoticeRaised(string message, InfoBarSeverity severity) => ShowNotice(message, severity);

    public void ShowNotice(string message, InfoBarSeverity severity)
    {
        if (!DispatcherQueue.HasThreadAccess)
        {
            DispatcherQueue.TryEnqueue(() => ShowNotice(message, severity));
            return;
        }

        NoticeBar.Message = message;
        NoticeBar.Severity = severity;
        NoticeBar.Title = severity switch
        {
            InfoBarSeverity.Error => Loc.Get("Notice_Error", "Something went wrong"),
            InfoBarSeverity.Warning => Loc.Get("Notice_Warning", "Warning"),
            InfoBarSeverity.Success => Loc.Get("Notice_Done", "Done"),
            _ => Loc.Get("Notice_Notice", "Notice")
        };
        NoticeBar.Visibility = Visibility.Visible;
        NoticeBar.IsOpen = true;
    }

    public void ClearNotice()
    {
        if (!DispatcherQueue.HasThreadAccess)
        {
            DispatcherQueue.TryEnqueue(ClearNotice);
            return;
        }

        NoticeBar.IsOpen = false;
        NoticeBar.Visibility = Visibility.Collapsed;
    }

    /// <summary>Opens the Windows share sheet for a file. The page owns what it shares; the window owns the handle.</summary>
    public bool ShareFile(string path) => NativeShell.ShareFile(_hwnd, path, "SimpleScan document");

    // ---------------------------------------------------------------- updates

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

    public async Task RunUpdateCheckAsync(bool automatic)
    {
        _availableUpdate = null;
        if (!automatic) RaiseUpdateStatus(Loc.Get("Update_Checking", "Checking..."), null);

        var result = await UpdateService.CheckAsync(AppInfo.RepositorySlug, AppInfo.Version);
        if (result.Error != null)
        {
            RaiseUpdateStatus(automatic ? result.Error : result.Error, null);
            return;
        }

        if (!result.UpdateAvailable)
        {
            string message = automatic
                ? Loc.Format("Update_UpToDateChecked", $"Checked {{0}}. You are on the latest version ({{1}}).", DateTimeOffset.Now.ToString("t"), AppInfo.Version)
                : Loc.Format("Update_UpToDate", $"You are on the latest version ({{0}}).", AppInfo.Version);
            RaiseUpdateStatus(message, null);
            return;
        }

        _availableUpdate = result;
        string available = string.IsNullOrWhiteSpace(result.InstallerUrl)
            ? Loc.Format("Update_AvailableNoInstaller", $"Version {{0}} is available. This release has no installer, so download it from the releases page.", result.LatestVersion)
            : Loc.Format("Update_Available", $"Version {{0}} is available.", result.LatestVersion);

        RaiseUpdateStatus(available, result);
    }

    /// <summary>
    /// Downloads the release installer, checks it against the release's SHA256SUMS.txt, and only
    /// runs it after the person confirms. Nothing is installed silently.
    /// </summary>
    public async Task InstallAvailableUpdateAsync(XamlRoot? root)
    {
        var update = _availableUpdate;
        if (update == null || root == null) return;

        var progress = new Progress<string>(text => RaiseUpdateStatus(text, update));
        var download = await UpdateService.DownloadVerifiedAsync(update, progress);
        if (download.Path == null)
        {
            RaiseUpdateStatus(download.Error ?? Loc.Get("Update_DownloadFailed", "The update could not be downloaded."), update);
            return;
        }

        RaiseUpdateStatus(
            Loc.Format("Update_Verified", $"Version {{0}} is downloaded and matches its published checksum.", update.LatestVersion),
            update);

        bool confirmed = await DialogHost.ConfirmAsync(
            root,
            Loc.Format("Update_InstallTitle", $"Install SimpleScan {{0}}?", update.LatestVersion),
            Loc.Get("Update_InstallBody", "The installer runs now and SimpleScan closes so its files can be replaced. Your settings and your saved scans stay where they are."),
            Loc.Get("Update_InstallNow", "Install and restart"),
            Loc.Get("Common_Later", "Later"));

        if (!confirmed)
        {
            RaiseUpdateStatus(
                Loc.Format("Update_ReadyToInstall", $"Version {{0}} is downloaded and ready to install.", update.LatestVersion),
                update);
            return;
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(download.Path)
            {
                Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS",
                UseShellExecute = true
            });
            Application.Current.Exit();
        }
        catch (Exception ex)
        {
            App.Log(ex);
            Notices.Error(Loc.Get("Update_InstallFailed", "The installer could not be started: ") + ex.Message);
        }
    }
}
