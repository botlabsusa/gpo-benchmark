using System.Reflection;
using GpoBenchmark.Core.Model;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace GpoBenchmark.Core.Reports;

public static class PdfReportWriter
{
    static readonly string CText = "#0f172a";
    static readonly string CMuted = "#64748b";
    static readonly string CLine = "#e2e8f0";
    static readonly string CBad = "#dc2626";
    static readonly string CWarn = "#d97706";
    static readonly string CGood = "#16a34a";
    static readonly string CStrong = "#0891b2";
    static readonly string CAccent = "#2563eb";

    static PdfReportWriter()
    {
        // QuestPDF Community license — free for companies/individuals with under $1M USD annual revenue.
        // See https://www.questpdf.com/license/community.html. Exceeding that requires a Professional license.
        QuestPDF.Settings.License = LicenseType.Community;
        RegisterEmbeddedLatoFonts();
    }

    /// <summary>Register Lato faces shipped as embedded resources so a single-file EXE needs no LatoFont folder.</summary>
    static void RegisterEmbeddedLatoFonts()
    {
        try
        {
            var asm = typeof(PdfReportWriter).Assembly;
            var names = asm.GetManifestResourceNames()
                .Where(n => n.StartsWith("GpoBenchmark.Fonts.", StringComparison.Ordinal)
                            && n.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var registered = 0;
            foreach (var name in names)
            {
                using var s = asm.GetManifestResourceStream(name);
                if (s is null) continue;
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                ms.Position = 0;
                QuestPDF.Drawing.FontManager.RegisterFont(ms);
                registered++;
            }
            if (registered > 0)
            {
                // Portable single-file: do not depend on OS fonts next to the EXE.
                QuestPDF.Settings.UseEnvironmentFonts = false;
                QuestPDF.Settings.FontDiscoveryPaths.Clear();
            }
        }
        catch
        {
            // Fall back to QuestPDF defaults / system fonts
        }
    }

    /// <summary>True when at least one embedded Lato .ttf is present (for tests).</summary>
    public static bool HasEmbeddedLatoFonts()
    {
        var asm = typeof(PdfReportWriter).Assembly;
        return asm.GetManifestResourceNames()
            .Any(n => n.StartsWith("GpoBenchmark.Fonts.", StringComparison.Ordinal)
                      && n.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase));
    }

