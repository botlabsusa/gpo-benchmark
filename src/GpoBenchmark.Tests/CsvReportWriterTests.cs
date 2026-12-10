using System.Text;
using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Reports;

namespace GpoBenchmark.Tests;

public sealed class CsvReportWriterTests : IDisposable
{
    const string Header = "Id,Setting,Category,Severity,Expected,Actual,Points,Status,GpoPath,RegistryKey,RegistryValue";
    readonly string _path = Path.Combine(Path.GetTempPath(), "gpob-csv-" + Guid.NewGuid().ToString("N") + ".csv");

    public void Dispose() { try { File.Delete(_path); } catch { } }

    string[] WriteAndReadLines(ScoreReport report)
    {
        CsvReportWriter.Write(report, _path);
        return File.ReadAllText(_path, Encoding.UTF8).Split("\r\n", StringSplitOptions.None)
                   .SelectMany(l => l.Split('\n')).Where(l => l.Length > 0).ToArray();
    }

    [Fact]
    public void Write_OneHighImpactRow_WritesHeaderAndAllColumns()
    {
        var report = new ScoreReport
        {
            HighImpactRows =
            {
                new SettingResult
                {
                    Id = "r1", Setting = "Example setting", Category = "cred", Expected = "1", Actual = "0",
                    Points = 1, Status = CompareStatus.Weakened,
                    GpoPath = "Computer Configuration/Example", RegistryKey = @"HKLM\Software\Contoso\Test", RegistryValue = "Flag"
                }
            }
        };

        var lines = WriteAndReadLines(report);

        Assert.Equal(Header, lines[0]);
        Assert.Equal(2, lines.Length);
        Assert.Equal(@"r1,Example setting,cred,Medium,1,0,1,Weakened,Computer Configuration/Example,HKLM\Software\Contoso\Test,Flag", lines[1]);
    }

    [Fact]
    public void Write_FileStartsWithUtf8Bom()
    {
        CsvReportWriter.Write(new ScoreReport(), _path);
        var bytes = File.ReadAllBytes(_path);
        Assert.True(bytes.Length >= 3);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
    }

    [Fact]
    public void Write_EmptyReport_WritesHeaderOnly()
    {
        var lines = WriteAndReadLines(new ScoreReport());
        Assert.Equal(new[] { Header }, lines);
    }

    [Fact]
    public void Write_RowWithNullFields_WritesEmptyCells()
    {
        var report = new ScoreReport
        {
            HighImpactRows = { new SettingResult { Id = "r1", Status = CompareStatus.Unscored } }
        };
        var lines = WriteAndReadLines(report);
        Assert.Equal("r1,,,Unscored,,,,Unscored,,,", lines[1]);
    }

    [Fact]
    public void Write_MissingRowWithNoActual_ShowsNotConfiguredPlaceholder()
    {
        var report = new ScoreReport
        {
            HighImpactRows = { new SettingResult { Id = "r1", Setting = "S", Expected = "1", Points = 0, Status = CompareStatus.Missing } }
        };
        var lines = WriteAndReadLines(report);
        Assert.Contains("(not configured)", lines[1]);
        Assert.Contains("Not configured", lines[1]);
    }

    [Fact]
    public void Write_DuplicateIdsAcrossHighImpactAndFullBaseline_AreWrittenOnce_HighImpactWins()
    {
        var report = new ScoreReport
        {
            HighImpactRows = { new SettingResult { Id = "dup", Setting = "FromHighImpact", Status = CompareStatus.Match } },
            FullBaselineRows =
            {
                new SettingResult { Id = "DUP", Setting = "FromFullBaseline", Status = CompareStatus.Match },
                new SettingResult { Id = "other", Setting = "OnlyInFull", Status = CompareStatus.Match }
            }
        };
        var text = string.Join("\n", WriteAndReadLines(report));
        Assert.Contains("FromHighImpact", text);
        Assert.DoesNotContain("FromFullBaseline", text);
        Assert.Contains("OnlyInFull", text);
    }

    [Fact]
    public void Write_FieldsWithCommasQuotesAndNewlines_AreQuotedAndEscaped()
    {
        var report = new ScoreReport
        {
            HighImpactRows =
            {
                new SettingResult { Id = "r1", Setting = "Has, comma", Expected = "say \"hi\"", Actual = "line1\nline2", Status = CompareStatus.Different }
            }
        };
        CsvReportWriter.Write(report, _path);
        var text = File.ReadAllText(_path, Encoding.UTF8);
        Assert.Contains("\"Has, comma\"", text);
        Assert.Contains("\"say \"\"hi\"\"\"", text);
        Assert.Contains("\"line1\nline2\"", text);
    }

    [Fact]
    public void Write_FractionalPoints_UseInvariantCultureWithOneDecimal()
    {
        var old = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            var report = new ScoreReport
            {
                HighImpactRows = { new SettingResult { Id = "r1", Points = 1.5, Status = CompareStatus.WithoutUefiLock } }
            };
            var lines = WriteAndReadLines(report);
            Assert.Contains(",1.5,", lines[1]);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void Write_RowsAreWrittenHighImpactFirstThenRemainingFullBaselineRows()
    {
        var report = new ScoreReport
        {
            HighImpactRows = { new SettingResult { Id = "b", Setting = "B", Status = CompareStatus.Match } },
            FullBaselineRows = { new SettingResult { Id = "a", Setting = "A", Status = CompareStatus.Match } }
        };
        var lines = WriteAndReadLines(report);
        Assert.StartsWith("b,", lines[1]);
        Assert.StartsWith("a,", lines[2]);
    }
}
