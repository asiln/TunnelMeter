using Microsoft.Win32;

namespace TunnelMeter.App.Services;

internal static class Autostart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Value = "TunnelMeter";

    public static bool Enabled
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(Key); return key?.GetValue(Value) is not null; }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            if (value) key.SetValue(Value, $"\"{Environment.ProcessPath}\" --background");
            else key.DeleteValue(Value, false);
        }
    }
}
