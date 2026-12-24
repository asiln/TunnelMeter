using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TunnelMeter.Core;

namespace TunnelMeter.App.Services;

/// <summary>Readable names and icons for executables.</summary>
public sealed class AppLabels(UsageStore store)
{
    private readonly Dictionary<string, (string Name, ImageSource? Icon)> _cache = [];

    public string Name(string app) => Get(app).Name;
    public ImageSource? Icon(string app) => Get(app).Icon;

    private (string Name, ImageSource? Icon) Get(string app)
    {
        if (_cache.TryGetValue(app, out var known)) return known;
        var path = store.PathOf(app);
        (string, ImageSource?) label = (Tidy(app), null);
        try
        {
            if (path is not null && File.Exists(path))
            {
                var description = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                ImageSource? image = null;
                if (icon is not null)
                {
                    image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    image.Freeze();
                }
                label = (description is { Length: > 1 and < 60 } ? description : Tidy(app), image);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception) { }
        if (path is not null || !app.EndsWith(".exe", StringComparison.Ordinal)) _cache[app] = label; // a path may still arrive
        return label;
    }

    private static string Tidy(string app) => app.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? app[..^4] : app;
}
