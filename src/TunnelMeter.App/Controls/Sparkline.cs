using System.Windows;
using System.Windows.Media;

namespace TunnelMeter.App.Controls;

/// <summary>Last minute of total speed. Decorative context for the figure beside it.</summary>
public sealed class Sparkline : FrameworkElement
{
    private double[] _values = [];

    public void Show(IEnumerable<double> values)
    {
        _values = [.. values];
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_values.Length < 2 || ActualWidth < 4 || TryFindResource("AccentFillColorDefaultBrush") is not SolidColorBrush accent) return;
        var max = Math.Max(_values.Max(), 50 * 1024); // keeps idle noise flat
        Point At(int i) => new(i * ActualWidth / (_values.Length - 1), 2 + (ActualHeight - 4) * (1 - _values[i] / max));

        StreamGeometry Path(bool closed)
        {
            var shape = new StreamGeometry();
            using var g = shape.Open();
            g.BeginFigure(closed ? new Point(0, ActualHeight) : At(0), closed, closed);
            for (var i = closed ? 0 : 1; i < _values.Length; i++) g.LineTo(At(i), true, true);
            if (closed) g.LineTo(new Point(ActualWidth, ActualHeight), true, false);
            return shape;
        }
        dc.DrawGeometry(new SolidColorBrush(accent.Color) { Opacity = 0.14 }, null, Path(true));
        dc.DrawGeometry(null, new Pen(accent, 2) { LineJoin = PenLineJoin.Round }, Path(false));
    }
}
