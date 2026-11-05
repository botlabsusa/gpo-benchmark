using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GpoBenchmark.Core.Presentation;

namespace GpoBenchmark.App.Controls;

/// <summary>Horizontal category score bars vs baseline 100, color-banded like the presentation report.</summary>
public sealed class CategoryBarsControl : FrameworkElement
{
    public static readonly DependencyProperty ItemsProperty =
        DependencyProperty.Register(nameof(Items), typeof(IReadOnlyList<CategoryBarItem>), typeof(CategoryBarsControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

    readonly List<(Rect Hit, string FullLabel)> _rowTips = new();

    public CategoryBarsControl()
    {
        MouseMove += OnMouseMoveTip;
        MouseLeave += (_, _) => ToolTipService.SetToolTip(this, null);
    }

    public IReadOnlyList<CategoryBarItem>? Items
    {
        get => (IReadOnlyList<CategoryBarItem>?)GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var items = Items;
        var w = double.IsInfinity(availableSize.Width) ? 480 : Math.Max(200, availableSize.Width);
        if (items is null || items.Count == 0)
            return new Size(w, 120);

        var dpi = 1.0; // measure approx; OnRender uses real dpi
        var labelW = LabelWidth(w);
        var y = 4.0;
        foreach (var item in items)
        {
            var ft = new FormattedText(item.Label ?? "", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 11, Brushes.White, dpi)
            { MaxTextWidth = Math.Max(40, labelW - 4) };
            y += Math.Max(36, ft.Height + 16);
        }
        return new Size(w, y + 28);
    }

    protected override void OnRender(DrawingContext dc)
    {
        _rowTips.Clear();
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA7, 0xB8));
        var text = new SolidColorBrush(Color.FromRgb(0xE7, 0xEC, 0xF3));
        var track = new SolidColorBrush(Color.FromRgb(0x2A, 0x35, 0x44));
        var baseline = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));

        var items = Items;
        if (items is null || items.Count == 0 || ActualWidth < 10)
        {
            if (ActualWidth >= 10)
            {
                var hint = new FormattedText("Run Scan this PC or Compare export to see category scores.",
                    CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 12, muted, dpi)
                { MaxTextWidth = Math.Max(80, ActualWidth - 16) };
                dc.DrawText(hint, new Point(8, 24));
            }
            return;
        }

        var labelW = LabelWidth(ActualWidth);
        var barW = Math.Max(40, ActualWidth - labelW - 52);
        var y = 4.0;

        foreach (var item in items)
        {
            var full = item.Label ?? "";
            var ft = new FormattedText(full, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 11, text, dpi)
            { MaxTextWidth = Math.Max(40, labelW - 4) };
            var rowH = Math.Max(36, ft.Height + 16);
            dc.DrawText(ft, new Point(0, y + (rowH - ft.Height) / 2));

            var barTop = y + (rowH - 14) / 2;
            var trackRect = new Rect(labelW, barTop, barW, 14);
            dc.DrawRoundedRectangle(track, null, trackRect, 3, 3);

            var frac = Math.Clamp(item.Score / 100.0, 0, 1);
            if (frac > 0)
            {
                var fill = new SolidColorBrush(Band(item.Score));
                dc.DrawRoundedRectangle(fill, null, new Rect(labelW, barTop, barW * frac, 14), 3, 3);
            }

            dc.DrawRectangle(baseline, null, new Rect(labelW + barW - 1.5, barTop - 3, 1.5, 20));

            var scoreFt = new FormattedText(item.Score.ToString("0.#", CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                11, text, dpi);
            dc.DrawText(scoreFt, new Point(labelW + barW + 6, y + (rowH - scoreFt.Height) / 2));

            _rowTips.Add((new Rect(0, y, ActualWidth, rowH), full));
            y += rowH;
        }

        DrawLegend(dc, 0, y + 2, dpi, muted);
    }

    void OnMouseMoveTip(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        foreach (var (hit, label) in _rowTips)
        {
            if (hit.Contains(p))
            {
                ToolTipService.SetToolTip(this, label);
                return;
            }
        }
        ToolTipService.SetToolTip(this, null);
    }

    static double LabelWidth(double totalW) =>
        Math.Clamp(totalW * 0.48, 180, 260);

    static void DrawLegend(DrawingContext dc, double x, double y, double dpi, Brush muted)
    {
        (Color c, string t)[] bands =
        {
            (Color.FromRgb(0xDC, 0x26, 0x26), "Below 50"),
            (Color.FromRgb(0xD9, 0x77, 0x06), "50–89"),
            (Color.FromRgb(0x16, 0xA3, 0x4A), "90+")
        };
        foreach (var (c, t) in bands)
        {
            dc.DrawRoundedRectangle(new SolidColorBrush(c), null, new Rect(x, y + 2, 10, 10), 2, 2);
            var ft = new FormattedText(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 10, muted, dpi);
            dc.DrawText(ft, new Point(x + 14, y));
            x += 14 + ft.Width + 14;
        }
    }

    static Color Band(double score) =>
        score >= 90 ? Color.FromRgb(0x16, 0xA3, 0x4A)
        : score >= 50 ? Color.FromRgb(0xD9, 0x77, 0x06)
        : Color.FromRgb(0xDC, 0x26, 0x26);
}
