using System.Windows;
using TunnelMeter.App.Pages;
using TunnelMeter.App.Services;

namespace TunnelMeter.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Glass.Apply(this, alwaysActive: false);
        Glass.HideSystemCaptionButtons(this);
        // A maximised window with a custom frame extends past the screen edge by the resize border.
        StateChanged += (_, _) =>
        {
            var maximized = WindowState == WindowState.Maximized;
            Root.Margin = maximized ? new Thickness(8) : default;
            MaximizeButton.Content = maximized ? "\uE923" : "\uE922";
            MaximizeButton.ToolTip = maximized ? "Restore" : "Maximize";
        };
        OverviewNav.IsChecked = true;
    }

    public void OpenSettings() => SettingsNav.IsChecked = true;

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnNavigate(object sender, RoutedEventArgs e) => Page.Content =
        sender == AppsNav ? new AppsPage() : sender == SettingsNav ? new SettingsPage() : new OverviewPage();
}
