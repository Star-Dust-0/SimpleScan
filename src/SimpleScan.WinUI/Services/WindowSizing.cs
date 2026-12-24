using System.Runtime.InteropServices;

namespace SimpleScan.WinUI.Services;

/// <summary>
/// Gives the window a minimum size. The overlapped presenter in the Windows App SDK version this app
/// targets has no minimum-size property, so WM_GETMINMAXINFO is answered from a subclass procedure.
/// Sizes are in DIPs and scaled to the window's DPI, so the minimum means the same thing on a
/// scaled display as it does at 100%.
/// </summary>
internal static class WindowSizing
{
    private const int WM_GETMINMAXINFO = 0x0024;

    // MINMAXINFO is ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize, so the
    // minimum track size sits after three POINTs of two ints each.
    private const int MinTrackSizeOffset = 24;

    private delegate IntPtr SubclassProc(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam,
        UIntPtr id, IntPtr refData);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc callback, UIntPtr id, IntPtr refData);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    // Held in a static field: the window procedure calls back into this delegate for the window's
    // whole life, so it must not be collected.
    private static SubclassProc? _callback;
    private static int _minWidth;
    private static int _minHeight;

    public static void SetMinimumSize(IntPtr hwnd, int width, int height)
    {
        if (hwnd == IntPtr.Zero || width <= 0 || height <= 0) return;

        _minWidth = width;
        _minHeight = height;
        if (_callback != null) return;

        _callback = OnMessage;
        SetWindowSubclass(hwnd, _callback, UIntPtr.Zero, IntPtr.Zero);
    }

    private static IntPtr OnMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam,
        UIntPtr id, IntPtr refData)
    {
        // Windows fills the structure first, so the minimum is written after the default answer.
        IntPtr result = DefSubclassProc(hWnd, message, wParam, lParam);

        if (message == WM_GETMINMAXINFO && _minWidth > 0 && lParam != IntPtr.Zero)
        {
            double scale = GetDpiForWindow(hWnd) / 96.0;
            if (scale <= 0) scale = 1.0;

            Marshal.WriteInt32(lParam, MinTrackSizeOffset, (int)Math.Round(_minWidth * scale));
            Marshal.WriteInt32(lParam, MinTrackSizeOffset + 4, (int)Math.Round(_minHeight * scale));
        }

        return result;
    }
}
