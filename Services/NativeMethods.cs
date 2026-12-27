using System.Drawing;
using System.Runtime.InteropServices;

namespace FanyiHelper;

public static class NativeMethods
{
    public const int SWP_NOSIZE = 0x0001;
    public const int SWP_NOZORDER = 0x0004;
    public const int SWP_NOACTIVATE = 0x0010;
    public const int SWP_SHOWWINDOW = 0x0040;
    public static readonly IntPtr HWND_TOPMOST = new(-1);

    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_NOACTIVATE = 0x08000000;
    public const int WM_MOUSEACTIVATE = 0x0021;
    public const int MA_NOACTIVATE = 3;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    public static extern IntPtr WindowFromPoint(POINT pt);

    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    public static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern uint GetDpiForSystem();

    public static uint GetForegroundProcessId()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return 0;
        GetWindowThreadProcessId(hwnd, out uint pid);
        return pid;
    }

    public static uint GetProcessIdAtPoint(Point pt)
    {
        var hwnd = WindowFromPoint(new POINT { X = pt.X, Y = pt.Y });
        if (hwnd == IntPtr.Zero) return 0;
        GetWindowThreadProcessId(hwnd, out uint pid);
        return pid;
    }

    public static Point GetCursorPosition()
    {
        if (GetCursorPos(out var p)) return new Point(p.X, p.Y);
        return Point.Empty;
    }

    public static Rectangle GetWindowPixelRect(IntPtr hwnd)
    {
        if (GetWindowRect(hwnd, out var r))
        {
            return new Rectangle(r.Left, r.Top, Math.Max(0, r.Right - r.Left), Math.Max(0, r.Bottom - r.Top));
        }
        return Rectangle.Empty;
    }
}

public static class WindowPlacement
{
    /// <summary>把窗口放在锚点（屏幕物理像素矩形）正下方；下方不够则放上方，并夹在工作区内。返回是否放在了上方。</summary>
    public static bool PositionBelowOrAbove(System.Windows.Window window, Rectangle anchorPx)
    {
        window.UpdateLayout();
        var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return false;

        var rect = NativeMethods.GetWindowPixelRect(hwnd);
        int w = rect.Width, h = rect.Height;
        if (w <= 0 || h <= 0) return false;

        int anchorCenterX = anchorPx.Left + anchorPx.Width / 2;
        int anchorCenterY = anchorPx.Top + anchorPx.Height / 2;
        var screen = System.Windows.Forms.Screen.FromPoint(new Point(anchorCenterX, anchorCenterY));
        var work = screen.WorkingArea;

        int x = anchorPx.Left;
        if (x + w > work.Right - 4) x = work.Right - w - 4;
        if (x < work.Left + 4) x = work.Left + 4;

        bool above = false;
        int y = anchorPx.Bottom + 6;
        if (y + h > work.Bottom - 4)
        {
            y = anchorPx.Top - h - 6;
            above = true;
            if (y < work.Top + 4) y = work.Top + 4;
        }

        NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, x, y, 0, 0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
        return above;
    }

    public static bool PositionNearPoint(System.Windows.Window window, Point cursorPx)
    {
        var anchor = new Rectangle(cursorPx.X - 24, cursorPx.Y, 60, 1);
        return PositionBelowOrAbove(window, anchor);
    }

    public static bool IsPointInsideWindow(System.Windows.Window window, Point screenPx)
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return false;
        var r = NativeMethods.GetWindowPixelRect(hwnd);
        return r.Width > 0 && r.Height > 0 && r.Contains(screenPx);
    }
}