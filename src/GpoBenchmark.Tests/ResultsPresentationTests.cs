using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Presentation;
using GpoBenchmark.Core.Reports;

namespace GpoBenchmark.Tests;

public class ResultsPresentationTests
{
    static ScoreReport SampleReport()
    {
        return new ScoreReport
        {
            BaselineId = "win11-26h2-v2",
            CandidateLabel = "TEST-PC",
            GeneratedAt = new DateTimeOffset(2026, 11, 4, 12, 0, 0, TimeSpan.FromHours(-6)),
            OverallScore = 17.4,
            Categories =
            {
                new CategoryWeight { Key = "cred", Label = "Credential protection", Weight = 20, Scored = true },
                new CategoryWeight { Key = "auth", Label = "Authentication", Weight = 15, Scored = true },
                new CategoryWeight { Key = "acct", Label = "Account policy", Weight = 0, Scored = false }
            },
            CategoryScores =
            {
                ["cred"] = 10,
                ["auth"] = 40
            },
            HighImpactRows =
            {
                new SettingResult
                {
                    Id = "1", Setting = "UAC Admin Approval Mode", Category = "user",
                    Expected = "2", Actual = null, Points = 0, Status = CompareStatus.Missing,
                    GpoPath = "Computer Configuration/...", RegistryKey = "HKLM\\Software\\...", RegistryValue = "TypeOfAdminApprovalMode"
                },
                new SettingResult
                {
                    Id = "2", Setting = "SMB signing", Category = "net",
                    Expected = "1", Actual = "1", Points = 2, Status = CompareStatus.Match
                },
                new SettingResult
                {
                    Id = "3", Setting = "NTLM restrict", Category = "auth",
                    Expected = "2", Actual = "1", Points = 1, Status = CompareStatus.Weakened
                },
                new SettingResult
                {
                    Id = "4", Setting = "Extra lock", Category = "cred",
                    Expected = "1", Actual = "1", Points = 3, Status = CompareStatus.Stronger
                }
            },
            FullBaselineRows =
            {
                new SettingResult { Id = "1", Setting = "UAC Admin Approval Mode", Category = "user", Status = CompareStatus.Missing, Expected = "2" },
                new SettingResult { Id = "2", Setting = "SMB signing", Category = "net", Status = CompareStatus.Match, Expected = "1", Actual = "1" },
                new SettingResult { Id = "3", Setting = "NTLM restrict", Category = "auth", Status = CompareStatus.Weakened, Expected = "2", Actual = "1" },
                new SettingResult { Id = "4", Setting = "Extra lock", Category = "cred", Status = CompareStatus.Stronger, Expected = "1", Actual = "1" },
                new SettingResult { Id = "5", Setting = "Other missing", Category = "exp", Status = CompareStatus.Missing }
            },
            FullBaseline = new FullBaselineMatch { Total = 5, Matched = 1, Missing = 2, Different = 1, MatchPercent = 20 }
        };
    }

    [Fact]
    public void Presentation_mirrors_narrative_breakdown_and_top_risks()
    {
        var report = SampleReport();
        var pres = new ResultsPresentation(report);

        Assert.Equal(17.4, pres.OverallScore);
        Assert.Equal(ReportNarrative.Verdict(17.4), pres.Verdict);

        var expectedBd = ReportNarrative.Breakdown(report);
        Assert.Equal(expectedBd, pres.Breakdown);

        var expectedRisks = ReportNarrative.TopRisks(report).Select(r => r.Id).ToList();
        Assert.Equal(expectedRisks, pres.TopRisks.Select(r => r.Id).ToList());
        Assert.Contains(pres.TopRisks, r => r.WhyItMatters.Contains("not applied", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Category_bars_only_include_scored_categories()
    {
        var pres = new ResultsPresentation(SampleReport());
        Assert.Equal(2, pres.CategoryBars.Count);
        Assert.DoesNotContain(pres.CategoryBars, c => c.Key == "acct");
        Assert.Equal(10, pres.CategoryBars.First(c => c.Key == "cred").Score);
    }

    [Fact]
    public void Filter_by_status_severity_search()
    {
        var pres = new ResultsPresentation(SampleReport());
        var high = pres.FilterDetail(null, null, "High", null).ToList();
        Assert.Contains(high, r => r.Id == "1");
        Assert.DoesNotContain(high, r => r.Id == "2");

        var missing = pres.FilterDetail("Missing", null, null, null).ToList();
        Assert.All(missing, r => Assert.Equal("Missing", r.StatusKey));

        var search = pres.FilterDetail(null, null, null, "SMB").ToList();
        Assert.Single(search);
        Assert.Equal("2", search[0].Id);
    }

    [Fact]
    public void Default_export_base_name_uses_baseline_machine_date()
    {
        var report = SampleReport();
        var name = ResultsPresentation.DefaultExportBaseName(report);
        Assert.Contains("win11-26h2-v2", name);
        Assert.Contains("20261104", name);
        Assert.DoesNotContain(" ", name);
    }

    [Fact]
    public void Csv_writer_emits_header_and_rows()
    {
        var report = SampleReport();
        var path = Path.Combine(Path.GetTempPath(), "gpobench-test-" + Guid.NewGuid().ToString("N") + ".csv");
        try
        {
            CsvReportWriter.Write(report, path);
            var lines = File.ReadAllLines(path);
            Assert.StartsWith("Id,Setting,Category,Severity", lines[0]);
            Assert.True(lines.Length >= 6); // header + 5 unique ids
            Assert.Contains(lines, l => l.StartsWith("1,"));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Severity_mapping_matches_status_bands()
    {
        Assert.Equal("High", SettingRowVm.SeverityOf(new SettingResult { Status = CompareStatus.Missing }));
        Assert.Equal("Medium", SettingRowVm.SeverityOf(new SettingResult { Status = CompareStatus.Weakened }));
        Assert.Equal("Match", SettingRowVm.SeverityOf(new SettingResult { Status = CompareStatus.Match }));
        Assert.Equal("Stronger", SettingRowVm.SeverityOf(new SettingResult { Status = CompareStatus.Stronger }));
    }
}
