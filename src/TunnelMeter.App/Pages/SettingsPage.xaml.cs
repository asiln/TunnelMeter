using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using TunnelMeter.App.Services;
using TunnelMeter.Core;

namespace TunnelMeter.App.Pages;

public partial class SettingsPage : UserControl
{
    private readonly MonitorService _monitor = App.Current.Monitor;
    private bool _confirming;

    public SettingsPage()
    {
        InitializeComponent();
        var plan = _monitor.Plan;
        CycleDay.ItemsSource = Enumerable.Range(1, 31);
        CycleDay.SelectedItem = plan.CycleDay;
        Quota.Text = Gigabytes(plan.QuotaBytes);
        if (plan.UsedElsewhere(DateOnly.FromDateTime(DateTime.Now)) is not null)
        {
            Provider.Text = Gigabytes(plan.ProviderBytes);
            ProviderNote.Text = $"Entered {plan.EnteredOn:d MMMM}. Update it any time to compare again.";
        }
        Widget.SelectedIndex = (int)App.Current.Widget; // the items are in the order of WidgetMode
        AutoStart.IsChecked = Autostart.Enabled;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (!TryRead(Quota.Text, out var quota) || quota == 0) { SaveStatus.Text = "Plan size must be a number above 0, like 50."; return; }
        if (!TryRead(Provider.Text, out var provider)) { SaveStatus.Text = "Used so far must be a number, like 32.5."; return; }

        var old = _monitor.Plan;
        var plan = old with { QuotaBytes = quota, CycleDay = (int)CycleDay.SelectedItem };
        // The two figures are only comparable at the moment of entry, so keep the old pair if nothing changed.
        if (Gigabytes(provider) != Gigabytes(old.ProviderBytes) || plan.CycleDay != old.CycleDay)
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            var measured = _monitor.Store.Daily(plan.Cycle(today).Start, today).Sum(d => d.Vpn);
            plan = plan with { ProviderBytes = provider, MeasuredAtEntry = measured, EnteredOn = provider is null ? null : today };
        }
        _monitor.SavePlan(plan);
        SaveStatus.Text = "Saved.";
    }

    private static bool TryRead(string text, out long? bytes)
    {
        bytes = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out var gb) || gb is not (>= 0 and < 1_000_000)) return false;
        bytes = (long)(gb * ByteFormat.GB);
        return true;
    }

    private static string Gigabytes(long? bytes) => bytes is { } b ? (b / (double)ByteFormat.GB).ToString("0.##") : "";
    private void OnWidget(object sender, SelectionChangedEventArgs e) { if (IsLoaded) App.Current.SetWidget((WidgetMode)Widget.SelectedIndex); }
    private void OnAutostart(object sender, RoutedEventArgs e) { if (IsLoaded) Autostart.Enabled = AutoStart.IsChecked == true; }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (_confirming) _monitor.DeleteData();
        SetConfirming(!_confirming);
    }

    private void OnCancel(object sender, RoutedEventArgs e) => SetConfirming(false);

    private void SetConfirming(bool value)
    {
        _confirming = value;
        Delete.Content = value ? "Delete permanently" : "Delete recorded data";
        Cancel.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }
}
