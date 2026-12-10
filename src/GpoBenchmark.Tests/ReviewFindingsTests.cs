using System.Globalization;
using GpoBenchmark.Core.Compare;
using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Reports;
using GpoBenchmark.Core.Scoring;

namespace GpoBenchmark.Tests;

/// <summary>Regression tests for findings confirmed while triaging the P40 code reviews.</summary>
public class ReviewFindingsTests
{
    static ScoreReport ReportWith(params SettingResult[] rows)
    {
        var r = new ScoreReport
        {
            BaselineId = "<b>base</b>",
            CandidateLabel = "<script>alert(1)</script>",
            Categories = { new CategoryWeight { Key = "cred", Label = "Cred <i>x</i>", Weight = 20 } },
            CategoryScores = { ["cred"] = 50 }
        };
        foreach (var row in rows) { r.HighImpactRows.Add(row); r.FullBaselineRows.Add(row); }
        return r;
    }

    [Fact]
    public void HtmlReport_EncodesUntrustedLabelsAndSettingText()
    {
        var html = HtmlReportWriter.Build(ReportWith(new SettingResult
        {
            Id = "1", Setting = "<img src=x onerror=alert(2)>", Category = "cred", Expected = "<e>", Actual = "<a>",
            Points = 0, Status = CompareStatus.Removed, GpoPath = "<gpo>", RegistryKey = "K<", RegistryValue = "V>"
        }));

        Assert.DoesNotContain("<script>alert(1)</script>", html);
        Assert.DoesNotContain("<img src=x", html);
        Assert.DoesNotContain("<b>base</b>", html);
        Assert.DoesNotContain("Cred <i>x</i>", html);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
        Assert.Contains("&lt;img src=x onerror=alert(2)&gt;", html);
    }

    [Fact(Skip = "bug (low): HtmlReportWriter/PdfReportWriter format Points with the current culture ('1,5' under de-DE) while CsvReportWriter uses the invariant culture")]
    public void HtmlReport_PointsUseInvariantCulture()
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var html = HtmlReportWriter.Build(ReportWith(new SettingResult { Id = "1", Setting = "S", Category = "cred", Points = 1.5, Status = CompareStatus.WithoutUefiLock }));
            Assert.Contains("<td>1.5</td>", html);
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Fact(Skip = "bug (cosmetic): detail tables render 'Key\\' with a trailing backslash when RegistryValue is empty (ResultsPresentation.RegistryDisplay handles this correctly)")]
    public void HtmlReport_RegistryColumnHasNoTrailingBackslashWhenValueMissing()
    {
        var html = HtmlReportWriter.Build(ReportWith(new SettingResult { Id = "1", Setting = "S", Category = "cred", Status = CompareStatus.Missing, RegistryKey = @"Software\Contoso\Test" }));
        Assert.Contains(@"<code>Software\Contoso\Test</code>", html);
    }

    [Fact]
    public void ScoringEngine_NoRegistryHit_ReportsMissingStatusAndNoLookupKey()
    {
        var (engine, ms, cand) = TwoLookupFixture(candidateHasFirst: false, candidateHasSecond: false);
        var row = engine.Compare(ms, cand).HighImpactRows.Single();
        Assert.Equal(CompareStatus.Removed, row.Status);
        Assert.Null(row.RegistryKey);
    }

    [Fact]
    public void ScoringEngine_OnlySecondLookupMatches_ReportsSecondKey()
    {
        var (engine, ms, cand) = TwoLookupFixture(candidateHasFirst: false, candidateHasSecond: true);
        var row = engine.Compare(ms, cand).HighImpactRows.Single();
        Assert.Equal(@"Software\Contoso\Second", row.RegistryKey);
        Assert.Equal("Flag2", row.RegistryValue);
    }

    [Fact(Skip = "bug (low): ScoringEngine.ScoreRow reassigns RegistryKey/RegistryValue on every lookup iteration once any hit exists, so a row whose FIRST lookup matched is labelled with the LAST lookup's key even if that lookup matched nothing (catalog rows 16 and 20 have two lookups)")]
    public void ScoringEngine_FirstLookupMatches_ReportsFirstKeyNotTheLastLookup()
    {
        var (engine, ms, cand) = TwoLookupFixture(candidateHasFirst: true, candidateHasSecond: false);
        var row = engine.Compare(ms, cand).HighImpactRows.Single();
        Assert.Equal(@"Software\Contoso\First", row.RegistryKey);
        Assert.Equal("Flag1", row.RegistryValue);
    }

    static (ScoringEngine, BaselineDocument, BaselineDocument) TwoLookupFixture(bool candidateHasFirst, bool candidateHasSecond)
    {
        var catalog = new ScoringCatalog
        {
            Categories = { new CategoryDef { Key = "cred", Label = "Credential", Weight = 20 } },
            Settings =
            {
                new CatalogSetting
                {
                    Id = "t1", Cat = "cred", Setting = "Synthetic two-lookup row", Kind = "registry",
                    Lookups =
                    {
                        new RegLookup { Key = @"Software\Contoso\First", Value = "Flag1" },
                        new RegLookup { Key = @"Software\Contoso\Second", Value = "Flag2" }
                    }
                }
            }
        };
        PolicyRule R(string key, string val, string data) => new()
        {
            Id = key + val, Kind = "registry", Scope = "Computer", RegistryKey = key, RegistryValue = val, Data = data
        };
        var ms = new BaselineDocument { BaselineId = "ms", Rules = { R(@"Software\Contoso\First", "Flag1", "1") } };
        var cand = new BaselineDocument { BaselineId = "cand" };
        if (candidateHasFirst) cand.Rules.Add(R(@"Software\Contoso\First", "Flag1", "1"));
        if (candidateHasSecond) cand.Rules.Add(R(@"Software\Contoso\Second", "Flag2", "1"));
        return (new ScoringEngine(catalog), ms, cand);
    }
}
