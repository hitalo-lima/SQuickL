using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QuickSql.App.Interop;

/// <summary>
/// Minimal Win32 interop for global hotkeys, borderless drag/resize,
/// dark scrollbars, and flicker-free RichTextBox coloring.
/// </summary>
internal static class Win32Native
{
    public const int WM_HOTKEY = 0x0312;
    public const int WM_SETREDRAW = 0x000B;
    public const int WM_NCHITTEST = 0x0084;
    public const int WM_NCLBUTTONDOWN = 0x00A1;
    public const int WM_USER = 0x0400;
    public const int EM_GETSCROLLPOS = WM_USER + 221;
    public const int EM_SETSCROLLPOS = WM_USER + 222;
    public const int EM_GETEVENTMASK = WM_USER + 59;
    public const int EM_SETEVENTMASK = WM_USER + 69;

    public const int HTCAPTION = 2;
    public const int HTLEFT = 10;
    public const int HTRIGHT = 11;
    public const int HTTOP = 12;
    public const int HTTOPLEFT = 13;
    public const int HTTOPRIGHT = 14;
    public const int HTBOTTOM = 15;
    public const int HTBOTTOMLEFT = 16;
    public const int HTBOTTOMRIGHT = 17;

    public const uint MOD_NOREPEAT = 0x4000;

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ReleaseCapture();

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref POINT lParam);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string? pszSubIdList);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);

    public static void TrimWorkingSet()
    {
        try
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false);
            using var proc = System.Diagnostics.Process.GetCurrentProcess();
            SetProcessWorkingSetSize(proc.Handle, (IntPtr)(-1), (IntPtr)(-1));
        }
        catch
        {
            // Best-effort memory trim
        }
    }

    public static void ApplyDarkScrollbars(Control control)
    {
        if (control.IsHandleCreated)
        {
            SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
        }
        else
        {
            control.HandleCreated += (_, _) => SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
        }

        foreach (Control child in control.Controls)
        {
            if (child is ScrollBar)
            {
                ApplyDarkScrollbars(child);
            }
        }
    }

    public static void BeginDragWindow(IntPtr formHandle)
    {
        ReleaseCapture();
        SendMessage(formHandle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
    }

    public static int HitTestResizeBorder(Form form, Point screenPoint, int borderSize = 6)
    {
        Point pt = form.PointToClient(screenPoint);
        int w = form.ClientSize.Width;
        int h = form.ClientSize.Height;

        bool left = pt.X <= borderSize;
        bool right = pt.X >= w - borderSize;
        bool top = pt.Y <= borderSize;
        bool bottom = pt.Y >= h - borderSize;

        if (top && left) return HTTOPLEFT;
        if (top && right) return HTTOPRIGHT;
        if (bottom && left) return HTBOTTOMLEFT;
        if (bottom && right) return HTBOTTOMRIGHT;
        if (left) return HTLEFT;
        if (right) return HTRIGHT;
        if (top) return HTTOP;
        if (bottom) return HTBOTTOM;
        return 0;
    }

    public static Point GetScrollPos(IntPtr handle)
    {
        var pt = new POINT();
        SendMessage(handle, EM_GETSCROLLPOS, IntPtr.Zero, ref pt);
        return new Point(pt.X, pt.Y);
    }

    public static void SetScrollPos(IntPtr handle, Point point)
    {
        var pt = new POINT { X = point.X, Y = point.Y };
        SendMessage(handle, EM_SETSCROLLPOS, IntPtr.Zero, ref pt);
    }
}
