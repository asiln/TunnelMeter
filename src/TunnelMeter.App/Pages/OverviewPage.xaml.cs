using System.Windows;
using System.Windows.Controls;
using TunnelMeter.App.Services;
using TunnelMeter.Core;

namespace TunnelMeter.App.Pages;

public partial class OverviewPage : UserControl
{
    private readonly MonitorService _monitor = App.Current.Monitor;

    public OverviewPage()
    {
        InitializeComponent();
        Loaded += (_, _) => { _monitor.Updated += ShowLive; _monitor.HistoryChanged += ShowHistory; ShowLive(); ShowHistory(); };
        Unloaded += (_, _) => { _monitor.Updated -= ShowLive; _monitor.HistoryChanged -= ShowHistory; };
    }

    private void ShowLive()
    {
        DownRate.Text = ByteFormat.Rate(_monitor.Down);
        UpRate.Text = ByteFormat.Rate(_monitor.Up);
        Spark.Show(_monitor.RecentRates);
        SensorButton.Visibility = _monitor.Sensor == SensorState.Running ? Visibility.Collapsed : Visibility.Visible;
        SensorButton.IsEnabled = _monitor.Sensor == SensorState.Off;
        var top = _monitor.LiveApps.FirstOrDefault(a => a.Scope == TrafficScope.Vpn);
        SensorText.Text = _monitor.SensorMessage ?? _monitor.Sensor switch
        {
            SensorState.Starting => "Waiting for administrator approval…",
            SensorState.Running when top is not null => $"Busiest in the VPN: {App.Current.Labels.Name(top.App)}, {ByteFormat.Rate(top.Total)}",
            SensorState.Running => "Measuring apps. Nothing is using the VPN right now.",
            _ => "Windows shows all VPN traffic as one app. Measuring needs administrator approval.",
        };
    }

    private void ShowHistory()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var from = today.AddDays(1 - MonitorService.HistoryDays);
        ShowPlan(today);

        var days = _monitor.Store.Daily(from, today);
        var empty = days.All(d => d.Total == 0);
        ChartStatus.Text = !empty ? "" : _monitor.HistoryLoading ? "Reading Windows usage history…"
            : _monitor.HistoryError is { } error ? $"Could not read Windows usage history: {error}" : "Windows has no usage history yet.";
        Chart.Show(empty ? [] : days);
        ChartTitle.Text = !empty && _monitor.HistoryLoading ? "Daily use, last 30 days (still reading…)" : "Daily use, last 30 days";
        VpnLegend.Text = $"VPN {ByteFormat.Size(days.Sum(d => d.Vpn))}";
        DirectLegend.Text = $"Direct {ByteFormat.Size(days.Sum(d => d.Direct))}";
        Table.ItemsSource = days.Reverse().Select(d => new { Day = d.Day.ToString("ddd d MMMM"), Vpn = ByteFormat.Size(d.Vpn), Direct = ByteFormat.Size(d.Direct) }).ToList();

        FindingList.ItemsSource = Findings.Build(days, _monitor.Store.DirectApps(from, today),
            _monitor.Store.LiveApps(TrafficScope.Vpn, DateTimeOffset.Now.AddDays(-MonitorService.HistoryDays)),
            _monitor.Store.LiveSince(), _monitor.Plan.UsedElsewhere(today), App.Current.Labels.Name);
    }

    private void ShowPlan(DateOnly today)
    {
        var plan = _monitor.Plan;
        var used = plan.TotalUsed(_monitor.CycleVpn, today);
        var (start, end) = plan.Cycle(today);
        PlanUsed.Text = ByteFormat.Size(used);
        SetPlan.Visibility = plan.QuotaBytes is null ? Visibility.Visible : Visibility.Collapsed;
        PlanMeter.Visibility = plan.QuotaBytes is null ? Visibility.Collapsed : Visibility.Visible;
        PlanDetail.Text = $"{ByteFormat.Size(_monitor.Today.Vpn)} today. Renews {end:d MMMM}."
            + (plan.UsedElsewhere(today) is > 0 and { } other ? $" Includes {ByteFormat.Size(other)} not used by this PC." : "");
        if (plan.QuotaBytes is not { } quota)
        {
            PlanOf.Text = $"since {start:d MMMM}";
            PlanNote.Text = "Add your plan size to see what is left and when it will run out.";
            return;
        }
        PlanOf.Text = $"of {ByteFormat.Size(quota)}";
        PlanMeter.Value = Math.Min(1, used / (double)quota);
        PlanNote.Text = used >= quota ? "The plan is used up."
            : plan.RunsOut(_monitor.CycleVpn, today) is { } day ? $"{ByteFormat.Size(quota - used)} left. Runs out around {day:d MMMM} at this pace."
            : $"{ByteFormat.Size(quota - used)} left. Enough to last until it renews.";
    }

    private void OnSetPlan(object sender, RoutedEventArgs e) => ((MainWindow)Window.GetWindow(this)!).OpenSettings();
    private void OnStartSensor(object sender, RoutedEventArgs e) => _monitor.StartSensor();
    private void OnToggleTable(object sender, RoutedEventArgs e)
    {
        var table = TableToggle.IsChecked == true;
        Table.Visibility = table ? Visibility.Visible : Visibility.Collapsed;
        Chart.Visibility = table ? Visibility.Collapsed : Visibility.Visible;
    }
}
