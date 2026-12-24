using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using TunnelMeter.App.Services;
using TunnelMeter.Core;

namespace TunnelMeter.App;

/// <summary>
/// A small readout lying on top of the taskbar. Windows has no way for an app to put its own content there, so this is a
/// normal window that follows the taskbar and hides when the taskbar does.
/// </summary>
public partial class TaskbarWindow : Window
{
    private const string PositionKey = "taskbar-position";
    private const int DragThreshold = 4;
    private const double SpeedIconsWidth = 13, SpeedsWidth = 55, FullWidth = 238, CompactWidth = FullWidth - SpeedIconsWidth - SpeedsWidth, StripHeight = 40;
    private readonly MonitorService _monitor = App.Current.Monitor;
    private readonly WinEventProc _onForeground; // held so the garbage collector does not free it while Windows uses it
    private nint _handle, _hook;
    private Taskbar.Buttons _buttons = new(null, null);
    private int? _saved;
    private (int Cursor, int Window)? _press;
    private bool _dragging;
    private int _ticks;

    public TaskbarWindow()
    {
        InitializeComponent();
        Glass.HideFromSwitcher(this);
        _saved = _monitor.Store.Load<int?>(PositionKey, null);
        _onForeground = (_, _, _, _, _, _, _) => Dispatcher.BeginInvoke(Follow);
        SourceInitialized += (_, _) =>
        {
            _handle = new WindowInteropHelper(this).Handle;
            const int exStyle = -20, noActivate = 0x08000000;
            SetWindowLongPtr(_handle, exStyle, GetWindowLongPtr(_handle, exStyle) | noActivate);
            // Using the taskbar brings it to the front, over this window. This puts the strip back straight away.
            _hook = SetWinEventHook(3, 3, 0, _onForeground, 0, 0, 0);
            Follow();
        };
        Loaded += (_, _) => FindButtons();
        _monitor.Updated += OnTick;
        Closed += (_, _) =>
        {
            _monitor.Updated -= OnTick;
            if (_hook != 0) UnhookWinEvent(_hook);
        };
        Refresh();
    }

    private void OnTick()
    {
        // Start moves as apps open, and the weather button changes width with its text.
        if (_saved is null && ++_ticks % 5 == 0) FindButtons();
        Refresh();
        Follow();
    }

    private async void FindButtons()
    {
        _buttons = await Task.Run(Taskbar.FindButtons);
        Follow();
    }

    private void Refresh()
    {
        // The taskbar has its own light or dark setting, separate from the one apps use.
        Foreground = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) is 1 ? Brushes.Black : Brushes.White;
        DownRate.Text = ByteFormat.Rate(_monitor.Down);
        UpRate.Text = ByteFormat.Rate(_monitor.Up);
        var today = _monitor.Today;
        VpnToday.Text = ByteFormat.Size(today.Vpn);
        AllToday.Text = ByteFormat.Size(today.Total);
        var plan = "Add your plan size in Settings to see what is left.";
        if (_monitor.Plan.QuotaBytes is { } quota)
        {
            var used = _monitor.Plan.TotalUsed(_monitor.CycleVpn, DateOnly.FromDateTime(DateTime.Now));
            Ring.Show(used / (double)quota);
            PlanLeft.Text = used < quota ? $"{ByteFormat.Size(quota - used)} left" : "Used up";
            plan = $"VPN plan: {ByteFormat.Size(used)} of {ByteFormat.Size(quota)} used";
        }
        else
        {
            Ring.Show(0);
            PlanLeft.Text = "VPN today";
        }
        var tip = $"VPN today: {ByteFormat.Size(today.Vpn)}\nAll internet today: {ByteFormat.Size(today.Total)}\n{plan}\n\nClick to open TunnelMeter. Drag to move.";
        if (!tip.Equals(Back.ToolTip)) Back.ToolTip = tip;
    }

    /// <summary>Moves the strip to where the taskbar is now, or hides it.</summary>
    private void Follow()
    {
        if (_handle == 0 || _dragging || ContextMenu.IsOpen) return;
        if (Taskbar.Read() is { } layout)
        {
            int Pixels(double size) => (int)Math.Round(size * layout.Dpi / 96);
            int? Fit(double width, int? start) => TaskbarPlacement.Left((layout.Bar.Left, layout.Bar.Right), layout.TrayLeft, _buttons.Weather, start, Pixels(width), Pixels(6), _saved);
            var compact = false;
            var left = Fit(FullWidth, _buttons.Start);
            if (left is null)
            {
                compact = true;
                // With no free space at all, partly covering an icon beats vanishing: the strip can still be dragged.
                left = Fit(CompactWidth, _buttons.Start) ?? Fit(CompactWidth, null);
            }
            if (left is { } x)
            {
                SpeedIcons.Width = new GridLength(compact ? 0 : SpeedIconsWidth);
                Speeds.Width = new GridLength(compact ? 0 : SpeedsWidth);
                var height = Pixels(StripHeight);
                Place(x, layout.Bar.Top + (layout.Bar.Height - height) / 2, Pixels(compact ? CompactWidth : FullWidth), height);
                return;
            }
        }
        const uint hide = 0x80, noActivate = 0x10, noMove = 0x2, noSize = 0x1, noOrder = 0x4;
        SetWindowPos(_handle, 0, 0, 0, 0, 0, hide | noActivate | noMove | noSize | noOrder);
    }

    private void Place(int left, int top, int width, int height)
    {
        const uint show = 0x40, noActivate = 0x10;
        SetWindowPos(_handle, -1, left, top, width, height, show | noActivate); // -1: topmost
    }

    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        if (!GetCursorPos(out var cursor) || !GetWindowRect(_handle, out var r)) return;
        _press = (cursor.X, r.Left);
        Back.CaptureMouse();
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_press is not { } press || !GetCursorPos(out var cursor)) return;
        if (!_dragging && Math.Abs(cursor.X - press.Cursor) < DragThreshold) return;
        _dragging = true;
        if (Taskbar.Read() is not { } layout || !GetWindowRect(_handle, out var r)) return;
        var wanted = press.Window + cursor.X - press.Cursor - layout.Bar.Left;
        if (TaskbarPlacement.Left((layout.Bar.Left, layout.Bar.Right), layout.TrayLeft, null, null, r.Width, 0, wanted) is not { } left) return;
        _saved = left - layout.Bar.Left;
        Place(left, r.Top, r.Width, r.Height);
    }

    private void OnRelease(object sender, MouseButtonEventArgs e)
    {
        var (pressed, dragged) = (_press is not null, _dragging);
        (_press, _dragging) = (null, false);
        Back.ReleaseMouseCapture();
        if (dragged) _monitor.Store.Save(PositionKey, _saved);
        else if (pressed) App.Current.ShowMain();
    }

    private void OnHover(object sender, MouseEventArgs e) =>
        Back.Background = new SolidColorBrush(Color.FromArgb((byte)(Back.IsMouseOver ? 0x28 : 0x01), 0x80, 0x80, 0x80));

    private void OnOpen(object sender, RoutedEventArgs e) => App.Current.ShowMain();
    private void OnFloat(object sender, RoutedEventArgs e) => App.Current.SetWidget(WidgetMode.Floating);
    private void OnHide(object sender, RoutedEventArgs e) => App.Current.SetWidget(WidgetMode.Off);

    [StructLayout(LayoutKind.Sequential)] private struct Point32 { public int X, Y; }
    private delegate void WinEventProc(nint hook, uint type, nint hwnd, int objectId, int child, uint thread, uint time);

    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint first, uint last, nint module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point32 point);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Taskbar.Rect rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
}
