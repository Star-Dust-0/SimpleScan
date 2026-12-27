using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using SimpleScan.Core.Models;
using SimpleScan.Core.Processing;
using Windows.Graphics.Imaging;

namespace SimpleScan.WinUI.Services;

/// <summary>One page ready for the printer: 32-bit BGRA pixels, top-down, at a printable size.</summary>
public sealed record PrintablePage(byte[] Pixels, int Width, int Height);

/// <summary>What happened when the print dialog was asked to print.</summary>
public sealed record PrintOutcome(bool Printed, bool Cancelled, string? Error)
{
    public static PrintOutcome Sent { get; } = new(true, false, null);
    public static PrintOutcome Abandoned { get; } = new(false, true, null);
    public static PrintOutcome Failed(string error) => new(false, false, error);
}

/// <summary>
/// A printer chosen in the dialog, with the device context the pages are drawn on. Owns the GDI
/// handles it was created with, and may be disposed twice: the render step disposes it, and so does
/// the page if it never gets that far.
/// </summary>
public sealed class PrintSession : IDisposable
{
    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalFree(IntPtr hMem);

    private IntPtr _hdc;
    private IntPtr _devMode;
    private IntPtr _devNames;

    internal PrintSession(IntPtr hdc, IntPtr devMode, IntPtr devNames)
    {
        _hdc = hdc;
        _devMode = devMode;
        _devNames = devNames;
    }

    /// <summary>The printer's device context. Valid until the session is disposed.</summary>
    public IntPtr DeviceContext => _hdc;

    public void Dispose()
    {
        if (_hdc != IntPtr.Zero)
        {
            try { DeleteDC(_hdc); } catch { /* the printer may already be gone */ }
            _hdc = IntPtr.Zero;
        }

        if (_devMode != IntPtr.Zero)
        {
            try { GlobalFree(_devMode); } catch { }
            _devMode = IntPtr.Zero;
        }

        if (_devNames != IntPtr.Zero)
        {
            try { GlobalFree(_devNames); } catch { }
            _devNames = IntPtr.Zero;
        }
    }
}

/// <summary>The dialog's answer: a session to print with, a cancel, or the reason it did not open.</summary>
public sealed record PrintDialogOutcome(bool Cancelled, PrintSession? Session, string? Error)
{
    public static PrintDialogOutcome Abandoned { get; } = new(true, null, null);
    public static PrintDialogOutcome Ready(PrintSession session) => new(false, session, null);
    public static PrintDialogOutcome Failed(string error) => new(false, null, error);
}

/// <summary>
/// Real printing through the Windows print dialog and GDI. A WinUI window that is not packaged has
/// no print document source to give the print manager, so the pages are drawn straight onto the
/// printer's device context: the dialog picks the printer, the copies and the orientation, and each
/// page is sent in order.
/// </summary>
public static class PrinterService
{
    private const int PD_NOSELECTION = 0x00000004;
    private const int PD_NOPAGENUMS = 0x00000008;
    private const int PD_RETURNDC = 0x00000100;
    private const int PD_USEDEVMODECOPIESANDCOLLATE = 0x00040000;
    private const int PD_RESULT_CANCEL = 0x00000002;

    private const int HORZRES = 8;
    private const int VERTRES = 10;

    private const uint DIB_RGB_COLORS = 0;
    private const uint SRCCOPY = 0x00CC0020;

    /// <summary>The longest side a page is decoded at before it goes to the printer.</summary>
    private const int MaxPrintPixels = 3500;

