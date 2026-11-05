using System.Globalization;
using System.Text;
using GpoBenchmark.Core.Model;

namespace GpoBenchmark.Core.Reports;

/// <summary>Offline inline SVG charts (no CDN). Shared by HTML and PDF.</summary>
public static class SvgCharts
{
    static readonly CultureInfo Ic = CultureInfo.InvariantCulture;

    public const string ColorBaseline = "#94a3b8";
    public const string ColorScore = "#2563eb";
    public const string ColorGood = "#16a34a";
    public const string ColorWarn = "#d97706";
    public const string ColorBad = "#dc2626";
    public const string ColorStrong = "#0891b2";
    public const string ColorTrack = "#e2e8f0";
    public const string ColorText = "#0f172a";
    public const string ColorMuted = "#64748b";

    /// <summary>Bar/gauge color bands: below 50, 50–89, 90+.</summary>
    public static string ScoreColor(double scoreVs100) =>
        scoreVs100 >= 90 ? ColorGood : scoreVs100 >= 50 ? ColorWarn : ColorBad;

    public static string Gauge(double score, double max = 100, int size = 220)
    {
        score = Math.Clamp(score, 0, max);
        var pct = score / max;
        var stroke = 16;
        var r = (size / 2.0) - stroke - 4;
        var cx = size / 2.0;
        var cy = size / 2.0;
        var start = 135 * Math.PI / 180;
        var sweep = 270 * Math.PI / 180;
        string Arc(double t0, double t1)
        {
            var x0 = cx + r * Math.Cos(t0);
            var y0 = cy + r * Math.Sin(t0);
            var x1 = cx + r * Math.Cos(t1);
            var y1 = cy + r * Math.Sin(t1);
            var large = (t1 - t0) > Math.PI ? 1 : 0;
            return $"M {x0.ToString(Ic)} {y0.ToString(Ic)} A {r.ToString(Ic)} {r.ToString(Ic)} 0 {large} 1 {x1.ToString(Ic)} {y1.ToString(Ic)}";
        }
        var track = Arc(start, start + sweep);
        var valEnd = start + sweep * pct;
        var value = pct <= 0.001 ? "" : Arc(start, valEnd);
        var color = ScoreColor(score);
        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{size}\" height=\"{size}\" viewBox=\"0 0 {size} {size}\" role=\"img\" aria-label=\"Overall score {score:0.0} of {max:0}\">");
        sb.Append($"<path d=\"{track}\" fill=\"none\" stroke=\"{ColorTrack}\" stroke-width=\"{stroke}\" stroke-linecap=\"round\"/>");
        if (value.Length > 0)
            sb.Append($"<path d=\"{value}\" fill=\"none\" stroke=\"{color}\" stroke-width=\"{stroke}\" stroke-linecap=\"round\"/>");
        sb.Append($"<text x=\"{cx.ToString(Ic)}\" y=\"{(cy - 6).ToString(Ic)}\" text-anchor=\"middle\" font-family=\"Segoe UI, system-ui, sans-serif\" font-size=\"36\" font-weight=\"700\" fill=\"{ColorText}\">{score.ToString("0.0", Ic)}</text>");
        sb.Append($"<text x=\"{cx.ToString(Ic)}\" y=\"{(cy + 22).ToString(Ic)}\" text-anchor=\"middle\" font-family=\"Segoe UI, system-ui, sans-serif\" font-size=\"13\" fill=\"{ColorMuted}\">vs baseline {max:0}</text>");
        sb.Append("</svg>");
        return sb.ToString();
    }

    public static string CategoryBars(ScoreReport report, int width = 760, int rowH = 44)
    {
        var cats = report.Categories.Where(c => c.Scored).ToList();
        var height = Math.Max(rowH * cats.Count + 48, 80);
        var labelW = 270;
        var barW = width - labelW - 70;
        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\" viewBox=\"0 0 {width} {height}\" role=\"img\" aria-label=\"Category scores versus baseline 100\">");

        // Color-band legend (matches ScoreColor)
        double lx = labelW;
        void LegendSwatch(string color, string text, ref double x)
        {
            sb.Append($"<rect x=\"{x.ToString(Ic)}\" y=\"6\" width=\"12\" height=\"12\" fill=\"{color}\" rx=\"2\"/>");
            sb.Append($"<text x=\"{(x + 16).ToString(Ic)}\" y=\"16\" font-family=\"Segoe UI, system-ui, sans-serif\" font-size=\"11\" fill=\"{ColorMuted}\">{text}</text>");
            x += 16 + text.Length * 6.2 + 14;
        }
        LegendSwatch(ColorBad, "Below 50", ref lx);
        LegendSwatch(ColorWarn, "50-89", ref lx);
        LegendSwatch(ColorGood, "90+", ref lx);
        sb.Append($"<rect x=\"{lx.ToString(Ic)}\" y=\"6\" width=\"3\" height=\"12\" fill=\"{ColorBaseline}\"/>");
        sb.Append($"<text x=\"{(lx + 8).ToString(Ic)}\" y=\"16\" font-family=\"Segoe UI, system-ui, sans-serif\" font-size=\"11\" fill=\"{ColorMuted}\">Baseline 100</text>");

        for (var i = 0; i < cats.Count; i++)
        {
            var c = cats[i];
            var y = 32 + i * rowH;
            var score = report.CategoryScores.GetValueOrDefault(c.Key) ?? 0;
            var sw = barW * Math.Clamp(score, 0, 100) / 100.0;
            var color = ScoreColor(score);
            var (line1, line2) = WrapLabel(c.Label, 32);
            var esc1 = System.Security.SecurityElement.Escape(line1);
            if (line2 is null)
            {
                sb.Append($"<text x=\"0\" y=\"{(y + 18).ToString(Ic)}\" font-family=\"Segoe UI, system-ui, sans-serif\" font-size=\"12\" fill=\"{ColorText}\">{esc1}</text>");
            }
            else
            {
                var esc2 = System.Security.SecurityElement.Escape(line2);
                sb.Append($"<text x=\"0\" y=\"{(y + 12).ToString(Ic)}\" font-family=\"Segoe UI, system-ui, sans-serif\" font-size=\"12\" fill=\"{ColorText}\">{esc1}</text>");
                sb.Append($"<text x=\"0\" y=\"{(y + 26).ToString(Ic)}\" font-family=\"Segoe UI, system-ui, sans-serif\" font-size=\"11\" fill=\"{ColorMuted}\">{esc2}</text>");
            }
            sb.Append($"<rect x=\"{labelW}\" y=\"{y + 6}\" width=\"{barW.ToString(Ic)}\" height=\"20\" fill=\"{ColorTrack}\" rx=\"4\"/>");
            sb.Append($"<rect x=\"{(labelW + barW - 3).ToString(Ic)}\" y=\"{y + 4}\" width=\"3\" height=\"24\" fill=\"{ColorBaseline}\"/>");
            sb.Append($"<rect x=\"{labelW}\" y=\"{y + 6}\" width=\"{sw.ToString(Ic)}\" height=\"20\" fill=\"{color}\" rx=\"4\"/>");
            sb.Append($"<text x=\"{(labelW + barW + 8).ToString(Ic)}\" y=\"{(y + 20).ToString(Ic)}\" font-family=\"Segoe UI, system-ui, sans-serif\" font-size=\"12\" font-weight=\"600\" fill=\"{ColorText}\">{score.ToString("0.#", Ic)}</text>");
        }
        sb.Append("</svg>");
        return sb.ToString();
    }

    /// <summary>Split long category labels onto two lines at a natural break.</summary>
    public static (string Line1, string? Line2) WrapLabel(string label, int softMax = 32)
    {
        if (string.IsNullOrEmpty(label) || label.Length <= softMax)
            return (label, null);

        // Prefer break before '(' 
        var paren = label.IndexOf(" (", StringComparison.Ordinal);
        if (paren > 8 && paren < label.Length - 2)
            return (label[..paren].TrimEnd(), label[paren..].TrimStart());

        // Prefer break at " / "
        var slash = label.IndexOf(" / ", StringComparison.Ordinal);
        if (slash > 8 && slash < softMax + 6)
            return (label[..(slash + 2)].TrimEnd(), label[(slash + 3)..].TrimStart());

        // Last space / hyphen before softMax
        var cut = -1;
        var limit = Math.Min(softMax, label.Length - 1);
        for (var i = limit; i >= 10; i--)
        {
            if (label[i] is ' ' or '-' or '/')
            {
                cut = i;
                break;
            }
        }
        if (cut < 0) cut = softMax;
        var a = label[..cut].TrimEnd();
        var b = label[cut..].TrimStart(" -/".ToCharArray());
        return (a, string.IsNullOrEmpty(b) ? null : b);
    }

    public static string MiniCategoryBar(double score, int width = 280, int height = 28)
    {
        var sw = (width - 50) * Math.Clamp(score, 0, 100) / 100.0;
        var color = ScoreColor(score);
        return $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\" viewBox=\"0 0 {width} {height}\">" +
               $"<rect x=\"0\" y=\"6\" width=\"{(width - 50).ToString(Ic)}\" height=\"16\" fill=\"{ColorTrack}\" rx=\"4\"/>" +
               $"<rect x=\"{(width - 53).ToString(Ic)}\" y=\"4\" width=\"3\" height=\"20\" fill=\"{ColorBaseline}\"/>" +
               $"<rect x=\"0\" y=\"6\" width=\"{sw.ToString(Ic)}\" height=\"16\" fill=\"{color}\" rx=\"4\"/>" +
               $"<text x=\"{(width - 42).ToString(Ic)}\" y=\"18\" font-family=\"Segoe UI, system-ui, sans-serif\" font-size=\"12\" font-weight=\"600\" fill=\"{ColorText}\">{score.ToString("0.#", Ic)}</text></svg>";
    }

    public static string Donut(int pass, int notConfigured, int different, int stronger, int size = 200)
    {
        var parts = new (string Label, int N, string Color)[]
        {
            ("Pass", pass, ColorGood),
            ("Not configured", notConfigured, ColorBad),
            ("Configured differently", different, ColorWarn),
            ("Stronger", stronger, ColorStrong)
        };
        var total = parts.Sum(p => p.N);
        if (total <= 0) total = 1;
        var cx = size / 2.0;
        var cy = size / 2.0;
        var r = size * 0.38;
        var rInner = r * 0.58;
        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{size}\" height=\"{size}\" viewBox=\"0 0 {size} {size}\" role=\"img\" aria-label=\"Baseline match breakdown\">");
        double angle = -Math.PI / 2;
        foreach (var p in parts)
        {
            if (p.N <= 0) continue;
            var sweep = 2 * Math.PI * p.N / total;
            var a0 = angle;
            var a1 = angle + sweep;
            angle = a1;
            sb.Append(DonutSlice(cx, cy, r, rInner, a0, a1, p.Color));
        }
        var matchPct = 100.0 * pass / total;
        sb.Append($"<text x=\"{cx.ToString(Ic)}\" y=\"{(cy - 4).ToString(Ic)}\" text-anchor=\"middle\" font-family=\"Segoe UI, system-ui, sans-serif\" font-size=\"22\" font-weight=\"700\" fill=\"{ColorText}\">{matchPct.ToString("0.#", Ic)}%</text>");
        sb.Append($"<text x=\"{cx.ToString(Ic)}\" y=\"{(cy + 16).ToString(Ic)}\" text-anchor=\"middle\" font-family=\"Segoe UI, system-ui, sans-serif\" font-size=\"11\" fill=\"{ColorMuted}\">full match</text>");
        sb.Append("</svg>");
        return sb.ToString();
    }

    static string DonutSlice(double cx, double cy, double rOut, double rIn, double a0, double a1, string color)
    {
        if (a1 - a0 < 1e-6) return "";
        if (a1 - a0 >= 2 * Math.PI - 1e-6)
        {
            return $"<circle cx=\"{cx.ToString(Ic)}\" cy=\"{cy.ToString(Ic)}\" r=\"{rOut.ToString(Ic)}\" fill=\"{color}\"/>" +
                   $"<circle cx=\"{cx.ToString(Ic)}\" cy=\"{cy.ToString(Ic)}\" r=\"{rIn.ToString(Ic)}\" fill=\"#ffffff\"/>";
        }
        string Pt(double rr, double a) => $"{(cx + rr * Math.Cos(a)).ToString(Ic)},{(cy + rr * Math.Sin(a)).ToString(Ic)}";
        var large = (a1 - a0) > Math.PI ? 1 : 0;
        return $"<path d=\"M {Pt(rOut, a0)} A {rOut.ToString(Ic)} {rOut.ToString(Ic)} 0 {large} 1 {Pt(rOut, a1)} " +
               $"L {Pt(rIn, a1)} A {rIn.ToString(Ic)} {rIn.ToString(Ic)} 0 {large} 0 {Pt(rIn, a0)} Z\" fill=\"{color}\"/>";
    }

    public static string DonutLegend(int pass, int notConfigured, int different, int stronger)
    {
        string Row(string color, string label, int n) =>
            $"<div style=\"display:flex;align-items:center;gap:8px;margin:6px 0\"><span style=\"width:12px;height:12px;border-radius:3px;background:{color};display:inline-block\"></span><span>{label}</span><strong style=\"margin-left:auto\">{n}</strong></div>";
        return Row(ColorGood, "Pass (matches Microsoft)", pass)
             + Row(ColorBad, "Not configured", notConfigured)
             + Row(ColorWarn, "Configured differently", different)
             + Row(ColorStrong, "Stronger than Microsoft", stronger);
    }
}
