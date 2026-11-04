using GpoBenchmark.Core.Compare;
using GpoBenchmark.Core.Model;

namespace GpoBenchmark.Tests;

public class ScoringParityTests
{
    static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PLAN.md")) && Directory.Exists(Path.Combine(dir.FullName, "rules")))
                return dir.FullName;
            dir = dir.Parent;
        }
        // bin/Debug/net8.0 -> ../../../../..
        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
    }

    [Fact]
    public void Microsoft_26H2_v2_vs_self_scores_100_and_full_match()
    {
        var ms = BaselineStore.Load("win11-26h2-v2");
        Assert.Equal(426, ms.Rules.Count);
        var report = new ScoringEngine().Compare(ms, ms, "self");
        Assert.Equal(100.0, report.OverallScore);
        Assert.Equal(426, report.FullBaseline.Total);
        Assert.Equal(426, report.FullBaseline.Matched);
        Assert.Equal(0, report.FullBaseline.Missing);
        Assert.Equal(0, report.FullBaseline.Different);
        Assert.Equal(100.0, report.FullBaseline.MatchPercent);
        foreach (var (k, v) in report.CategoryScores)
            if (v.HasValue) Assert.Equal(100.0, v.Value);
    }

    [Fact]
    public void Private_modern_matches_python_prototype_within_tolerance()
    {
        var root = RepoRoot();
        var path = Path.Combine(root, "_private_test", "private-modern-test.json");
        if (!File.Exists(path)) return; // optional when private fixtures absent
        var expected = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "_private_test", "score-modern.json")));
        var ms = BaselineStore.Load("win11-26h2-v2");
        var cand = BaselineStore.LoadFromFile(path);
        var report = new ScoringEngine().Compare(ms, cand, "modern");
        var expOverall = expected.RootElement.GetProperty("high_impact").GetProperty("overall").GetDouble();
        Assert.Equal(expOverall, report.OverallScore, 1);
        var full = expected.RootElement.GetProperty("full_baseline_match");
        Assert.Equal(full.GetProperty("matched").GetInt32(), report.FullBaseline.Matched);
        Assert.Equal(full.GetProperty("total").GetInt32(), report.FullBaseline.Total);
    }

    [Fact]
    public void Private_legacy_matches_python_prototype_within_tolerance()
    {
        var root = RepoRoot();
        var path = Path.Combine(root, "_private_test", "private-legacy-test.json");
        if (!File.Exists(path)) return;
        var expected = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "_private_test", "score-legacy.json")));
        var ms = BaselineStore.Load("win11-26h2-v2");
        var cand = BaselineStore.LoadFromFile(path);
        var report = new ScoringEngine().Compare(ms, cand, "legacy");
        var expOverall = expected.RootElement.GetProperty("high_impact").GetProperty("overall").GetDouble();
        Assert.Equal(expOverall, report.OverallScore, 1);
    }

    [Fact]
    public void Bundled_baselines_are_public_microsoft_only()
    {
        var ids = BaselineStore.ListIds();
        Assert.Contains("win11-26h2-v2", ids);
        Assert.Contains("win11-25h2", ids);
        Assert.DoesNotContain(ids, id => id.Contains("onprem", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(ids, id => id.Contains("legacy", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(ids, id => id.Contains("modern", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(ids, id => id.Contains("botlab", StringComparison.OrdinalIgnoreCase));
        foreach (var id in ids)
        {
            var doc = BaselineStore.Load(id);
            var blob = System.Text.Json.JsonSerializer.Serialize(doc);
            Assert.DoesNotContain("OnPrem", blob, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Botlab", blob, StringComparison.OrdinalIgnoreCase);
        }
    }
}
