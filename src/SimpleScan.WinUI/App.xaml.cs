using Microsoft.UI.Xaml;
using SimpleScan.Core.Configuration;
using Windows.Globalization;

namespace SimpleScan.WinUI;

public partial class App : Application
{
    private Window? _window;

    private static readonly string LogFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SimpleScan");

    public static string LogFile { get; } = Path.Combine(LogFolder, "app.log");

    public App()
    {
        UnhandledException += (_, e) => Log(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log(e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { Log(e.Exception); e.SetObserved(); };
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Log("=== SimpleScan starting ===");
        ApplySavedLanguage();
        try
        {
            _window = new MainWindow();
            _window.Activate();
            Log("MainWindow activated.");
        }
        catch (Exception ex)
        {
            Log(ex);
            throw;
        }
    }

    /// <summary>
    /// The interface language is the Windows application language, so it has to be set before the
    /// first resource lookup: the XAML labels are resolved when the page is built.
    /// </summary>
    private static void ApplySavedLanguage()
    {
        try
        {
            var settings = new SettingsService().LoadSettings();
            string language = string.Equals(settings.Language, "ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en";
            ApplicationLanguages.PrimaryLanguageOverride = language;
            Log("Interface language: " + language);
        }
        catch (Exception ex)
        {
            Log("The saved language could not be applied: " + ex.Message);
        }
    }

    public static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(LogFolder);
            File.AppendAllText(LogFile, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}\r\n");
        }
        catch
        {
        }
    }

    public static void Log(Exception? ex)
    {
        if (ex != null) Log(ex.ToString());
    }
}

public static class AppInfo
{
    public static string Version
    {
        get
        {
            var version = typeof(AppInfo).Assembly.GetName().Version;
            if (version == null) return "1.1.0";
            return version.Build > 0 ? $"{version.Major}.{version.Minor}.{version.Build}" : $"{version.Major}.{version.Minor}";
        }
    }

    public const string Name = "SimpleScan";
    public const string RepositoryUrl = "https://github.com/Star-Dust-0/SimpleScan";
    public const string ReleasesUrl = "https://github.com/Star-Dust-0/SimpleScan/releases";
    public const string UpstreamUrl = "https://github.com/jorjanion/SimpleScan";
    public const string RepositorySlug = "Star-Dust-0/SimpleScan";
}
