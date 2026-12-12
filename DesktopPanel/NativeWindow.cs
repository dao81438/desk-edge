using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace DesktopPanel;

internal static class NativeWindow
{
    public const int HotKeyMessage = 0x0312;
    public const int EnableChange = 0x000A;
    public const int MouseActivate = 0x0021;
    public const int NoActivate = 3;
    public const int DisplayChange = 0x007E;
    public const int SettingChange = 0x001A;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Bounds, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Device;
    }

    internal sealed record Screen(nint Handle, string Device, Rect Work, bool Primary, double Scale);

    public static IReadOnlyList<Screen> Screens()
    {
        var screens = new List<Screen>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>(), Device = "" };
            if (GetMonitorInfo(monitor, ref info))
            {
                double scale = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1.0;
                screens.Add(new Screen(monitor, info.Device, info.Work, (info.Flags & 1) != 0, scale));
            }
            return true;
        }, 0);
        return screens;
    }

    public static Screen? FindScreen(string device)
    {
        var screens = Screens();
        return screens.FirstOrDefault(screen => screen.Device == device) ??
            screens.FirstOrDefault(screen => screen.Primary) ?? screens.FirstOrDefault();
    }

    public static Screen? ScreenAt(Point point)
    {
        var screen = MonitorFromPoint(point, 2);
        return Screens().FirstOrDefault(item => item.Handle == screen);
    }

    public static Point Cursor()
    {
        GetCursorPos(out var point);
        return point;
    }

    public static bool RegisterHotKey(nint hwnd, int id, PanelHotKey hotKey) =>
        RegisterHotKey(hwnd, id, (uint)hotKey.Modifiers | 0x4000u, hotKey.Key);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnregisterHotKey(nint hwnd, int id);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindowEnabled(nint hwnd);

    public static bool LeftButtonDown() => (GetAsyncKeyState(GetSystemMetrics(23) != 0 ? 2 : 1) & 0x8000) != 0;

    public static Rect Bounds(nint hwnd)
    {
        GetWindowRect(hwnd, out var bounds);
        return bounds;
    }

    public static void Configure(nint hwnd, bool noActivate)
    {
        const int exStyle = -20;
        long style = GetWindowLongPtr(hwnd, exStyle).ToInt64();
        style = (style & ~0x40000L) | 0x80L; // WS_EX_APPWINDOW, WS_EX_TOOLWINDOW
        if (noActivate)
            style |= 0x08000000L; // WS_EX_NOACTIVATE
        SetWindowLongPtr(hwnd, exStyle, (nint)style);
        SetWindowPos(hwnd, 0, 0, 0, 0, 0, 0x37); // Frame change, no move/size/z-order/activation
    }

    public static void SetClickThrough(nint hwnd, bool enabled)
    {
        if (hwnd == 0)
            return;
        const int extendedStyle = -20;
        const long transparent = 0x20; // A layered window with WS_EX_TRANSPARENT passes mouse input through.
        long style = GetWindowLongPtr(hwnd, extendedStyle).ToInt64();
        long updated = enabled ? style | transparent : style & ~transparent;
        if (style == updated)
            return;
        SetWindowLongPtr(hwnd, extendedStyle, (nint)updated);
        SetWindowPos(hwnd, 0, 0, 0, 0, 0, 0x37);
    }

    public static void Move(nint hwnd, int x, int y) =>
        SetWindowPos(hwnd, 0, x, y, 0, 0, 0x215); // No size/z-order/activation/owner reordering

    public static void Raise(nint hwnd, bool pinned)
    {
        if (pinned)
        {
            SetWindowPos(hwnd, -1, 0, 0, 0, 0, 0x213);
            return;
        }
        SetWindowPos(hwnd, 0, 0, 0, 0, 0, 0x213);
    }

    private delegate bool EnumMonitor(nint monitor, nint dc, nint rect, nint parameter);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc, nint clip, EnumMonitor callback, nint parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(Point point, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
}

internal static class Positioning
{
    public static bool RevealHandle(Edge edge, NativeWindow.Rect frame, NativeWindow.Point pointer,
        int thickness, bool revealed)
    {
        if (pointer.X < frame.Left || pointer.X >= frame.Right || pointer.Y < frame.Top || pointer.Y >= frame.Bottom)
            return false;
        return revealed || edge switch
        {
            Edge.Left => pointer.X - frame.Left < thickness,
            Edge.Top => pointer.Y - frame.Top < thickness,
            Edge.Bottom => frame.Bottom - pointer.Y <= thickness,
            _ => frame.Right - pointer.X <= thickness,
        };
    }

    public static (int X, int Y) Locate(Placement state, NativeWindow.Rect work, int width, int height)
    {
        int freeX = Math.Max(0, work.Width - width);
        int freeY = Math.Max(0, work.Height - height);
        int x = work.Left + (int)Math.Round(state.X * freeX);
        int y = work.Top + (int)Math.Round(state.Y * freeY);
        return state.Edge switch
        {
            Edge.Left => (work.Left, y),
            Edge.Right => (work.Left + freeX, y),
            Edge.Top => (x, work.Top),
            Edge.Bottom => (x, work.Top + freeY),
            _ => (x, y),
        };
    }

    public static Placement Capture(NativeWindow.Screen screen, NativeWindow.Rect frame, bool snap, bool force)
    {
        var work = screen.Work;
        int freeX = Math.Max(1, work.Width - frame.Width);
        int freeY = Math.Max(1, work.Height - frame.Height);
        double x = Math.Clamp((frame.Left - work.Left) / (double)freeX, 0, 1);
        double y = Math.Clamp((frame.Top - work.Top) / (double)freeY, 0, 1);
        var nearest = new[]
        {
            (Edge.Left, Math.Max(0, frame.Left - work.Left)),
            (Edge.Right, Math.Max(0, work.Right - frame.Right)),
            (Edge.Top, Math.Max(0, frame.Top - work.Top)),
            (Edge.Bottom, Math.Max(0, work.Bottom - frame.Bottom)),
        }.MinBy(item => item.Item2);
        var edge = force || (snap && nearest.Item2 <= 24 * screen.Scale) ? nearest.Item1 : Edge.Floating;
        return new Placement(screen.Device, edge, x, y);
    }
}
