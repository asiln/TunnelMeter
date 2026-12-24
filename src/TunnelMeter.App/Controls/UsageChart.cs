using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using TunnelMeter.Core;

namespace TunnelMeter.App.Controls;

/// <summary>Daily stacked columns: VPN at the bottom, direct on top. Hover shows a day's figures.</summary>
public sealed class UsageChart : FrameworkElement
{
    private const double AxisWidth = 52, LabelHeight = 24, TopPad = 8, Gap = 2;
    private IReadOnlyList<DayUsage> _days = [];
    private int _hover = -1;

    public UsageChart() => SizeChanged += (_, _) => InvalidateVisual();

    public void Show(IReadOnlyList<DayUsage> days)
    {
        _days = days;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // hit target
        if (_days.Count == 0 || ActualWidth < 120) return;

        var text = Brush("TextFillColorPrimaryBrush");
        var muted = Brush("TextFillColorSecondaryBrush");
        var grid = new Pen(Brush("DividerStrokeColorDefaultBrush"), 1);
        double plotHeight = ActualHeight - LabelHeight - TopPad, bottom = TopPad + plotHeight;
        var step = NiceStep(Math.Max(_days.Max(d => d.Total), 100L << 20));
        var max = Math.Ceiling(_days.Max(d => d.Total) / step) * step;
        if (max <= 0) max = step;

        for (var v = 0d; v <= max + step / 2; v += step)
        {
            var y = Math.Round(bottom - v / max * plotHeight) + 0.5;
            dc.DrawLine(grid, new Point(AxisWidth, y), new Point(ActualWidth, y));
            var label = Text(v == 0 ? "0" : AxisLabel(v), 12, muted);
            dc.DrawText(label, new Point(AxisWidth - 10 - label.Width, y - label.Height / 2));
        }

        var slot = (ActualWidth - AxisWidth) / _days.Count;
        var width = Math.Min(24, slot * 0.68);
        var every = Math.Max(1, (int)Math.Ceiling(56 / slot));
        for (var i = 0; i < _days.Count; i++)
        {
            var d = _days[i];
            var x = AxisWidth + slot * i + (slot - width) / 2;
            if (i == _hover) dc.DrawRoundedRectangle(Brush("SubtleFillColorSecondaryBrush"), null, new Rect(AxisWidth + slot * i, TopPad, slot, plotHeight), 4, 4);

            double vpn = d.Vpn / max * plotHeight, direct = d.Direct / max * plotHeight;
            var stacked = direct >= Gap + 1;
            if (vpn >= 0.5) Column(dc, Brush("VpnBrush"), x, bottom - vpn, width, vpn, round: !stacked);
            if (stacked)
            {
                var gap = vpn >= 0.5 ? Gap : 0;
                Column(dc, Brush("DirectBrush"), x, bottom - vpn - direct, width, direct - gap, round: true);
            }
            if ((_days.Count - 1 - i) % every == 0)
            {
                var label = Text(i == _days.Count - 1 ? "Today" : d.Day.ToString("d MMM"), 12, muted);
                dc.DrawText(label, new Point(Math.Min(x + width / 2 - label.Width / 2, ActualWidth - label.Width), bottom + 6));
            }
        }
        if (_hover >= 0 && _hover < _days.Count) DrawTip(dc, _days[_hover], AxisWidth + slot * (_hover + 0.5), slot, text, muted);
    }

    private void DrawTip(DrawingContext dc, DayUsage day, double centre, double slot, Brush text, Brush muted)
    {
        (Brush? Mark, FormattedText Name, FormattedText? Value)[] rows =
        [
            (null, Text(day.Day.ToString("dddd d MMMM"), 12, text, true), null),
            (Brush("VpnBrush"), Text("VPN", 12, muted), Text(ByteFormat.Size(day.Vpn), 12, text, true)),
            (Brush("DirectBrush"), Text("Direct", 12, muted), Text(ByteFormat.Size(day.Direct), 12, text, true)),
        ];
        var width = Math.Max(rows[0].Name.Width, 130) + 24;
        const double line = 20, height = 3 * line + 16;
        var x = centre + slot / 2 + 6;
        if (x + width > ActualWidth) x = centre - slot / 2 - 6 - width;
        // Opaque: the bars behind must not show through the figures.
        dc.DrawRoundedRectangle(Brush("SolidBackgroundFillColorTertiaryBrush"), new Pen(Brush("ControlStrokeColorDefaultBrush"), 1), new Rect(x, TopPad + 4, width, height), 6, 6);
        for (var i = 0; i < rows.Length; i++)
        {
            var y = TopPad + 12 + i * line;
            if (rows[i].Mark is { } mark) dc.DrawRoundedRectangle(mark, null, new Rect(x + 12, y + 4, 9, 9), 2, 2);
            dc.DrawText(rows[i].Name, new Point(x + (rows[i].Mark is null ? 12 : 27), y));
            if (rows[i].Value is { } value) dc.DrawText(value, new Point(x + width - 12 - value.Width, y));
        }
    }

    private static void Column(DrawingContext dc, Brush brush, double x, double y, double width, double height, bool round)
    {
        var r = round ? Math.Min(4, Math.Min(width / 2, height)) : 0;
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(new Point(x, y + height), true, true);
            g.LineTo(new Point(x, y + r), false, false);
            g.ArcTo(new Point(x + r, y), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
            g.LineTo(new Point(x + width - r, y), false, false);
            g.ArcTo(new Point(x + width, y + r), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
            g.LineTo(new Point(x + width, y + height), false, false);
        }
        dc.DrawGeometry(brush, null, shape);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var x = e.GetPosition(this).X - AxisWidth;
        SetHover(x < 0 || _days.Count == 0 ? -1 : Math.Min((int)(x / ((ActualWidth - AxisWidth) / _days.Count)), _days.Count - 1));
    }

    protected override void OnMouseLeave(MouseEventArgs e) => SetHover(-1);

    private void SetHover(int index)
    {
        if (_hover == index) return;
        _hover = index;
        InvalidateVisual();
    }

    private static double NiceStep(double max)
    {
        double unit = max >= ByteFormat.GB ? ByteFormat.GB : 1 << 20;
        var raw = max / unit / 4;
        var power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var nice = new[] { 1, 2, 5, 10 }.First(n => n * power >= raw - 1e-9) * power;
        return nice * unit;
    }

    private static string AxisLabel(double v) => v >= 0.1 * ByteFormat.GB ? $"{v / ByteFormat.GB:0.##} GB" : $"{v / (1 << 20):0} MB";
    private Brush Brush(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;
    private FormattedText Text(string s, double size, Brush brush, bool bold = false) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface((FontFamily)FindResource("TextFont"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
            size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
