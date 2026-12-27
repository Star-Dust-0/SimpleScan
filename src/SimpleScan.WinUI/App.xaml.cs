using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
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

    private delegate int VectoredExceptionHandlerDelegate(IntPtr exceptionInfo);
    private static VectoredExceptionHandlerDelegate? _vehDelegate;

    [DllImport("kernel32.dll")]
    private static extern IntPtr AddVectoredExceptionHandler(uint first, VectoredExceptionHandlerDelegate handler);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetModuleHandleExW(uint dwFlags, IntPtr lpModuleName, out IntPtr phModule);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetModuleFileNameW(IntPtr hModule, StringBuilder lpFilename, int nSize);

    [DllImport("combase.dll")]
    private static extern int GetRestrictedErrorInfo(out IntPtr ppRestrictedErrorInfo);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetErrorDetailsDelegate(IntPtr self, out IntPtr description, out int error, out IntPtr restrictedDescription, out IntPtr capabilitySid);

    private static string DescribeAddress(IntPtr addr)
    {
        if (addr == IntPtr.Zero) return "0x0";
        if (GetModuleHandleExW(0x00000004 | 0x00000002, addr, out IntPtr mod) && mod != IntPtr.Zero)
        {
            var sb = new StringBuilder(260);
            GetModuleFileNameW(mod, sb, sb.Capacity);
            string name = Path.GetFileName(sb.ToString());
            long offset = addr.ToInt64() - mod.ToInt64();
            return $"{name}+0x{offset:X}";
        }
        return $"0x{addr.ToInt64():X}";
    }

    private static int OnVectoredException(IntPtr exceptionPointers)
    {
        try
        {
            IntPtr rec = Marshal.ReadIntPtr(exceptionPointers, 0);
            uint code = (uint)Marshal.ReadInt32(rec, 0);
            if (code == 0x40080201 || code == 0x40080202)
            {
                uint nparams = (uint)Marshal.ReadInt32(rec, 24);
                int hr = nparams >= 1 ? (int)Marshal.ReadIntPtr(rec, 32) : 0;
                IntPtr msgPtr = code == 0x40080201
                    ? (nparams >= 3 ? Marshal.ReadIntPtr(rec, 48) : IntPtr.Zero)
                    : (nparams >= 4 ? Marshal.ReadIntPtr(rec, 56) : IntPtr.Zero);
                string msg = msgPtr != IntPtr.Zero ? (Marshal.PtrToStringUni(msgPtr) ?? "") : "";
                IntPtr exAddr = Marshal.ReadIntPtr(rec, 16);
                Log($"[VEH 0x{code:X8}] hr=0x{hr:X8} at={DescribeAddress(exAddr)} msg='{msg}'");
            }
            else if (code == 0xC000027B)
            {
                var sb = new StringBuilder("[VEH 0xC000027B] ");
                IntPtr arr = Marshal.ReadIntPtr(rec, 32);
                int count = (int)Marshal.ReadIntPtr(rec, 40);
                sb.Append($"stowedCount={count}");
                for (int i = 0; i < Math.Min(count, 4); i++)
                {
                    IntPtr info = Marshal.ReadIntPtr(arr, i * IntPtr.Size);
                    if (info == IntPtr.Zero) continue;
                    uint sig = (uint)Marshal.ReadInt32(info, 4);
                    int hr = Marshal.ReadInt32(info, 8);
                    int flags = Marshal.ReadInt32(info, 12);
                    int form = flags & 0x3;
                    sb.Append($" | #{i}: sig=0x{sig:X8} hr=0x{hr:X8} form={form}");
                    if (form == 2)
                    {
                        IntPtr txt = Marshal.ReadIntPtr(info, 16);
                        if (txt != IntPtr.Zero) sb.Append($" text='{Marshal.PtrToStringUni(txt)}'");
                    }
                    else if (form == 1)
                    {
                        IntPtr addr = Marshal.ReadIntPtr(info, 16);
                        int words = Marshal.ReadInt32(info, 28);
                        IntPtr stack = Marshal.ReadIntPtr(info, 32);
                        sb.Append($" addr={DescribeAddress(addr)} frames=");
                        for (int f = 0; f < Math.Min(words, 8); f++)
                        {
                            IntPtr frame = Marshal.ReadIntPtr(stack, f * IntPtr.Size);
                            if (f > 0) sb.Append(',');
                            sb.Append(DescribeAddress(frame));
                        }
                    }
                }

                if (GetRestrictedErrorInfo(out IntPtr rei) == 0 && rei != IntPtr.Zero)
                {
                    try
                    {
                        IntPtr vtbl = Marshal.ReadIntPtr(rei);
                        IntPtr fnPtr = Marshal.ReadIntPtr(vtbl, 3 * IntPtr.Size);
                        var getDetails = Marshal.GetDelegateForFunctionPointer<GetErrorDetailsDelegate>(fnPtr);
                        if (getDetails(rei, out IntPtr desc, out int err, out IntPtr rdesc, out IntPtr cap) == 0)
                        {
                            sb.Append($" | REI hr=0x{err:X8} desc='{(desc != IntPtr.Zero ? Marshal.PtrToStringBSTR(desc) : "")}' rdesc='{(rdesc != IntPtr.Zero ? Marshal.PtrToStringBSTR(rdesc) : "")}'");
                            if (desc != IntPtr.Zero) Marshal.FreeBSTR(desc);
                            if (rdesc != IntPtr.Zero) Marshal.FreeBSTR(rdesc);
                            if (cap != IntPtr.Zero) Marshal.FreeBSTR(cap);
                        }
                    }
                    finally
                    {
                        Marshal.Release(rei);
                    }
                }

                Log(sb.ToString());
            }
        }
        catch
        {
        }

        return 0;
    }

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
            _vehDelegate = OnVectoredException;
            AddVectoredExceptionHandler(1, _vehDelegate);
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