    [StructLayout(LayoutKind.Sequential)]
    private struct PRINTDLGW
    {
        public int lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hDevMode;
        public IntPtr hDevNames;
        public IntPtr hDC;
        public int Flags;
        public short nFromPage;
        public short nToPage;
        public short nMinPage;
        public short nMaxPage;
        public short nCopies;
        public IntPtr hInstance;
        public IntPtr lCustData;
        public IntPtr lpfnPrintHook;
        public IntPtr lpfnSetupHook;
        public IntPtr lpPrintTemplateName;
        public IntPtr lpSetupTemplateName;
        public IntPtr hPrintTemplate;
        public IntPtr hSetupTemplate;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DOCINFOW
    {
        public int cbSize;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpszDocName;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpszOutput;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpszDatatype;
        public int fwType;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize;
        public int biWidth;
        public int biHeight;
        public short biPlanes;
        public short biBitCount;
        public int biCompression;
        public int biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public int biClrUsed;
        public int biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
        public int bmiColors;
    }

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PrintDlgW(ref PRINTDLGW printDlg);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int StartDocW(IntPtr hdc, ref DOCINFOW docInfo);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int StartPage(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int EndPage(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int EndDoc(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int AbortDoc(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int GetDeviceCaps(IntPtr hdc, int index);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int SetStretchBltMode(IntPtr hdc, int mode);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetBrushOrgEx(IntPtr hdc, int x, int y, IntPtr previous);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int StretchDIBits(
        IntPtr hdc, int xDest, int yDest, int destWidth, int destHeight,
        int xSrc, int ySrc, int srcWidth, int srcHeight,
        byte[] bits, ref BITMAPINFO bitmapInfo, uint usage, uint rop);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalFree(IntPtr hMem);

    private const int HALFTONE = 4;

    /// <summary>
    /// Decodes the pages once, upright and at a print-friendly size, so the drawing itself can stay
    /// a simple loop over the printer's device context.
    /// </summary>
    public static async Task<List<PrintablePage>> LoadPagesAsync(
        IReadOnlyList<ScannedPage> pages, CancellationToken ct = default)
    {
        var printable = new List<PrintablePage>();

        foreach (var page in pages)
        {
            ct.ThrowIfCancellationRequested();

            byte[]? bytes = page.IsFileBacked ? null : await page.ReadImageBytesAsync(ct);
            using var stream = await ImageProcessingHelper.OpenReadAsync(bytes, page.ImageFilePath);

            var decoder = await BitmapDecoder.CreateAsync(stream);
            double longest = Math.Max(decoder.PixelWidth, decoder.PixelHeight);
            double scale = longest > MaxPrintPixels ? MaxPrintPixels / longest : 1.0;

            var transform = new BitmapTransform
            {
                ScaledWidth = (uint)Math.Max(1, Math.Round(decoder.PixelWidth * scale)),
                ScaledHeight = (uint)Math.Max(1, Math.Round(decoder.PixelHeight * scale)),
                Rotation = page.RotationDegrees switch
                {
                    90 => BitmapRotation.Clockwise90Degrees,
                    180 => BitmapRotation.Clockwise180Degrees,
                    270 => BitmapRotation.Clockwise270Degrees,
                    _ => BitmapRotation.None
                }
            };

            using var bitmap = await decoder.GetSoftwareBitmapAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Ignore,
                transform,
                ExifOrientationMode.IgnoreExifOrientation,
                ColorManagementMode.ColorManageToSRgb);

            byte[] pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
            bitmap.CopyToBuffer(pixels.AsBuffer());

            printable.Add(new PrintablePage(pixels, bitmap.PixelWidth, bitmap.PixelHeight));
        }

        return printable;
    }

    /// <summary>
    /// Shows the Windows print dialog and returns the printer it chose. Runs on the UI thread: the
    /// dialog is a window, and it belongs to the window that owns it.
    /// </summary>
    public static PrintDialogOutcome ShowPrintDialog(IntPtr owner, int pageCount)
    {
        if (pageCount <= 0) return PrintDialogOutcome.Failed("There are no pages to print.");

        var dialog = new PRINTDLGW
        {
            lStructSize = Marshal.SizeOf<PRINTDLGW>(),
            hwndOwner = owner,
            Flags = PD_RETURNDC | PD_USEDEVMODECOPIESANDCOLLATE | PD_NOSELECTION | PD_NOPAGENUMS,
            nMinPage = 1,
            nMaxPage = (short)Math.Min(pageCount, short.MaxValue),
            nFromPage = 1,
            nToPage = (short)Math.Min(pageCount, short.MaxValue),
            nCopies = 1
        };

        bool accepted;
        try
        {
            accepted = PrintDlgW(ref dialog);
        }
        catch (Exception ex)
        {
            return PrintDialogOutcome.Failed("The print dialog could not be shown: " + ex.Message);
        }

        if (!accepted)
        {
            int error = Marshal.GetLastWin32Error();
            return error == 0
                ? PrintDialogOutcome.Abandoned
                : PrintDialogOutcome.Failed($"The print dialog failed (error {error}).");
        }

        if ((dialog.Flags & PD_RESULT_CANCEL) != 0)
        {
            FreeDialogHandles(ref dialog);
            return PrintDialogOutcome.Abandoned;
        }

        IntPtr hdc = dialog.hDC;
        if (hdc == IntPtr.Zero)
        {
            FreeDialogHandles(ref dialog);
            return PrintDialogOutcome.Failed("Windows did not return a printer to draw on.");
        }

        return PrintDialogOutcome.Ready(new PrintSession(hdc, dialog.hDevMode, dialog.hDevNames));
    }

    /// <summary>
    /// Draws the pages on the printer's device context and sends them in order. Runs off the UI
    /// thread, because a long document used to freeze the window while every page was drawn; the
    /// session is disposed here, whatever happens.
    /// </summary>
    public static PrintOutcome RenderPages(PrintSession session, IReadOnlyList<PrintablePage> pages, string jobName)
    {
        if (session == null) return PrintOutcome.Failed("No printer was chosen.");
        if (pages.Count == 0)
        {
            session.Dispose();
            return PrintOutcome.Failed("There are no pages to print.");
        }

        IntPtr hdc = session.DeviceContext;
        try
        {
            var docInfo = new DOCINFOW
            {
                cbSize = Marshal.SizeOf<DOCINFOW>(),
                lpszDocName = jobName,
                lpszOutput = null,
                lpszDatatype = null,
                fwType = 0
            };

            if (StartDocW(hdc, ref docInfo) <= 0)
            {
                return PrintOutcome.Failed($"The printer did not accept the job (error {Marshal.GetLastWin32Error()}).");
            }

            int pageWidth = Math.Max(1, GetDeviceCaps(hdc, HORZRES));
            int pageHeight = Math.Max(1, GetDeviceCaps(hdc, VERTRES));

            try
            {
                foreach (var page in pages)
                {
                    if (StartPage(hdc) <= 0)
                    {
                        return PrintOutcome.Failed($"The printer refused a page (error {Marshal.GetLastWin32Error()}).");
                    }

                    SetStretchBltMode(hdc, HALFTONE);
                    SetBrushOrgEx(hdc, 0, 0, IntPtr.Zero);

                    var (drawWidth, drawHeight, offsetX, offsetY) = FitInside(page.Width, page.Height, pageWidth, pageHeight);

                    var bitmapInfo = new BITMAPINFO
                    {
                        bmiHeader = new BITMAPINFOHEADER
                        {
                            biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
                            biWidth = page.Width,
                            // A negative height means the rows are already top-down.
                            biHeight = -page.Height,
                            biPlanes = 1,
                            biBitCount = 32,
                            biCompression = 0,
                            biSizeImage = page.Pixels.Length,
                            biXPelsPerMeter = 0,
                            biYPelsPerMeter = 0,
                            biClrUsed = 0,
                            biClrImportant = 0
                        },
                        bmiColors = 0
                    };

                    int copied = StretchDIBits(
                        hdc, offsetX, offsetY, drawWidth, drawHeight,
                        0, 0, page.Width, page.Height,
                        page.Pixels, ref bitmapInfo, DIB_RGB_COLORS, SRCCOPY);

                    if (copied <= 0)
                    {
                        AbortDoc(hdc);
                        return PrintOutcome.Failed($"A page could not be drawn for printing (error {Marshal.GetLastWin32Error()}).");
                    }

                    if (EndPage(hdc) <= 0)
                    {
                        AbortDoc(hdc);
                        return PrintOutcome.Failed($"A page could not be finished (error {Marshal.GetLastWin32Error()}).");
                    }
                }
            }
            catch (Exception ex)
            {
                AbortDoc(hdc);
                return PrintOutcome.Failed("Printing stopped: " + ex.Message);
            }

            if (EndDoc(hdc) <= 0)
            {
                return PrintOutcome.Failed($"The job could not be completed (error {Marshal.GetLastWin32Error()}).");
            }

            return PrintOutcome.Sent;
        }
        finally
        {
            session.Dispose();
        }
    }

    /// <summary>The page fitted inside the printable area, keeping its shape and centred.</summary>
    private static (int Width, int Height, int X, int Y) FitInside(int imageWidth, int imageHeight, int pageWidth, int pageHeight)
    {
        double scale = Math.Min((double)pageWidth / imageWidth, (double)pageHeight / imageHeight);
        int width = Math.Max(1, (int)Math.Round(imageWidth * scale));
        int height = Math.Max(1, (int)Math.Round(imageHeight * scale));
        return (width, height, Math.Max(0, (pageWidth - width) / 2), Math.Max(0, (pageHeight - height) / 2));
    }

    private static void FreeDialogHandles(ref PRINTDLGW dialog)
    {
        try
        {
            if (dialog.hDevMode != IntPtr.Zero) GlobalFree(dialog.hDevMode);
            if (dialog.hDevNames != IntPtr.Zero) GlobalFree(dialog.hDevNames);
        }
        catch
        {
            // The dialog's own memory is released by the system on exit as well.
        }
    }
}