    public static void Write(ScoreReport report, string path)
    {
        var (pass, nc, diff, strong) = ReportNarrative.Breakdown(report);
        var risks = ReportNarrative.TopRisks(report).ToList();
        var scoredCats = report.Categories.Where(c => c.Scored).ToList();

        Document.Create(container =>
        {
            // 1 Cover
            container.Page(page =>
            {
                SlidePage(page);
                page.Content().AlignCenter().AlignMiddle().Column(col =>
                {
                    col.Item().AlignCenter().Text("SECURITY BASELINE COMPARISON")
                        .FontSize(11).FontColor(CMuted).LetterSpacing(0.08f);
                    col.Item().PaddingTop(8).AlignCenter().Text("Overall score")
                        .FontSize(26).SemiBold().FontColor(CText);
                    col.Item().PaddingTop(4).AlignCenter()
                        .Text($"Baseline {report.BaselineId}  ·  {report.CandidateLabel}  ·  {ReportTime.Format(report.GeneratedAt)}")
                        .FontSize(10).FontColor(CMuted);
                    col.Item().PaddingTop(18).AlignCenter().Width(240).Svg(SvgCharts.Gauge(report.OverallScore, size: 220));
                    col.Item().PaddingTop(16).AlignCenter().MaxWidth(520)
                        .Text(ReportNarrative.Verdict(report.OverallScore))
                        .FontSize(14).FontColor(CText).AlignCenter();
                });
                Footer(page, report);
            });

            // 2 Score vs baseline
            container.Page(page =>
            {
                SlidePage(page);
                page.Content().Column(col =>
                {
                    Kicker(col, "CATEGORIES");
                    col.Item().Text("Score vs Microsoft baseline (100)").FontSize(20).SemiBold().FontColor(CText);
                    col.Item().PaddingTop(6).Text("Each bar is this scan's category score (color by band). The tick marks baseline 100.")
                        .FontSize(10).FontColor(CMuted);
                    col.Item().PaddingTop(16).AlignCenter().Svg(SvgCharts.CategoryBars(report, width: 740, rowH: 44));
                });
                Footer(page, report);
            });

            // 3 What this means
            container.Page(page =>
            {
                SlidePage(page);
                page.Content().Column(col =>
                {
                    Kicker(col, "HOW TO READ THIS");
                    col.Item().Text("What this score means").FontSize(20).SemiBold().FontColor(CText);
                    col.Item().PaddingTop(8).Text("Each important setting earns points against the Microsoft Security Compliance Toolkit baseline:")
                        .FontSize(11).FontColor(CText);
                    col.Item().PaddingTop(14).Row(row =>
                    {
                        PointCard(row, "0", CBad, "Removed or not configured — baseline control is absent");
                        PointCard(row, "1", CWarn, "Weakened — present but below Microsoft's recommendation");
                        PointCard(row, "2", CAccent, "Matches Microsoft — same posture as the baseline");
                        PointCard(row, "3", CStrong, "Stronger — stricter than Microsoft");
                    });
                    col.Item().PaddingTop(16).Text("Category scores weight those settings (for example credential protection weighs more than data protection). The overall score is a weighted blend scaled so Microsoft's own baseline scores 100. Account policy is listed but not scored.")
                        .FontSize(10).FontColor(CText);
                    col.Item().PaddingTop(8).Text("Not configured means the setting was absent on this machine (common when no baseline GPO is applied). Configured differently means a value was present but did not match Microsoft.")
                        .FontSize(10).FontColor(CMuted);
                });
                Footer(page, report);
            });

            // 4 Top risks
            container.Page(page =>
            {
                SlidePage(page);
                page.Content().Column(col =>
                {
                    Kicker(col, "PRIORITIES");
                    col.Item().Text("Top risks").FontSize(20).SemiBold().FontColor(CText);
                    col.Item().PaddingTop(4).Text("Largest high-impact gaps. Explanations use only category and severity — no unverified claims.")
                        .FontSize(10).FontColor(CMuted);
                    if (risks.Count == 0)
                    {
                        col.Item().PaddingTop(12).Text("No high-impact gaps below a Microsoft match were found.")
                            .FontSize(11);
                    }
                    else
                    {
                        foreach (var r in risks)
                        {
                            var pillColor = r.Points is 0 or null ? CBad : CWarn;
                            col.Item().PaddingTop(5).Border(1).BorderColor(CLine).Padding(6).Column(c =>
                            {
                                c.Item().Row(row =>
                                {
                                    row.ConstantItem(100).Background(pillColor).Padding(2).AlignCenter()
                                        .Text(StatusLabels.For(r.Status)).FontSize(7).FontColor("#ffffff");
                                    row.RelativeItem().PaddingLeft(8).AlignMiddle()
                                        .Text(r.Setting ?? "").FontSize(10).SemiBold().FontColor(CText);
                                });
                                c.Item().PaddingTop(2).Text(ReportNarrative.WhyItMatters(r))
                                    .FontSize(8).FontColor(CMuted);
                            });
                        }
                    }
                });
                Footer(page, report);
            });

            // 5 Donut breakdown
            container.Page(page =>
            {
                SlidePage(page);
                page.Content().Column(col =>
                {
                    Kicker(col, "COVERAGE");
                    col.Item().Text("Pass / not configured / different / stronger").FontSize(20).SemiBold().FontColor(CText);
                    col.Item().PaddingTop(16).Row(row =>
                    {
                        row.ConstantItem(220).AlignMiddle().Svg(SvgCharts.Donut(pass, nc, diff, strong, size: 200));
                        row.RelativeItem().PaddingLeft(24).AlignMiddle().Column(leg =>
                        {
                            LegendRow(leg, CGood, "Pass (matches Microsoft)", pass);
                            LegendRow(leg, CBad, "Not configured", nc);
                            LegendRow(leg, CWarn, "Configured differently", diff);
                            LegendRow(leg, CStrong, "Stronger than Microsoft", strong);
                            leg.Item().PaddingTop(14)
                                .Text($"Full baseline match: {report.FullBaseline.Matched} of {report.FullBaseline.Total} settings ({report.FullBaseline.MatchPercent:0.0}%).")
                                .FontSize(12).SemiBold().FontColor(CText);
                        });
                    });
                });
                Footer(page, report);
            });

            // 6 Per-category pages
            foreach (var c in scoredCats)
            {
                var score = report.CategoryScores.GetValueOrDefault(c.Key) ?? 0;
                var catRows = report.HighImpactRows
                    .Where(r => string.Equals(r.Category, c.Key, StringComparison.OrdinalIgnoreCase)).ToList();
                var gaps = catRows.Where(r => r.Points is null || r.Points < 2)
                    .OrderBy(r => r.Points ?? 0).Take(5).ToList();
                var matches = catRows.Count(r => r.Status is CompareStatus.Match or CompareStatus.MatchUnconfigured or CompareStatus.Stronger);

                container.Page(page =>
                {
                    SlidePage(page);
                    page.Content().Column(col =>
                    {
                        Kicker(col, $"CATEGORY  ·  WEIGHT {c.Weight}");
                        col.Item().Text(c.Label).FontSize(20).SemiBold().FontColor(CText);
                        col.Item().PaddingTop(10).Svg(SvgCharts.MiniCategoryBar(score, width: 360, height: 28));
                        col.Item().PaddingTop(8)
                            .Text($"Score {score:0.#} vs baseline 100. High-impact settings in this category: {catRows.Count} ({matches} matching or stronger).")
                            .FontSize(10).FontColor(CMuted);
                        col.Item().PaddingTop(14).Text("Key findings").FontSize(13).SemiBold().FontColor(CText);
                        if (gaps.Count == 0)
                        {
                            col.Item().PaddingTop(6).Text("No high-impact gaps below a Microsoft match in this category.")
                                .FontSize(10);
                        }
                        else
                        {
                            foreach (var g in gaps)
                            {
                                col.Item().PaddingTop(6).Text(t =>
                                {
                                    t.Span((g.Setting ?? "") + " — ").SemiBold().FontSize(10).FontColor(CText);
                                    t.Span(ReportNarrative.WhyItMatters(g)).FontSize(10).FontColor(CMuted);
                                });
                            }
                        }
                        var fallingShort = catRows.Count(r => r.Points is null || r.Points < 2);
                        col.Item().PaddingTop(24).Border(1).BorderColor(CLine).Background("#f8fafc").Padding(14).Column(box =>
                        {
                            box.Item().Text("TAKEAWAY").FontSize(9).FontColor(CMuted).LetterSpacing(0.05f);
                            box.Item().PaddingTop(4)
                                .Text(ReportNarrative.CategoryTakeaway(c.Label, score, catRows.Count, matches, fallingShort))
                                .FontSize(12).FontColor(CText);
                        });
                    });
                    Footer(page, report);
                });
            }

            // 7 Appendix high-impact
            container.Page(page =>
            {
                SlidePage(page, compact: true);
                page.Content().Column(col =>
                {
                    Kicker(col, "APPENDIX");
                    col.Item().Text("High-impact settings (detail)").FontSize(16).SemiBold().FontColor(CText);
                    col.Item().PaddingTop(8);
                    DetailTable(col, report.HighImpactRows);
                });
                Footer(page, report);
            });

            // Appendix full baseline (may paginate via table)
            container.Page(page =>
            {
                SlidePage(page, compact: true);
                page.Content().Column(col =>
                {
                    Kicker(col, "APPENDIX");
                    col.Item().Text("Full baseline settings (detail)").FontSize(16).SemiBold().FontColor(CText);
                    col.Item().PaddingTop(4)
                        .Text($"{report.FullBaselineRows.Count} settings compared.")
                        .FontSize(9).FontColor(CMuted);
                    col.Item().PaddingTop(6);
                    DetailTable(col, report.FullBaselineRows, tiny: true);
                    col.Item().PaddingTop(10).Text(report.Attribution).FontSize(7).FontColor(CMuted);
                    col.Item().Text("Offline report — charts are embedded SVG. Not affiliated with or endorsed by Microsoft.")
                        .FontSize(7).FontColor(CMuted);
                });
                Footer(page, report);
            });
        }).GeneratePdf(path);
    }

