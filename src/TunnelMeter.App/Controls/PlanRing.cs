using System.Windows;
using System.Windows.Media;

namespace TunnelMeter.App.Controls;

/// <summary>A ring that fills clockwise. The same figure is always shown as text beside it.</summary>
public sealed class PlanRing : FrameworkElement
{
    private const double Thickness = 2.5;
    private double _share;

    /// <param name="share">Part of the plan used, from 0 to 1.</param>
    public void Show(double share)
    {
        share = Math.Clamp(share, 0, 1);
        if (Math.Abs(share - _share) < 0.001) return;
        _share = share;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (TryFindResource("VpnBrush") is not Brush fill) return;
        var radius = (Math.Min(ActualWidth, ActualHeight) - Thickness) / 2;
        if (radius <= 0) return;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0x60, 0x80, 0x80, 0x80)), Thickness), center, radius, radius);
        var pen = new Pen(fill, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (_share >= 0.999) { dc.DrawEllipse(null, pen, center, radius, radius); return; } // an arc cannot end where it starts
        if (_share <= 0) return;
        var angle = _share * 2 * Math.PI;
        var arc = new StreamGeometry();
        using (var g = arc.Open())
        {
            g.BeginFigure(new Point(center.X, center.Y - radius), false, false);
            g.ArcTo(new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle)), new Size(radius, radius), 0, _share > 0.5, SweepDirection.Clockwise, true, false);
        }
        dc.DrawGeometry(null, pen, arc);
    }
}
