using System.Net;
using System.Text;
using GpoBenchmark.Core.Model;

namespace GpoBenchmark.Core.Reports;

public static class HtmlReportWriter
{
    public static void Write(ScoreReport report, string path)
    {
        File.WriteAllText(path, Build(report), Encoding.UTF8);
    }

    public static string Build(ScoreReport report)
    {
        var sb = new StringBuilder();
        sb.Append("""
<!DOCTYPE html>
<html lang="en"><head><meta charset="utf-8"/>
<title>GPO Benchmark Report</title>
<style>
:root { --bg:#0f1419; --card:#1a2332; --text:#e7ecf3; --muted:#9aa7b8; --ok:#3dd68c; --warn:#f5a524; --bad:#f31260; --accent:#3b82f6; }
*{box-sizing:border-box} body{margin:0;font:14px/1.45 system-ui,Segoe UI,sans-serif;background:var(--bg);color:var(--text)}
header{padding:24px 32px;background:linear-gradient(120deg,#1e3a5f,#0f1419);border-bottom:1px solid #2a3544}
h1{margin:0 0 6px;font-size:22px} .sub{color:var(--muted);font-size:13px}
.metrics{display:flex;gap:16px;flex-wrap:wrap;padding:20px 32px}
.metric{background:var(--card);border:1px solid #2a3544;border-radius:10px;padding:16px 20px;min-width:140px}
.metric .v{font-size:28px;font-weight:700} .metric .l{color:var(--muted);font-size:12px;margin-top:4px}
section{padding:8px 32px 24px} h2{font-size:16px;margin:16px 0 10px}
table{width:100%;border-collapse:collapse;background:var(--card);border-radius:10px;overflow:hidden;font-size:12px}
th,td{padding:8px 10px;text-align:left;border-bottom:1px solid #2a3544;vertical-align:top}
th{background:#243044;color:var(--muted);font-weight:600;position:sticky;top:0}
tr:hover td{background:#1f2b3d}
.s-match,.s-matchunconfigured{color:var(--ok)} .s-stronger{color:#67e8f9}
.s-weakened,.s-withoutuefilock{color:var(--warn)} .s-missing,.s-removed,.s-disabled,.s-different{color:var(--bad)}
.badge{display:inline-block;padding:2px 8px;border-radius:999px;background:#243044;font-size:11px}
footer{padding:16px 32px 32px;color:var(--muted);font-size:11px}
code{font-family:ui-monospace,Consolas,monospace;font-size:11px}
</style></head><body>
""");
        sb.Append("<header><h1>GPO Benchmark</h1>");
        sb.Append($"<div class=\"sub\">Baseline <strong>{E(report.BaselineId)}</strong> · Candidate <strong>{E(report.CandidateLabel)}</strong> · {E(report.GeneratedAt.ToString("u"))}</div></header>");
        sb.Append("<div class=\"metrics\">");
        sb.Append(Metric(report.OverallScore.ToString("0.0"), "Overall (MS = 100)"));
        sb.Append(Metric($"{report.FullBaseline.Matched}/{report.FullBaseline.Total}", $"Full match ({report.FullBaseline.MatchPercent:0.0}%)"));
        sb.Append(Metric(report.FullBaseline.Missing.ToString(), "Missing"));
        sb.Append(Metric(report.FullBaseline.Different.ToString(), "Different"));
        sb.Append("</div>");

        sb.Append("<section><h2>Category scores</h2><table><tr><th>Category</th><th>Weight</th><th>Score</th></tr>");
        foreach (var c in report.Categories.Where(c => c.Scored))
        {
            var sc = report.CategoryScores.GetValueOrDefault(c.Key);
            sb.Append($"<tr><td>{E(c.Label)}</td><td>{c.Weight}</td><td>{(sc.HasValue ? sc.Value.ToString("0.0") : "n/a")}</td></tr>");
        }
        sb.Append("</table></section>");

        sb.Append("<section><h2>High-impact settings</h2><table><tr><th>#</th><th>Setting</th><th>Category</th><th>Expected</th><th>Actual</th><th>Pts</th><th>Status</th><th>Registry / path</th></tr>");
        foreach (var r in report.HighImpactRows)
        {
            var cls = "s-" + r.Status.ToString().ToLowerInvariant();
            sb.Append($"<tr><td>{E(r.Id)}</td><td>{E(r.Setting)}</td><td><span class=\"badge\">{E(r.Category)}</span></td>");
            sb.Append($"<td><code>{E(r.Expected)}</code></td><td><code>{E(r.Actual)}</code></td>");
            sb.Append($"<td>{(r.Points.HasValue ? r.Points.Value.ToString("0.#") : "—")}</td>");
            sb.Append($"<td class=\"{cls}\">{E(r.Status.ToString())}</td>");
            var reg = string.IsNullOrEmpty(r.RegistryKey) ? (r.GpoPath ?? "") : $"{r.RegistryKey}\\{r.RegistryValue}";
            sb.Append($"<td><code>{E(reg)}</code></td></tr>");
        }
        sb.Append("</table></section>");

        sb.Append("<section><h2>Full baseline (sample of non-matches)</h2><table><tr><th>Setting</th><th>Expected</th><th>Actual</th><th>Status</th><th>Source GPO</th></tr>");
        foreach (var r in report.FullBaselineRows.Where(x => x.Status != CompareStatus.Match).Take(100))
        {
            var cls = "s-" + r.Status.ToString().ToLowerInvariant();
            sb.Append($"<tr><td>{E(r.Setting)}</td><td><code>{E(r.Expected)}</code></td><td><code>{E(r.Actual)}</code></td>");
            sb.Append($"<td class=\"{cls}\">{r.Status}</td><td>{E(r.SourceGpo)}</td></tr>");
        }
        sb.Append("</table></section>");
        sb.Append($"<footer><p>{E(report.Attribution)}</p><p>Points: 0 removed · 1 weakened · 1.5 without UEFI lock · 2 MS match · 3 stronger. Account policy excluded; weights renormalized over 90.</p></footer>");
        sb.Append("</body></html>");
        return sb.ToString();

        static string Metric(string v, string l) => $"<div class=\"metric\"><div class=\"v\">{E(v)}</div><div class=\"l\">{E(l)}</div></div>";
        static string E(string? s) => WebUtility.HtmlEncode(s ?? "");
    }
}