    static void SlidePage(PageDescriptor page, bool compact = false)
    {
        page.Size(PageSizes.Letter.Landscape());
        page.MarginVertical(compact ? 28 : 36);
        page.MarginHorizontal(compact ? 32 : 44);
        page.DefaultTextStyle(x => x.FontFamily("Lato").FontSize(10).FontColor(CText));
        page.Background().Background("#ffffff");
    }

    static void Footer(PageDescriptor page, ScoreReport report)
    {
        page.Footer().AlignCenter().Text(t =>
        {
            t.DefaultTextStyle(x => x.FontFamily("Lato").FontSize(8).FontColor(CMuted));
            t.Span("Generated ");
            t.Span(ReportTime.Format(report.GeneratedAt));
            t.Span("  ·  page ");
            t.CurrentPageNumber();
            t.Span(" / ");
            t.TotalPages();
        });
    }

    static void Kicker(ColumnDescriptor col, string text) =>
        col.Item().PaddingBottom(4).Text(text).FontSize(9).FontColor(CMuted).LetterSpacing(0.06f);

    static void PointCard(RowDescriptor row, string n, string color, string label)
    {
        row.RelativeItem().PaddingRight(8).Border(1).BorderColor(CLine).Padding(10).Column(c =>
        {
            c.Item().Text(n).FontSize(22).SemiBold().FontColor(color);
            c.Item().PaddingTop(4).Text(label).FontSize(8).FontColor(CMuted);
        });
    }

