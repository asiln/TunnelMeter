namespace TunnelMeter.Core;

/// <summary>Where the taskbar strip goes. All values are physical pixels on the screen.</summary>
public static class TaskbarPlacement
{
    /// <param name="bar">Left and right edge of the taskbar.</param>
    /// <param name="trayLeft">Where the notification area begins.</param>
    /// <param name="weather">Edges of the Windows Widgets (weather) button, or null when it is off or not found.</param>
    /// <param name="start">Left edge of the Start button, or null when not found. Only matters after the weather button.</param>
    /// <param name="saved">Distance from the taskbar's left edge that the user dragged the strip to, if they did.</param>
    /// <returns>The strip's left edge, or null when it does not fit.</returns>
    public static int? Left((int Left, int Right) bar, int trayLeft, (int Left, int Right)? weather, int? start, int width, int gap, int? saved)
    {
        var last = Math.Min(trayLeft, bar.Right) - width;
        if (last < bar.Left) return null;
        var afterWeather = weather is { } found && found.Right < (bar.Left + bar.Right) / 2;
        if (saved is null && afterWeather && start is { } s && s > weather!.Value.Right && weather.Value.Right + gap + width + gap > s) return null;
        var wanted = saved is { } offset ? bar.Left + offset
            // Centred taskbar: weather is at the far left with free space after it.
            : afterWeather ? weather!.Value.Right + gap
            // Left-aligned taskbar: weather is beside the notification area, so go in front of it.
            : (weather?.Left ?? trayLeft) - width - gap;
        return Math.Clamp(wanted, bar.Left, last);
    }
}
