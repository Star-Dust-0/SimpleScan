using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Printing;
using SimpleScan.Core.Models;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Printing;
using Windows.Storage;
using Windows.Storage.Streams;

namespace SimpleScan.WinUI.Services;

/// <summary>
/// The Windows shell pieces that only exist behind an HWND: the Share sheet, the print dialog and
/// the taskbar progress bar. An unpackaged app has no view to hang them on, so each one is fetched
/// for the window handle.
/// </summary>
internal static class NativeShell
{
    // ------------------------------------------------------------- activation

    [DllImport("combase.dll", PreserveSig = false)]
    private static extern void RoGetActivationFactory(IntPtr activatableClassId, ref Guid iid, out IntPtr factory);

    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern int WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)] string sourceString, int length, out IntPtr hstring);

    [DllImport("combase.dll", ExactSpelling = true)]
    private static extern int WindowsDeleteString(IntPtr hstring);

    /// <summary>
    /// The interop interface behind a Windows runtime class, fetched for its own interface id. A
    /// plain COM interface cannot be asked for through the WinRT activation helpers, so this goes
    /// through the runtime's own activation factory call.
    /// </summary>
    private static T GetInterop<T>(string className) where T : class
    {
        Guid iid = typeof(T).GUID;
        IntPtr factory = IntPtr.Zero;

        Marshal.ThrowExceptionForHR(WindowsCreateString(className, className.Length, out IntPtr hstring));
        try
        {
            RoGetActivationFactory(hstring, ref iid, out factory);
            return (T)Marshal.GetObjectForIUnknown(factory);
        }
        finally
        {
            WindowsDeleteString(hstring);
            if (factory != IntPtr.Zero) Marshal.Release(factory);
        }
    }

    // ---------------------------------------------------------------- share

    [ComImport]
    [Guid("3A3DCD6C-3EAB-43DC-BCDE-45671CE800C8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDataTransferManagerInterop
    {
        IntPtr GetForWindow([In] IntPtr appWindow, [In] ref Guid riid);
        void ShowShareUIForWindow(IntPtr appWindow);
    }

    private static readonly Guid DataTransferManagerIid =
        new(0xa5caee9b, 0x8708, 0x49d1, 0x8d, 0x36, 0x67, 0xd2, 0x5a, 0x8d, 0xa0, 0x0c);

    /// <summary>Opens the Windows Share sheet for a file. Returns false when the shell refuses.</summary>
    public static bool ShareFile(IntPtr hwnd, string filePath, string title)
    {
        try
        {
            if (!File.Exists(filePath)) return false;

            var interop = GetInterop<IDataTransferManagerInterop>("Windows.ApplicationModel.DataTransfer.DataTransferManager");

            Guid iid = DataTransferManagerIid;
            IntPtr managerPointer = interop.GetForWindow(hwnd, ref iid);
            var manager = WinRT.MarshalInterface<DataTransferManager>.FromAbi(managerPointer);

            manager.DataRequested += async (_, args) =>
            {
                try
                {
                    var file = await StorageFile.GetFileFromPathAsync(filePath);
                    args.Request.Data.Properties.Title = title;
                    args.Request.Data.SetStorageItems(new[] { file });
                }
                catch
                {
                    args.Request.FailWithDisplayText("The file could not be shared.");
                }
            };

            interop.ShowShareUIForWindow(hwnd);
            return true;
        }
        catch (Exception ex)
        {
            App.Log("Share failed: " + ex.Message);
            return false;
        }
    }

    // ---------------------------------------------------------------- print

    [ComImport]
    [Guid("c5435a42-8d73-4e43-a34f-2e42a88c3294")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPrintManagerInterop
    {
        void GetForWindow([In] IntPtr appWindow, [In] ref Guid riid, out IntPtr printManager);
        void ShowPrintUIForWindowAsync([In] IntPtr appWindow, [In] ref Guid riid, out IntPtr asyncOperation);
    }

    private static readonly Guid PrintManagerIid =
        new(0xb35a49c3, 0xd9f0, 0x4e3e, 0xa9, 0x8f, 0x6b, 0x5b, 0x8a, 0x2e, 0x5c, 0x2a);

    /// <summary>
    /// Prints the given pages through the Windows print dialog. The pages are drawn from the session
    /// files, so what is printed is what is on screen.
    /// </summary>
    public static bool PrintPages(IntPtr hwnd, IReadOnlyList<ScannedPage> pages, string jobName)
    {
        try
        {
            if (pages.Count == 0) return false;

            var interop = GetInterop<IPrintManagerInterop>("Windows.Graphics.Printing.PrintManager");

            Guid iid = PrintManagerIid;
            interop.GetForWindow(hwnd, ref iid, out IntPtr managerPointer);
            var printManager = WinRT.MarshalInterface<PrintManager>.FromAbi(managerPointer);

            var document = new PrintDocument();
            int previewPage = 1;

            document.Paginate += (_, args) =>
            {
                document.SetPreviewPageCount(pages.Count, PreviewPageCountType.Final);
            };

            document.GetPreviewPage += (_, args) =>
            {
                previewPage = Math.Clamp(args.PageNumber, 1, pages.Count);
                document.SetPreviewPage(args.PageNumber, BuildPage(pages[previewPage - 1]));
            };

            document.AddPages += (_, args) =>
            {
                foreach (var page in pages)
                {
                    args.AddPage(BuildPage(page));
                }

                args.AddPageComplete();
            };

            printManager.PrintTaskRequested += (_, args) =>
            {
                var task = args.Request.CreatePrintTask(jobName, source => source.SetSource(document));
                task.Completed += (_, _) => { };
            };

            interop.ShowPrintUIForWindowAsync(hwnd, ref iid, out _);
            return true;
        }
        catch (Exception ex)
        {
            App.Log("Print failed: " + ex.Message);
            return false;
        }
    }

    private static UIElement BuildPage(ScannedPage page)
    {
        var image = new Image
        {
            Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform,
            Source = LoadPageImage(page)
        };

        return new Grid { Children = { image } };
    }

    private static BitmapImage? LoadPageImage(ScannedPage page)
    {
        try
        {
            if (page.IsFileBacked)
            {
                var bitmap = new BitmapImage();
                bitmap.SetSource(FileRandomAccessStream.Open(page.ImageFilePath!, FileAccessMode.Read));
                return bitmap;
            }

            return null;
        }
        catch (Exception ex)
        {
            App.Log("Could not load a page for printing: " + ex.Message);
            return null;
        }
    }

    // ------------------------------------------------------------- taskbar

    internal enum TaskbarProgressState
    {
        NoProgress = 0,
        Indeterminate = 1,
        Normal = 2,
        Error = 4,
        Paused = 8
    }

    [ComImport]
    [Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ITaskbarList3
    {
        void HrInit();
        void AddTab(IntPtr hwnd);
        void DeleteTab(IntPtr hwnd);
        void ActivateTab(IntPtr hwnd);
        void SetActiveAlt(IntPtr hwnd);
        void MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);
        void SetProgressValue(IntPtr hwnd, ulong completed, ulong total);
        void SetProgressState(IntPtr hwnd, TaskbarProgressState state);
    }

    [ComImport]
    [Guid("56FDF344-FD6D-11d0-958A-006097C9A090")]
    internal class TaskbarListComObject
    {
    }
}

/// <summary>
/// The taskbar progress bar for the window. One instance lives as long as the window; a failed call
/// is ignored because a missing progress bar must never fail a scan.
/// </summary>
internal sealed class TaskbarProgress : IDisposable
{
    private NativeShell.ITaskbarList3? _taskbar;
    private readonly IntPtr _hwnd;

    public TaskbarProgress(IntPtr hwnd)
    {
        _hwnd = hwnd;
        try
        {
            _taskbar = (NativeShell.ITaskbarList3)new NativeShell.TaskbarListComObject();
            _taskbar.HrInit();
        }
        catch (Exception ex)
        {
            App.Log("Taskbar progress is not available: " + ex.Message);
            _taskbar = null;
        }
    }

    public void SetIndeterminate()
    {
        try { _taskbar?.SetProgressState(_hwnd, NativeShell.TaskbarProgressState.Indeterminate); } catch { }
    }

    public void SetValue(double completed, double total)
    {
        try
        {
            if (_taskbar == null || total <= 0) return;
            _taskbar.SetProgressState(_hwnd, NativeShell.TaskbarProgressState.Normal);
            _taskbar.SetProgressValue(_hwnd, (ulong)Math.Round(completed), (ulong)Math.Round(total));
        }
        catch { }
    }

    public void Clear()
    {
        try { _taskbar?.SetProgressState(_hwnd, NativeShell.TaskbarProgressState.NoProgress); } catch { }
    }

    public void Dispose() => Clear();
}