    static void LegendRow(ColumnDescriptor col, string color, string label, int n)
    {
        col.Item().PaddingVertical(4).Row(row =>
        {
            row.ConstantItem(12).Height(12).Background(color);
            row.RelativeItem().PaddingLeft(8).AlignMiddle().Text(label).FontSize(11).FontColor(CText);
            row.ConstantItem(40).AlignRight().AlignMiddle().Text(n.ToString()).FontSize(11).SemiBold().FontColor(CText);
        });
    }

    static void DetailTable(ColumnDescriptor col, IEnumerable<SettingResult> rows, bool tiny = false)
    {
        var fs = tiny ? 6.5f : 7.5f;
        col.Item().Table(t =>
        {
            t.ColumnsDefinition(c =>
            {
                c.ConstantColumn(28);
                c.RelativeColumn(2.4f);
                c.ConstantColumn(36);
                c.RelativeColumn(1.2f);
                c.RelativeColumn(1.2f);
                c.ConstantColumn(28);
                c.ConstantColumn(72);
                c.RelativeColumn(2.2f);
            });
            t.Header(h =>
            {
                foreach (var x in new[] { "#", "Setting", "Cat", "Expected", "Actual", "Pts", "Status", "GPO / registry" })
                    h.Cell().Background("#f8fafc").Padding(3).Text(x).FontSize(fs).SemiBold().FontColor(CMuted);
            });
            foreach (var r in rows)
            {
                var reg = "";
                if (!string.IsNullOrEmpty(r.GpoPath) && !string.IsNullOrEmpty(r.RegistryKey))
                    reg = $"{r.GpoPath} | {r.RegistryKey}\\{r.RegistryValue}";
                else if (!string.IsNullOrEmpty(r.RegistryKey))
                    reg = $"{r.RegistryKey}\\{r.RegistryValue}";
                else
                    reg = r.GpoPath ?? "";

                Cell(t, r.Id, fs);
                Cell(t, r.Setting ?? "", fs);
                Cell(t, r.Category ?? "", fs);
                Cell(t, r.Expected ?? "", fs);
                Cell(t, StatusLabels.Actual(r.Actual, r.Status), fs);
                Cell(t, r.Points?.ToString("0.#") ?? "-", fs);
                Cell(t, StatusLabels.For(r.Status), fs);
                Cell(t, reg, fs);
            }
        });
    }

    static void Cell(TableDescriptor t, string text, float fs) =>
        t.Cell().BorderBottom(0.5f).BorderColor(CLine).Padding(2).Text(text).FontSize(fs).FontColor(CText);
}
