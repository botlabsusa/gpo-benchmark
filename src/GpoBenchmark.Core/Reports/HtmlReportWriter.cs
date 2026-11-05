using System.Net;
using System.Text;
using GpoBenchmark.Core.Model;

namespace GpoBenchmark.Core.Reports;

public static class HtmlReportWriter
{
    public static void Write(ScoreReport report, string path) =>
        File.WriteAllText(path, Build(report), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

    public static string Build(ScoreReport report)
    {
        var (pass, nc, diff, strong) = ReportNarrative.Breakdown(report);
        var risks = ReportNarrative.TopRisks(report).ToList();
        var scoredCats = report.Categories.Where(c => c.Scored).ToList();
        var sb = new StringBuilder();
        sb.Append("""
<!DOCTYPE html>
<html lang="en"><head><meta charset="utf-8"/>
<meta name="viewport" content="width=device-width, initial-scale=1"/>
<title>Security baseline comparison</title>
<style>
:root {
  --bg:#f8fafc; --card:#ffffff; --text:#0f172a; --muted:#64748b; --line:#e2e8f0;
  --accent:#2563eb; --good:#16a34a; --warn:#d97706; --bad:#dc2626; --strong:#0891b2;
}
*{box-sizing:border-box}
body{margin:0;font:15px/1.5 "Segoe UI",system-ui,sans-serif;background:var(--bg);color:var(--text)}
.slide{max-width:960px;margin:24px auto;background:var(--card);border:1px solid var(--line);
  border-radius:16px;padding:40px 48px;box-shadow:0 1px 2px rgba(15,23,42,.04);page-break-after:always}
.slide h1{margin:0 0 8px;font-size:28px;letter-spacing:-.02em}
.slide h2{margin:0 0 16px;font-size:22px;letter-spacing:-.01em}
.kicker{color:var(--muted);font-size:13px;text-transform:uppercase;letter-spacing:.06em;margin-bottom:8px}
.verdict{font-size:18px;margin:20px 0 0;max-width:36em}
.center{display:flex;flex-direction:column;align-items:center;text-align:center}
.row{display:flex;gap:32px;align-items:center;flex-wrap:wrap}
.grow{flex:1;min-width:240px}
.muted{color:var(--muted)}
.card-risk{border:1px solid var(--line);border-radius:12px;padding:14px 16px;margin:10px 0}
.card-risk .title{font-weight:600;margin:0 0 4px}
.card-risk .why{color:var(--muted);font-size:13px;margin:0}
.pill{display:inline-block;font-size:11px;padding:2px 8px;border-radius:999px;background:#f1f5f9;color:var(--muted);margin-right:6px}
.pill.bad{background:#fef2f2;color:var(--bad)}
.pill.warn{background:#fffbeb;color:var(--warn)}
table{width:100%;border-collapse:collapse;font-size:12px}
th,td{padding:8px 10px;border-bottom:1px solid var(--line);text-align:left;vertical-align:top}
th{color:var(--muted);font-weight:600;background:#f8fafc}
code{font-family:ui-monospace,Consolas,monospace;font-size:11px}
.legend div{display:flex;justify-content:space-between;gap:12px;padding:4px 0;font-size:14px}
.footer{margin-top:28px;font-size:11px;color:var(--muted)}
.points{display:grid;grid-template-columns:repeat(auto-fit,minmax(160px,1fr));gap:12px;margin-top:12px}
.point{border:1px solid var(--line);border-radius:12px;padding:14px}
.point .n{font-size:28px;font-weight:700}
.point .l{font-size:13px;color:var(--muted);margin-top:4px}
@media print{
  body{background:#fff}
  .slide{box-shadow:none;margin:0;border:none;border-radius:0;min-height:100vh}
}
</style></head><body>
""");

        // 1 Cover
        sb.Append("<section class=\"slide center\">");
        sb.Append("<div class=\"kicker\">Security baseline comparison</div>");
        sb.Append($"<h1>Overall score</h1>");
        sb.Append($"<div class=\"muted\">Baseline {E(report.BaselineId)} &middot; {E(report.CandidateLabel)} &middot; {E(ReportTime.Format(report.GeneratedAt))}</div>");
        sb.Append("<div style=\"margin:28px 0\">" + SvgCharts.Gauge(report.OverallScore) + "</div>");
        sb.Append($"<p class=\"verdict\">{E(ReportNarrative.Verdict(report.OverallScore))}</p>");
        sb.Append("</section>");

        // 2 Score vs baseline
        sb.Append("<section class=\"slide\">");
        sb.Append("<div class=\"kicker\">Categories</div><h2>Score vs Microsoft baseline (100)</h2>");
        sb.Append("<p class=\"muted\">Each bar is this scan&rsquo;s category score (color by band). The tick marks baseline 100.</p>");
        sb.Append(SvgCharts.CategoryBars(report));
        sb.Append("</section>");

        // 3 What this means
        sb.Append("<section class=\"slide\">");
        sb.Append("<div class=\"kicker\">How to read this</div><h2>What this score means</h2>");
        sb.Append("<p>Each important setting earns points against the Microsoft Security Compliance Toolkit baseline:</p>");
        sb.Append("<div class=\"points\">");
        sb.Append("<div class=\"point\"><div class=\"n\" style=\"color:var(--bad)\">0</div><div class=\"l\">Removed or not configured &mdash; baseline control is absent</div></div>");
        sb.Append("<div class=\"point\"><div class=\"n\" style=\"color:var(--warn)\">1</div><div class=\"l\">Weakened &mdash; present but below Microsoft&rsquo;s recommendation</div></div>");
        sb.Append("<div class=\"point\"><div class=\"n\" style=\"color:var(--accent)\">2</div><div class=\"l\">Matches Microsoft &mdash; same posture as the baseline</div></div>");
        sb.Append("<div class=\"point\"><div class=\"n\" style=\"color:var(--strong)\">3</div><div class=\"l\">Stronger &mdash; stricter than Microsoft</div></div>");
        sb.Append("</div>");
        sb.Append("<p style=\"margin-top:20px\">Category scores weight those settings (for example credential protection weighs more than data protection). The overall score is a weighted blend scaled so Microsoft&rsquo;s own baseline scores 100. Account policy is listed but not scored.</p>");
        sb.Append("<p class=\"muted\"><strong>Not configured</strong> means the setting was absent on this machine (common when no baseline GPO is applied). <strong>Configured differently</strong> means a value was present but did not match Microsoft.</p>");
        sb.Append("</section>");

        // 4 Top risks
        sb.Append("<section class=\"slide\">");
        sb.Append("<div class=\"kicker\">Priorities</div><h2>Top risks</h2>");
        sb.Append("<p class=\"muted\">Largest high-impact gaps. Explanations use only category and severity &mdash; no unverified claims.</p>");
        if (risks.Count == 0)
            sb.Append("<p>No high-impact gaps below a Microsoft match were found.</p>");
        else
        {
            foreach (var r in risks)
            {
                var pill = r.Points is 0 or null ? "bad" : "warn";
                sb.Append("<div class=\"card-risk\">");
                sb.Append($"<div class=\"title\"><span class=\"pill {pill}\">{E(StatusLabels.For(r.Status))}</span>{E(r.Setting)}</div>");
                sb.Append($"<p class=\"why\">{E(ReportNarrative.WhyItMatters(r))}</p>");
                sb.Append("</div>");
            }
        }
        sb.Append("</section>");

        // 5 Donut breakdown
        sb.Append("<section class=\"slide\">");
        sb.Append("<div class=\"kicker\">Coverage</div><h2>Pass / not configured / different / stronger</h2>");
        sb.Append("<div class=\"row\">");
        sb.Append("<div>" + SvgCharts.Donut(pass, nc, diff, strong) + "</div>");
        sb.Append("<div class=\"grow legend\">");
        sb.Append(SvgCharts.DonutLegend(pass, nc, diff, strong));
        sb.Append($"<p style=\"margin-top:16px\">Full baseline match: <strong>{report.FullBaseline.Matched}</strong> of <strong>{report.FullBaseline.Total}</strong> settings ({report.FullBaseline.MatchPercent:0.0}%).</p>");
        sb.Append("</div></div></section>");

        // 6 Per-category pages
        foreach (var c in scoredCats)
        {
            var score = report.CategoryScores.GetValueOrDefault(c.Key) ?? 0;
            var catRows = report.HighImpactRows.Where(r => string.Equals(r.Category, c.Key, StringComparison.OrdinalIgnoreCase)).ToList();
            var gaps = catRows.Where(r => r.Points is null or < 2).OrderBy(r => r.Points ?? 0).Take(5).ToList();
            var matches = catRows.Count(r => r.Status is CompareStatus.Match or CompareStatus.MatchUnconfigured or CompareStatus.Stronger);
            sb.Append("<section class=\"slide\">");
            sb.Append($"<div class=\"kicker\">Category &middot; weight {c.Weight}</div>");
            sb.Append($"<h2>{E(c.Label)}</h2>");
            sb.Append(SvgCharts.MiniCategoryBar(score));
            sb.Append($"<p class=\"muted\" style=\"margin-top:12px\">Score {score:0.#} vs baseline 100. High-impact settings in this category: {catRows.Count} ({matches} matching or stronger).</p>");
            sb.Append("<h3 style=\"font-size:15px;margin:18px 0 8px\">Key findings</h3>");
            if (gaps.Count == 0)
                sb.Append("<p>No high-impact gaps below a Microsoft match in this category.</p>");
            else
            {
                sb.Append("<ul>");
                foreach (var g in gaps)
                    sb.Append($"<li><strong>{E(g.Setting)}</strong> &mdash; {E(ReportNarrative.WhyItMatters(g))}</li>");
                sb.Append("</ul>");
            }
            var fallingShort = catRows.Count(r => r.Points is null || r.Points < 2);
            sb.Append($"<div style=\"margin-top:28px;padding:16px 18px;border:1px solid var(--line);border-radius:12px;background:#f8fafc\"><strong style=\"display:block;font-size:12px;color:var(--muted);text-transform:uppercase;letter-spacing:.05em;margin-bottom:6px\">Takeaway</strong><p style=\"margin:0;font-size:15px\">{E(ReportNarrative.CategoryTakeaway(c.Label, score, catRows.Count, matches, fallingShort))}</p></div>");
            sb.Append("</section>");
        }

        // 7 Appendix - ALL detail
        sb.Append("<section class=\"slide\">");
        sb.Append("<div class=\"kicker\">Appendix</div><h2>High-impact settings (detail)</h2>");
        AppendDetailTable(sb, report.HighImpactRows);
        sb.Append("</section>");

        sb.Append("<section class=\"slide\">");
        sb.Append("<div class=\"kicker\">Appendix</div><h2>Full baseline settings (detail)</h2>");
        sb.Append($"<p class=\"muted\">{report.FullBaselineRows.Count} settings compared.</p>");
        AppendDetailTable(sb, report.FullBaselineRows);
        sb.Append($"<div class=\"footer\"><p>{E(report.Attribution)}</p>");
        sb.Append("<p>Offline report &mdash; charts are inline SVG. Not affiliated with or endorsed by Microsoft.</p></div>");
        sb.Append("</section>");

        sb.Append("</body></html>");
        return sb.ToString();
    }

    static void AppendDetailTable(StringBuilder sb, IEnumerable<SettingResult> rows)
    {
        sb.Append("<table><thead><tr><th>#</th><th>Setting</th><th>Category</th><th>Expected</th><th>Actual</th><th>Pts</th><th>Status</th><th>GPO / registry</th></tr></thead><tbody>");
        foreach (var r in rows)
        {
            var reg = string.IsNullOrEmpty(r.RegistryKey) ? (r.GpoPath ?? "") : $"{r.RegistryKey}\\{r.RegistryValue}";
            if (!string.IsNullOrEmpty(r.GpoPath) && !string.IsNullOrEmpty(r.RegistryKey))
                reg = $"{r.GpoPath} | {r.RegistryKey}\\{r.RegistryValue}";
            sb.Append("<tr>");
            sb.Append($"<td>{E(r.Id)}</td><td>{E(r.Setting)}</td><td>{E(r.Category)}</td>");
            sb.Append($"<td><code>{E(r.Expected)}</code></td><td><code>{E(StatusLabels.Actual(r.Actual, r.Status))}</code></td>");
            sb.Append($"<td>{(r.Points.HasValue ? r.Points.Value.ToString("0.#") : "-")}</td>");
            sb.Append($"<td>{E(StatusLabels.For(r.Status))}</td>");
            sb.Append($"<td><code>{E(reg)}</code></td>");
            sb.Append("</tr>");
        }
        sb.Append("</tbody></table>");
    }

    static string E(string? s) => WebUtility.HtmlEncode(s ?? "");
}
