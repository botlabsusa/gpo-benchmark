using System.IO;

using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Reports;

namespace GpoBenchmark.Tests;

public class BaselineDisplayNameTests
{
    [Fact]
    public void DisplayNameFor_known_baselines_are_friendly()
    {
        Assert.Equal("Windows 11 26H2 (v2) — Microsoft SCT", BaselineStore.DisplayNameFor("win11-26h2-v2"));
        Assert.Contains("Server 2025", BaselineStore.DisplayNameFor("server-2025-2602"));
        Assert.Contains("Edge v151", BaselineStore.DisplayNameFor("edge-v151"));
    }

    [Fact]
    public void Every_embedded_baseline_has_a_display_name()
    {
        foreach (var id in BaselineStore.ListIds())
        {
            var name = BaselineStore.DisplayNameFor(id);
            Assert.False(string.IsNullOrWhiteSpace(name));
            Assert.Contains("Microsoft SCT", name);
        }
    }
}

public class JsonReportWriterLoadTests
{
    [Fact]
    public void LoadFromJson_round_trips_minimal_report()
    {
        var report = new ScoreReport
        {
            BaselineId = "win11-26h2-v2",
            CandidateLabel = "fixture",
            OverallScore = 17.4,
            FullBaseline = new FullBaselineMatch { Total = 1, Matched = 0, Missing = 1, Different = 0, MatchPercent = 0 }
        };
        var json = System.Text.Json.JsonSerializer.Serialize(report, JsonReportWriter.Options);
        var loaded = JsonReportWriter.LoadFromJson(json, "unit");
        Assert.Equal(17.4, loaded.OverallScore);
        Assert.Equal("win11-26h2-v2", loaded.BaselineId);
    }
}

public class PdfEmbeddedFontTests
{
    [Fact]
    public void HasEmbeddedLatoFonts_is_true()
    {
        Assert.True(PdfReportWriter.HasEmbeddedLatoFonts());
    }

    [Fact]
    public void Write_pdf_uses_only_embedded_fonts_no_sibling_LatoFont_folder()
    {
        // Ensure we are not relying on a sibling LatoFont directory next to the test host.
        var baseDir = AppContext.BaseDirectory;
        var sibling = Path.Combine(baseDir, "LatoFont");
        if (Directory.Exists(sibling))
            Directory.Delete(sibling, recursive: true);

        var report = new ScoreReport
        {
            BaselineId = "win11-26h2-v2",
            CandidateLabel = "embedded-font-test",
            OverallScore = 17.4,
            FullBaseline = new FullBaselineMatch { Total = 426, Matched = 41, Missing = 353, Different = 32, MatchPercent = 9.6 },
            Attribution = "Test"
        };
        var path = Path.Combine(Path.GetTempPath(), "gpobench-embed-font-" + Guid.NewGuid().ToString("N") + ".pdf");
        try
        {
            PdfReportWriter.Write(report, path);
            Assert.True(File.Exists(path));
            Assert.True(new FileInfo(path).Length > 1000);
        }
        finally
        {
            try { File.Delete(path); } catch { /* ignore */ }
        }
    }
}
