using System.Reflection;
using Microsoft.UI.Xaml;
using SimpleScan.Core.Configuration;
using SimpleScan.WinUI.Services;

namespace SimpleScan.WinUI;

public partial class App : Application
{
    private Window? _window;

    private static readonly string LogFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SimpleScan");

    public static string LogFile { get; } = Path.Combine(LogFolder, "app.log");

    [ThreadStatic]
    private static bool _inFirstChance;

    public App()
    {
        UnhandledException += (_, e) =>
        {
            Log($"UnhandledException: {e.Message}");
            if (e.Exception != null) Log(e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log(e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { Log(e.Exception); e.SetObserved(); };
        if (Environment.GetEnvironmentVariable("SIMPLESCAN_DIAG") == "1")
        {
            AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
            {
                if (_inFirstChance) return;
                _inFirstChance = true;
                try
                {
                    Log($"[FirstChance] {e.Exception.GetType().Name}: {e.Exception.Message}");
                }
                finally
                {
                    _inFirstChance = false;
                }
            };
        }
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
            Loc.SetLanguage(settings.Language);
            Log("Interface language: " + Loc.Language);
        }
        catch (Exception ex)
        {
            Log("The saved language could not be applied: " + ex.Message);
        }
    }

    private static readonly object LogLock = new();

    public static void Log(string message)
    {
        try
        {
            lock (LogLock)
            {
                Directory.CreateDirectory(LogFolder);
                File.AppendAllText(LogFile, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}\r\n");
            }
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
            // The informational version is what the build stamps (2.0.0); the assembly version is
            // four parts and would read as 2.0 when the build number is zero.
            string? informational = typeof(AppInfo).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

            if (!string.IsNullOrWhiteSpace(informational))
            {
                int cut = informational.IndexOfAny(new[] { '+', '-' });
                string core = cut >= 0 ? informational[..cut] : informational;
                if (!string.IsNullOrWhiteSpace(core)) return core;
            }

            var version = typeof(AppInfo).Assembly.GetName().Version;
            if (version == null) return "0.0.0";
            return $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}";
        }
    }

    public const string Name = "SimpleScan";
    public const string RepositoryUrl = "https://github.com/Star-Dust-0/SimpleScan";
    public const string ReleasesUrl = "https://github.com/Star-Dust-0/SimpleScan/releases";
    public const string UpstreamUrl = "https://github.com/jorjanion/SimpleScan";
    public const string RepositorySlug = "Star-Dust-0/SimpleScan";
}
