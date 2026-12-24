using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace TunnelMeter.App.Services;

/// <summary>Windows 11 acrylic backdrop for WPF windows.</summary>
internal static class Glass
{
    private const int WM_NCACTIVATE = 0x0086;
    private const int BackdropType = 38, CornerPreference = 33, Acrylic = 3, Round = 2;

    /// <param name="alwaysActive">Keep the blur when the window loses focus. Windows normally replaces it with a flat colour.</param>
    public static void Apply(Window window, bool alwaysActive)
    {
        window.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(window).Handle;
            Set(handle, CornerPreference, Round);
            Set(handle, BackdropType, Acrylic);
            if (alwaysActive) HwndSource.FromHwnd(handle)!.AddHook(StayActive);
        };
        // The Fluent theme sets its own backdrop while loading and when the theme changes.
        window.Loaded += (_, _) =>
        {
            var handle = new WindowInteropHelper(window).Handle;
            Set(handle, BackdropType, Acrylic);
            // A window shown without focus was never marked active, so Windows would not start the blur.
            if (alwaysActive) DefWindowProc(handle, WM_NCACTIVATE, 1, -1);
        };
    }

    /// <summary>Keeps a window out of Alt+Tab.</summary>
    public static void HideFromSwitcher(Window window) => window.SourceInitialized += (_, _) =>
    {
        const int exStyle = -20, toolWindow = 0x80;
        var handle = new WindowInteropHelper(window).Handle;
        SetWindowLongPtr(handle, exStyle, GetWindowLongPtr(handle, exStyle) | toolWindow);
    };

    /// <summary>Removes the system-drawn buttons, which would show faintly through the tint. The window draws its own.</summary>
    public static void HideSystemCaptionButtons(Window window) => window.SourceInitialized += (_, _) =>
    {
        const int style = -16, systemMenu = 0x80000;
        var handle = new WindowInteropHelper(window).Handle;
        SetWindowLongPtr(handle, style, GetWindowLongPtr(handle, style) & ~systemMenu);
    };

    private static nint StayActive(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != WM_NCACTIVATE || wParam != 0) return 0;
        handled = true;
        return DefWindowProc(hwnd, message, 1, -1);
    }

    private static void Set(nint handle, int attribute, int value) => DwmSetWindowAttribute(handle, attribute, ref value, sizeof(int));

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")] private static extern nint DefWindowProc(nint hwnd, int message, nint wParam, nint lParam);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
}
