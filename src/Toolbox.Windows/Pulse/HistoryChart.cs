using System.Windows;
using System.Windows.Media;

namespace Toolbox.Windows.Pulse;

/// <summary>
/// A small line graph of the last few minutes, newest on the right: a soft area under a line, with
/// faint guides at a quarter, half and three quarters. Values run from 0 to <see cref="Max"/>, or
/// to a little above the highest value when <see cref="Max"/> is 0 (memory in bytes, disk).
/// </summary>
internal sealed class HistoryChart : FrameworkElement
{
    private double[] _values = [];
    private int _capacity = Toolbox.Core.Processes.PcHistory.Capacity;

    public Color Colour { get; set; } = PulseTileView.Green;

    public double Max { get; set; } = 100;

    /// <summary>With <see cref="Max"/> 0, the top of the scale is never below this (so a quiet app doesn't look busy).</summary>
    public double Floor { get; set; } = 1;

    public IReadOnlyList<double> Values => _values;

    public void Set(double[] values, int capacity)
    {
        _values = values;
        _capacity = Math.Max(2, capacity);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (TryFindResource("Brush.Line") is Brush line)
        {
            var guide = new Pen(line, 1);
            guide.Freeze();
            foreach (var f in new[] { 0.25, 0.5, 0.75 }) dc.DrawLine(guide, new Point(0, Math.Round(h * f) + 0.5), new Point(w, Math.Round(h * f) + 0.5));
        }
        if (_values.Length == 0) return;

        double max = Max > 0 ? Max : Math.Max(Floor, _values.Max() * 1.25);
        double step = w / (_capacity - 1);
        double X(int i) => w - (_values.Length - 1 - i) * step;
        double Y(double v) => h - Math.Clamp(v / max, 0, 1) * (h - 2) - 1;

        var area = new StreamGeometry();
        var stroke = new StreamGeometry();
        using (var a = area.Open())
        using (var s = stroke.Open())
        {
            a.BeginFigure(new Point(X(0), h), true, true);
            a.LineTo(new Point(X(0), Y(_values[0])), false, false);
            s.BeginFigure(new Point(X(0), Y(_values[0])), false, false);
            for (int i = 1; i < _values.Length; i++)
            {
                var p = new Point(X(i), Y(_values[i]));
                a.LineTo(p, false, false);
                s.LineTo(p, true, true);
            }
            a.LineTo(new Point(X(_values.Length - 1), h), false, false);
        }
        area.Freeze();
        stroke.Freeze();
        var fill = new LinearGradientBrush(Color.FromArgb(0x66, Colour.R, Colour.G, Colour.B), Color.FromArgb(0x08, Colour.R, Colour.G, Colour.B), 90);
        fill.Freeze();
        dc.DrawGeometry(fill, null, area);
        var pen = new Pen(new SolidColorBrush(Colour), 1.6) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        dc.DrawGeometry(null, pen, stroke);
        dc.DrawEllipse(new SolidColorBrush(Colour), null, new Point(X(_values.Length - 1), Y(_values[^1])), 2.6, 2.6);
    }
}
