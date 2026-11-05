using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace GpoBenchmark.App.Controls;

/// <summary>WPF-native score gauge vs baseline 100. No third-party chart libs.</summary>
public sealed class ScoreGaugeControl : FrameworkElement
{
    public static readonly DependencyProperty ScoreProperty =
        DependencyProperty.Register(nameof(Score), typeof(double), typeof(ScoreGaugeControl),
            new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty HasResultsProperty =
        DependencyProperty.Register(nameof(HasResults), typeof(bool), typeof(ScoreGaugeControl),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Score
    {
        get => (double)GetValue(ScoreProperty);
        set => SetValue(ScoreProperty, value);
    }

    public bool HasResults
    {
        get => (bool)GetValue(HasResultsProperty);
        set => SetValue(HasResultsProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w < 10 || h < 10) return;

        var cx = w / 2;
        var cy = h * 0.58;
        var r = Math.Min(w, h) * 0.38;
        var thickness = Math.Max(10, r * 0.18);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA7, 0xB8));

        var track = new Pen(new SolidColorBrush(Color.FromRgb(0x2A, 0x35, 0x44)), thickness)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

        DrawArc(dc, cx, cy, r, 200, -20, track);

        if (!HasResults)
        {
            var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            var dash = new FormattedText("—", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                typeface, Math.Max(22, r * 0.55), muted, dpi);
            dc.DrawText(dash, new Point(cx - dash.Width / 2, cy - dash.Height * 0.75));

            var hint = new FormattedText("No results yet", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), Math.Max(11, r * 0.2), muted, dpi);
            dc.DrawText(hint, new Point(cx - hint.Width / 2, cy + r * 0.12));
            return;
        }

        var scoreBrush = new SolidColorBrush(BandColor(Score));
        var scorePen = new Pen(scoreBrush, thickness)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

        var frac = Math.Clamp(Score / 100.0, 0, 1);
        var end = 200 + (-20 - 200) * frac;
        if (frac > 0.001)
            DrawArc(dc, cx, cy, r, 200, end, scorePen);

        var scoreText = Score.ToString("0.0", CultureInfo.InvariantCulture);
        var scoreType = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        var ft = new FormattedText(scoreText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            scoreType, Math.Max(18, r * 0.55), scoreBrush, dpi);
        dc.DrawText(ft, new Point(cx - ft.Width / 2, cy - ft.Height * 0.7));

        var sub = new FormattedText("vs baseline 100", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), Math.Max(10, r * 0.18), muted, dpi);
        dc.DrawText(sub, new Point(cx - sub.Width / 2, cy + r * 0.15));
    }

    static Color BandColor(double score) =>
        score >= 90 ? Color.FromRgb(0x16, 0xA3, 0x4A)
        : score >= 50 ? Color.FromRgb(0xD9, 0x77, 0x06)
        : Color.FromRgb(0xDC, 0x26, 0x26);

    static void DrawArc(DrawingContext dc, double cx, double cy, double r, double startDeg, double endDeg, Pen pen)
    {
        var start = Polar(cx, cy, r, startDeg);
        var end = Polar(cx, cy, r, endDeg);
        var sweep = endDeg - startDeg;
        var large = Math.Abs(sweep) > 180;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(start, false, false);
            ctx.ArcTo(end, new Size(r, r), 0, large, sweep < 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false);
        }
        geo.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }

    static Point Polar(double cx, double cy, double r, double deg)
    {
        var rad = deg * Math.PI / 180.0;
        return new Point(cx + r * Math.Cos(rad), cy - r * Math.Sin(rad));
    }
}
