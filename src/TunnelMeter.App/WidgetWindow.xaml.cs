using System.Windows;
using System.Windows.Input;
using TunnelMeter.App.Services;
using TunnelMeter.Core;

namespace TunnelMeter.App;

public partial class WidgetWindow : Window
{
    private sealed record Position(double Left, double Top);
    private readonly MonitorService _monitor = App.Current.Monitor;

    public WidgetWindow()
    {
        InitializeComponent();
        Glass.Apply(this, alwaysActive: true);
        Glass.HideFromSwitcher(this);
        Place();
        _monitor.Updated += Refresh;
        Closed += (_, _) => _monitor.Updated -= Refresh;
        Refresh();
    }

    private void Place()
    {
        var area = SystemParameters.WorkArea;
        var saved = _monitor.Store.Load<Position?>("widget-position", null);
        // A monitor may have been unplugged since, so only reuse a position that is still on screen.
        if (saved is not null && saved.Left >= SystemParameters.VirtualScreenLeft && saved.Top >= SystemParameters.VirtualScreenTop
            && saved.Left + Width <= SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth
            && saved.Top + 80 <= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight)
            (Left, Top) = (saved.Left, saved.Top);
        else (Left, Top) = (area.Right - Width - 16, area.Top + 16);
    }

    private void Refresh()
    {
        DownRate.Text = ByteFormat.Rate(_monitor.Down);
        UpRate.Text = ByteFormat.Rate(_monitor.Up);
        Spark.Show(_monitor.RecentRates);
        VpnToday.Text = ByteFormat.Size(_monitor.Today.Vpn);

        PlanPanel.Visibility = _monitor.Plan.QuotaBytes is null ? Visibility.Collapsed : Visibility.Visible;
        if (_monitor.Plan.QuotaBytes is { } quota)
        {
            var used = _monitor.Plan.TotalUsed(_monitor.CycleVpn, DateOnly.FromDateTime(DateTime.Now));
            PlanMeter.Value = Math.Min(1, used / (double)quota);
            PlanText.Text = used >= quota ? "Plan used up" : $"{ByteFormat.Size(quota - used)} left of {ByteFormat.Size(quota)}";
        }
        var labels = App.Current.Labels;
        TopApps.ItemsSource = _monitor.LiveApps.Where(a => a.Scope == TrafficScope.Vpn).Take(3)
            .Select(a => new { Icon = labels.Icon(a.App), Name = labels.Name(a.App), Rate = ByteFormat.Rate(a.Total) }).ToList();
    }

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { App.Current.ShowMain(); return; }
        DragMove();
        _monitor.Store.Save("widget-position", new Position(Left, Top));
    }

    private void OnOpen(object sender, RoutedEventArgs e) => App.Current.ShowMain();
    private void OnHide(object sender, RoutedEventArgs e) => App.Current.SetWidget(WidgetMode.Off);
    private void OnTaskbar(object sender, RoutedEventArgs e) => App.Current.SetWidget(WidgetMode.Taskbar);
}
