using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace GpoBenchmark.App.Controls;

/// <summary>Pass / not configured / different / stronger donut — same colors as presentation SVG.</summary>
public sealed class BreakdownDonutControl : FrameworkElement
{
    public static readonly DependencyProperty PassProperty =
        DependencyProperty.Register(nameof(Pass), typeof(int), typeof(BreakdownDonutControl),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty NotConfiguredProperty =
        DependencyProperty.Register(nameof(NotConfigured), typeof(int), typeof(BreakdownDonutControl),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty DifferentProperty =
        DependencyProperty.Register(nameof(Different), typeof(int), typeof(BreakdownDonutControl),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StrongerProperty =
        DependencyProperty.Register(nameof(Stronger), typeof(int), typeof(BreakdownDonutControl),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public int Pass { get => (int)GetValue(PassProperty); set => SetValue(PassProperty, value); }
    public int NotConfigured { get => (int)GetValue(NotConfiguredProperty); set => SetValue(NotConfiguredProperty, value); }
    public int Different { get => (int)GetValue(DifferentProperty); set => SetValue(DifferentProperty, value); }
    public int Stronger { get => (int)GetValue(StrongerProperty); set => SetValue(StrongerProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var total = Pass + NotConfigured + Different + Stronger;
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size < 20) return;
        var cx = size / 2;
        var cy = size / 2;
        var rOut = size * 0.42;
        var rIn = rOut * 0.58;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        (int n, Color c)[] slices =
        {
            (Pass, Color.FromRgb(0x16, 0xA3, 0x4A)),
            (NotConfigured, Color.FromRgb(0xDC, 0x26, 0x26)),
            (Different, Color.FromRgb(0xD9, 0x77, 0x06)),
            (Stronger, Color.FromRgb(0x08, 0x91, 0xB2))
        };

        if (total <= 0)
        {
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x2A, 0x35, 0x44)), null, new Point(cx, cy), rOut, rOut);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x1A, 0x23, 0x32)), null, new Point(cx, cy), rIn, rIn);
            var hint = new FormattedText("No results yet",
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), Math.Max(10, size * 0.09),
                new SolidColorBrush(Color.FromRgb(0x9A, 0xA7, 0xB8)), dpi);
            dc.DrawText(hint, new Point(cx - hint.Width / 2, cy - hint.Height / 2));
            return;
        }

        double angle = -90;
        foreach (var (n, c) in slices)
        {
            if (n <= 0) continue;
            var sweep = 360.0 * n / total;
            DrawSlice(dc, cx, cy, rOut, angle, sweep, c);
            angle += sweep;
        }
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x1A, 0x23, 0x32)), null, new Point(cx, cy), rIn, rIn);

        var pct = 100.0 * Pass / total;
        var ft = new FormattedText(pct.ToString("0.#", CultureInfo.InvariantCulture) + "%",
            CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            Math.Max(12, size * 0.12), new SolidColorBrush(Color.FromRgb(0xE7, 0xEC, 0xF3)), dpi);
        dc.DrawText(ft, new Point(cx - ft.Width / 2, cy - ft.Height / 2));
    }

    static void DrawSlice(DrawingContext dc, double cx, double cy, double r, double startDeg, double sweepDeg, Color color)
    {
        if (sweepDeg >= 359.9)
        {
            dc.DrawEllipse(new SolidColorBrush(color), null, new Point(cx, cy), r, r);
            return;
        }
        var start = Polar(cx, cy, r, startDeg);
        var end = Polar(cx, cy, r, startDeg + sweepDeg);
        var geo = new PathGeometry();
        var fig = new PathFigure { StartPoint = new Point(cx, cy), IsClosed = true };
        fig.Segments.Add(new LineSegment(start, true));
        fig.Segments.Add(new ArcSegment(end, new Size(r, r), 0, sweepDeg > 180,
            SweepDirection.Clockwise, true));
        geo.Figures.Add(fig);
        dc.DrawGeometry(new SolidColorBrush(color), null, geo);
    }

    static Point Polar(double cx, double cy, double r, double deg)
    {
        var rad = deg * Math.PI / 180.0;
        return new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad));
    }
}
