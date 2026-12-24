using TunnelMeter.Core;
using Xunit;

namespace TunnelMeter.Core.Tests;

public class TaskbarPlacementTests
{
    private static int? Left(int? saved = null, (int, int)? weather = null, int bar = 0, int width = 180, int tray = 1600, int? start = null) =>
        TaskbarPlacement.Left((bar, bar + 1920), bar + tray, weather, start, width, 8, saved);

    [Fact] public void Sits_after_the_weather_button() => Assert.Equal(168, Left(weather: (0, 160)));
    [Fact] public void Sits_before_weather_on_a_left_aligned_taskbar() => Assert.Equal(1262, Left(weather: (1450, 1600)));
    [Fact] public void Sits_beside_the_tray_without_weather() => Assert.Equal(1412, Left());
    [Fact] public void Keeps_the_dragged_position() => Assert.Equal(300, Left(saved: 300, weather: (0, 160)));
    [Fact] public void Dragged_position_follows_the_monitor() => Assert.Equal(-1620, Left(saved: 300, bar: -1920));
    [Fact] public void Never_covers_the_tray() => Assert.Equal(1420, Left(saved: 5000));
    [Fact] public void Never_leaves_the_taskbar() => Assert.Equal(0, Left(saved: -50));
    [Fact] public void Fits_between_weather_and_start() => Assert.Equal(168, Left(weather: (0, 160), start: 356));
    [Fact] public void Does_not_cover_start() => Assert.Null(Left(weather: (0, 160), start: 355));
    [Fact] public void Dragging_may_go_anywhere() => Assert.Equal(300, Left(saved: 300, weather: (0, 160), start: 355));
    [Fact] public void Start_on_the_left_does_not_matter() => Assert.Equal(1262, Left(weather: (1450, 1600), start: 10));
    [Fact] public void Hidden_when_there_is_no_room() => Assert.Null(Left(width: 1700));
}
