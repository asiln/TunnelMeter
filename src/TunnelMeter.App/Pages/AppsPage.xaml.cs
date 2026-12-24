using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TunnelMeter.App.Services;
using TunnelMeter.Core;

namespace TunnelMeter.App.Pages;

public partial class AppsPage : UserControl
{
    public sealed record Row(string App, string Name, ImageSource? Icon, string Total, string Split, double Share, Brush Bar)
    {
        public Visibility NoIcon => Icon is null ? Visibility.Visible : Visibility.Collapsed;
        public override string ToString() => $"{Name}, {Total}"; // read out by screen readers
    }

    private readonly MonitorService _monitor = App.Current.Monitor;
    private int _ticks;

    public AppsPage()
    {
        InitializeComponent();
        // Open on the view that has something to show.
        (_monitor.Store.LiveSince() is null && _monitor.Sensor != SensorState.Running ? DirectTab : VpnTab).IsChecked = true;
        Loaded += (_, _) => { _monitor.Updated += OnTick; _monitor.HistoryChanged += Refresh; Refresh(); };
        Unloaded += (_, _) => { _monitor.Updated -= OnTick; _monitor.HistoryChanged -= Refresh; };
    }

    private bool Vpn => VpnTab.IsChecked == true;
    private int Days => TodayTab.IsChecked == true ? 1 : WeekTab.IsChecked == true ? 7 : 30;
    private DateOnly From => DateOnly.FromDateTime(DateTime.Now).AddDays(1 - Days);
    private DateTimeOffset Since => new(From.ToDateTime(TimeOnly.MinValue));

    private void OnTick() { if (++_ticks % 5 == 0) Refresh(); }
    private void OnFilter(object sender, RoutedEventArgs e) { if (IsLoaded) Refresh(); }
    private void OnStartSensor(object sender, RoutedEventArgs e) { _monitor.StartSensor(); Refresh(); }
    private void OnSelect(object sender, SelectionChangedEventArgs e) => ShowSites();

    private void Refresh()
    {
        var apps = Vpn ? _monitor.Store.LiveApps(TrafficScope.Vpn, Since) : _monitor.Store.DirectApps(From, DateOnly.FromDateTime(DateTime.Now));
        var measuredFrom = _monitor.Store.LiveSince();
        Note.Text = !Vpn ? "From Windows usage history. These apps do not use your VPN plan."
            : measuredFrom is { } start ? $"Measured by TunnelMeter since {start.LocalDateTime:d MMMM HH:mm}. Windows keeps no record of earlier VPN use by app."
            : "Windows keeps no record of VPN use by app, so TunnelMeter has to measure it.";

        var labels = App.Current.Labels;
        var bar = (Brush)FindResource(Vpn ? "VpnBrush" : "DirectBrush");
        var max = apps.Count > 0 ? Math.Max(1, apps[0].Total) : 1;
        var selected = (List.SelectedItem as Row)?.App;
        var rows = apps.Take(100).Select(a => new Row(a.App, labels.Name(a.App), labels.Icon(a.App), ByteFormat.Size(a.Total),
            $"↓ {ByteFormat.Size(a.Down)}  ↑ {ByteFormat.Size(a.Up)}", a.Total / (double)max, bar)).ToList();
        if (List.ItemsSource is not List<Row> old || !old.SequenceEqual(rows))
        {
            List.ItemsSource = rows;
            List.SelectedItem = rows.FirstOrDefault(r => r.App == selected) ?? rows.FirstOrDefault();
        }

        Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var needsSensor = Vpn && _monitor.Sensor != SensorState.Running;
        EmptyButton.Visibility = needsSensor ? Visibility.Visible : Visibility.Collapsed;
        EmptyButton.IsEnabled = _monitor.Sensor == SensorState.Off;
        EmptyText.Text = _monitor.SensorMessage ?? (needsSensor ? "See which apps are behind your VPN use. Windows will ask for administrator approval."
            : Vpn ? "Measuring. Apps appear here within a few seconds of using the VPN."
            : _monitor.HistoryLoading ? "Reading Windows usage history…" : "No direct use in this period.");
        ShowSites();
    }

    private void ShowSites()
    {
        var row = List.SelectedItem as Row;
        SiteTitle.Text = row is null ? "Sites" : $"Sites used by {row.Name}";
        var sites = row is null ? [] : _monitor.Store.Sites(row.App, Vpn ? TrafficScope.Vpn : TrafficScope.Direct, Since);
        Sites.ItemsSource = sites.Select(s => new { Name = s.App, Total = ByteFormat.Size(s.Total) }).ToList();
        SiteNote.Text = sites.Count > 0 ? "Recorded while measuring was on." : "Nothing recorded. Sites are only seen while measuring is on.";
    }
}
