using GpoBenchmark.Core.Model;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace GpoBenchmark.Core.Reports;

public static class PdfReportWriter
{
    static PdfReportWriter()
    {
        // QuestPDF Community license — free for companies/individuals with under $1M USD annual revenue.
        // See https://www.questpdf.com/license/community.html. Exceeding that requires a Professional license.
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public static void Write(ScoreReport report, string path)
    {
        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Margin(40);
                page.Size(PageSizes.Letter);
                page.DefaultTextStyle(x => x.FontSize(9));
                page.Header().Column(col =>
                {
                    col.Item().Text("GPO Benchmark").FontSize(18).SemiBold();
                    col.Item().Text($"Baseline: {report.BaselineId}  ·  Candidate: {report.CandidateLabel}").FontColor(Colors.Grey.Darken2);
                    col.Item().Text($"Overall: {report.OverallScore:0.0} (MS = 100)   Full match: {report.FullBaseline.Matched}/{report.FullBaseline.Total} ({report.FullBaseline.MatchPercent:0.0}%)").SemiBold();
                });
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Item().Text("Category scores").SemiBold().FontSize(12);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.RelativeColumn(3); c.ConstantColumn(50); c.ConstantColumn(50); });
                        t.Header(h => { h.Cell().Text("Category").SemiBold(); h.Cell().Text("W").SemiBold(); h.Cell().Text("Score").SemiBold(); });
                        foreach (var c in report.Categories.Where(c => c.Scored))
                        {
                            var sc = report.CategoryScores.GetValueOrDefault(c.Key);
                            t.Cell().Text(c.Label);
                            t.Cell().Text(c.Weight.ToString());
                            t.Cell().Text(sc?.ToString("0.0") ?? "n/a");
                        }
                    });
                    col.Item().PaddingTop(12).Text("High-impact settings").SemiBold().FontSize(12);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(28); c.RelativeColumn(3); c.RelativeColumn(1);
                            c.RelativeColumn(1); c.RelativeColumn(1); c.ConstantColumn(36); c.RelativeColumn(1);
                        });
                        t.Header(h =>
                        {
                            foreach (var x in new[] { "#", "Setting", "Cat", "Expected", "Actual", "Pts", "Status" })
                                h.Cell().Text(x).SemiBold();
                        });
                        foreach (var r in report.HighImpactRows)
                        {
                            t.Cell().Text(r.Id);
                            t.Cell().Text(r.Setting ?? "");
                            t.Cell().Text(r.Category);
                            t.Cell().Text(r.Expected ?? "");
                            t.Cell().Text(r.Actual ?? "");
                            t.Cell().Text(r.Points?.ToString("0.#") ?? "—");
                            t.Cell().Text(r.Status.ToString());
                        }
                    });
                    col.Item().PaddingTop(16).Text(report.Attribution).FontSize(7).FontColor(Colors.Grey.Medium);
                    col.Item().Text("QuestPDF Community license. Points: 0/1/1.5/2/3; account policy excluded.").FontSize(7).FontColor(Colors.Grey.Medium);
                });
                page.Footer().AlignCenter().Text(t =>
                {
                    t.Span("Generated ");
                    t.Span(report.GeneratedAt.ToString("u"));
                    t.Span("  ·  page ");
                    t.CurrentPageNumber();
                });
            });
        }).GeneratePdf(path);
    }
}
