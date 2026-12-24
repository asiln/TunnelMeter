using System.IO;
using System.Windows;
using TunnelMeter.App.Services;
using TunnelMeter.Core;
using Forms = System.Windows.Forms;

namespace TunnelMeter.App;

/// <summary>Stored as a number, so keep the values.</summary>
public enum WidgetMode { Off = 0, Taskbar = 1, Floating = 2 }

public partial class App : Application
{
    private const string WidgetKey = "widget-mode";
    private const string InstanceName = @"Local\TunnelMeter.App";
    private Mutex? _instance;
    private EventWaitHandle? _showSignal;
    private Forms.NotifyIcon? _tray;
    private MainWindow? _main;
    private Window? _widget;
    private WidgetMode _lastWidget = WidgetMode.Taskbar;

    public static new App Current => (App)Application.Current;
    public MonitorService Monitor { get; private set; } = null!;
    public AppLabels Labels { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _instance = new Mutex(true, InstanceName, out var first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Show");
        if (!first)
        {
            _showSignal.Set(); // bring the running copy to the front instead
            Shutdown();
            return;
        }
        ThreadPool.RegisterWaitForSingleObject(_showSignal, (_, _) => Dispatcher.BeginInvoke(ShowMain), null, Timeout.Infinite, false);

        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TunnelMeter");
        Monitor = new MonitorService(new UsageStore(Path.Combine(folder, "usage.db")), Dispatcher);
        Labels = new AppLabels(Monitor.Store);
        Monitor.Start();

        CreateTray();
        SetWidget(Monitor.Store.Load(WidgetKey, WidgetMode.Taskbar));
        if (!e.Args.Contains("--background")) ShowMain();
    }

    private void CreateTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open TunnelMeter", null, (_, _) => ShowMain());
        menu.Items.Add("Show or hide widget", null, (_, _) => SetWidget(Widget == WidgetMode.Off ? _lastWidget : WidgetMode.Off));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Shutdown());
        using var icon = GetResourceStream(new Uri("/TunnelMeter;component/Assets/app.ico", UriKind.Relative)).Stream;
        _tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize), Text = "TunnelMeter", ContextMenuStrip = menu, Visible = true };
        _tray.MouseClick += (_, a) => { if (a.Button == Forms.MouseButtons.Left) ShowMain(); };
        Monitor.Updated += () => _tray.Text = $"TunnelMeter\nVPN today: {ByteFormat.Size(Monitor.Today.Vpn)}";
    }

    public void ShowMain()
    {
        if (_main is null)
        {
            _main = new MainWindow();
            _main.Closed += (_, _) => _main = null; // recording continues from the tray
        }
        _main.Show();
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
    }

    public WidgetMode Widget { get; private set; }

    public void SetWidget(WidgetMode mode)
    {
        if (mode == Widget) return;
        Monitor.Store.Save(WidgetKey, mode);
        _widget?.Close();
        _widget = mode switch { WidgetMode.Taskbar => new TaskbarWindow(), WidgetMode.Floating => new WidgetWindow(), _ => null };
        _widget?.Show();
        if (mode != WidgetMode.Off) _lastWidget = mode;
        Widget = mode;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        Monitor?.Dispose();
        base.OnExit(e);
    }
}
