using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace MarllersShakeNLaunch;

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Point(int X, int Y);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Rect(int Left, int Top, int Right, int Bottom)
    {
        public int Width => Right - Left;
        public int Height => Bottom - Top;
        public bool Contains(Point point) =>
            point.X >= Left && point.X < Right && point.Y >= Top && point.Y < Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        internal int Size;
        internal Rect Bounds;
        internal Rect Work;
        internal uint Flags;
    }

    internal readonly record struct Monitor(nint Handle, Rect Bounds, Rect Work, bool Primary)
    {
        public double Scale => GetDpiForMonitor(Handle, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(Point point, uint flags);
    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);
    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    internal static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")]
    private static extern bool IsZoomed(nint hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hwnd, StringBuilder className, int max);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(nint hwnd, int index, int style);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint hwnd, uint attribute, out Rect value, int size);
    [DllImport("user32.dll")]
    internal static extern bool DestroyIcon(nint icon);

    internal static bool MouseDown =>
        GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 || GetAsyncKeyState(4) < 0 ||
        GetAsyncKeyState(5) < 0 || GetAsyncKeyState(6) < 0;

    internal static Monitor At(Point point, bool primary = false) =>
        GetMonitor(MonitorFromPoint(primary ? default : point, primary ? 1u : 2u));

    private static Monitor GetMonitor(nint handle)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(handle, ref info))
        {
            var fallback = new Rect(0, 0, (int)SystemParameters.PrimaryScreenWidth,
                (int)SystemParameters.PrimaryScreenHeight);
            return new Monitor(handle, fallback, fallback, true);
        }
        return new Monitor(handle, info.Bounds, info.Work, (info.Flags & 1) != 0);
    }

    internal static Rect PanelRect(Monitor monitor, double scale, double width, double height)
    {
        int w = Math.Min((int)Math.Round(width * scale), monitor.Bounds.Width);
        int h = Math.Min((int)Math.Round(height * scale), monitor.Bounds.Height);
        int left = Math.Clamp(monitor.Bounds.Left + (monitor.Bounds.Width - w) / 2,
            monitor.Bounds.Left, monitor.Bounds.Right - w);
        return new Rect(left, monitor.Bounds.Top, left + w, monitor.Bounds.Top + h);
    }

    internal static bool ForegroundIsFullscreen()
    {
        nint window = GetForegroundWindow();
        if (window == 0 || !IsWindowVisible(window) || IsIconic(window))
            return false;

        var name = new StringBuilder(128);
        GetClassName(window, name, name.Capacity);
        if (name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
            return false;

        const int caption = 0x00C00000;
        bool framed = (GetWindowLong(window, -16) & caption) == caption;
        if (IsZoomed(window) && framed)
            return false;

        nint handle = MonitorFromWindow(window, 2);
        if (handle == 0)
            return false;
        Rect rect = default;
        bool visualBounds = framed && DwmGetWindowAttribute(window, 9, out rect, Marshal.SizeOf<Rect>()) == 0;
        if (!visualBounds && !GetWindowRect(window, out rect))
            return false;

        return CoversMonitor(rect, GetMonitor(handle).Bounds);
    }

    internal static bool CoversMonitor(Rect window, Rect monitor) =>
        window.Left <= monitor.Left + 2 && window.Top <= monitor.Top + 2 &&
        window.Right >= monitor.Right - 2 && window.Bottom >= monitor.Bottom - 2;

    internal static void Interactive(Window window,bool enabled)
    {
        var h=new WindowInteropHelper(window).Handle;
        if(h==0)return;
        int style=GetWindowLong(h,-20);
        SetWindowLong(h,-20,enabled ? style & ~0x08000000 : style | 0x08000000);
        var source=HwndSource.FromHwnd(h);
        source.RemoveHook(MouseActivate);
        if(!enabled)source.AddHook(MouseActivate);
    }
    internal static void Transparent(Window window)
    {
        PreventActivation(window);
        var h=new WindowInteropHelper(window).Handle;
        SetWindowLong(h,-20,GetWindowLong(h,-20)|0x20);
    }
    internal static void PreventActivation(Window window)
    {
        nint hwnd = new WindowInteropHelper(window).Handle;
        const int exStyle = -20;
        const int noActivate = 0x08000000;
        const int toolWindow = 0x80;
        const int appWindow = 0x40000;
        int style = GetWindowLong(hwnd, exStyle);
        SetWindowLong(hwnd, exStyle, (style | noActivate | toolWindow) & ~appWindow);
        HwndSource.FromHwnd(hwnd).AddHook(MouseActivate);
    }

    private static nint MouseActivate(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != 0x21)
            return 0;
        handled = true;
        return 3; // MA_NOACTIVATE lets the underlying control receive the click.
    }

    internal static void PutWindow(nint hwnd, Rect rect) =>
        SetWindowPos(hwnd, 0, rect.Left, rect.Top, rect.Width, rect.Height, 0x0010 | 0x0004);
}
