using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace TunnelMeter.App.Services;

/// <summary>Reads the position of the main taskbar. Nothing is injected into Explorer and nothing there is changed.</summary>
internal static class Taskbar
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    public sealed record Layout(Rect Bar, int TrayLeft, uint Dpi);

    /// <summary>Null when the strip should not show: no horizontal taskbar on screen, or a full-screen app is in front.</summary>
    public static Layout? Read()
    {
        var bar = FindWindow("Shell_TrayWnd", null);
        if (bar == 0 || !IsWindowVisible(bar) || !GetWindowRect(bar, out var area) || area.Height >= area.Width) return null;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(bar, 2), ref info)) return null;
        // An auto-hidden taskbar slides out of the monitor.
        var visible = Math.Min(area.Bottom, info.Monitor.Bottom) - Math.Max(area.Top, info.Monitor.Top);
        if (visible < area.Height * 3 / 4 || IsFullScreen(info.Monitor)) return null;
        var tray = FindWindowEx(bar, 0, "TrayNotifyWnd", null);
        var trayLeft = tray != 0 && GetWindowRect(tray, out var t) && t.Width > 0 ? t.Left : area.Right;
        return new Layout(area, trayLeft, GetDpiForWindow(bar));
    }

    public sealed record Buttons((int Left, int Right)? Weather, int? Start);

    /// <summary>Finds the weather and Start buttons. Slow, and Windows may rename it, so call it off the UI thread and expect nulls.</summary>
    public static Buttons FindButtons()
    {
        try
        {
            var bar = FindWindow("Shell_TrayWnd", null);
            if (bar == 0) return new(null, null);
            var root = AutomationElement.FromHandle(bar);
            return new(Edges(root, "WidgetsButton"), Edges(root, "StartButton")?.Left);
        }
        catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException or TimeoutException or ArgumentException) { return new(null, null); }
    }

    private static (int Left, int Right)? Edges(AutomationElement root, string id)
    {
        var button = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
        return button?.Current.BoundingRectangle is { IsEmpty: false } r ? ((int)r.Left, (int)r.Right) : null;
    }

    private static bool IsFullScreen(Rect monitor)
    {
        var front = GetForegroundWindow();
        if (front == 0 || !GetWindowRect(front, out var r)) return false;
        if (r.Left > monitor.Left || r.Top > monitor.Top || r.Right < monitor.Right || r.Bottom < monitor.Bottom) return false;
        var name = new StringBuilder(64);
        GetClassName(front, name, name.Capacity);
        // The desktop, Start, search and task view also span the monitor, but the taskbar stays in view.
        return name.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }

    [DllImport("user32.dll", EntryPoint = "FindWindowW", CharSet = CharSet.Unicode)] private static extern nint FindWindow(string name, string? title);
    [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode)] private static extern nint FindWindowEx(nint parent, nint after, string name, string? title);
    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint hwnd, StringBuilder name, int length);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
}
