using GpoBenchmark.Core.LocalScan;
using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Reports;
using GpoBenchmark.Core.Parsing;

namespace GpoBenchmark.Tests;

public class ParserTests
{
    static string Fix(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    [Fact]
    public void PregReader_reads_registry_pol_from_sct_sample_if_present()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var pols = Directory.Exists(Path.Combine(root, "baselines-src", "extracted"))
            ? Directory.GetFiles(Path.Combine(root, "baselines-src", "extracted"), "registry.pol", SearchOption.AllDirectories)
            : Array.Empty<string>();
        if (pols.Length == 0) return;
        var entries = PregReader.Read(pols[0]).ToList();
        Assert.NotEmpty(entries);
    }

    [Fact]
    public void Auditpol_csv_parser_fixture()
    {
        var map = WindowsLocalScan.ParseAuditpolCsv(File.ReadAllText(Fix("auditpol-r.csv")));
        Assert.Equal("Success and Failure", map["Credential Validation"]);
        Assert.Equal("Success", map["Logon"]);
    }

    [Fact]
    public void Auditpol_by_guid_maps_setting_value()
    {
        var csv = File.ReadAllText(Fix("sample-audit.csv"));
        var map = WindowsLocalScan.ParseAuditpolByGuid(csv);
        Assert.True(map.ContainsKey("{0cce923f-69ae-11d9-bed3-505054503030}"));
        Assert.Equal("3", map["{0cce923f-69ae-11d9-bed3-505054503030}"]);
    }

    [Fact]
    public void Secedit_inf_parser_fixture()
    {
        var map = WindowsLocalScan.ParseSeceditInf(File.ReadAllText(Fix("secedit-export.inf")));
        Assert.Equal("14", map["System Access:MinimumPasswordLength"]);
        Assert.Equal("*S-1-5-113", map["Privilege Rights:SeDenyNetworkLogonRight"]);
        Assert.True(map.ContainsKey("Registry Values:MACHINE\\System\\CurrentControlSet\\Control\\Lsa\\NoLMHash"));
    }

    [Fact]
    public void SplitReg_parses_hive_key_value()
    {
        var (hive, key, value) = WindowsLocalScan.SplitReg(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\Foo\Bar");
        Assert.Equal("HKLM", hive);
        Assert.Equal(@"SOFTWARE\Policies\Microsoft\Windows\Foo", key);
        Assert.Equal("Bar", value);
    }

    [Fact]
    public async Task UnsupportedLocalScan_reports_platform()
    {
        var scan = new UnsupportedLocalScan();
        Assert.False(scan.IsSupported);
        var r = await scan.ScanAgainstBaselineAsync(new Core.Model.BaselineDocument());
        Assert.Contains(r.Checks, c => c.Error != null && c.Error.Contains("Windows"));
    }

    [Fact]
    public void LocalScan_has_no_configure_or_setvalue_remediation_paths()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var scanCs = Path.Combine(root, "GpoBenchmark.Core", "LocalScan", "WindowsLocalScan.cs");
        Assert.True(File.Exists(scanCs), scanCs);
        var src = File.ReadAllText(scanCs);
        Assert.DoesNotContain("SetValue(", src);
        Assert.DoesNotContain("OpenSubKey(keyPath, writable: true)", src);
        Assert.Contains("writable: false", src);
        Assert.Contains("/export", src);
        // Must not invoke secedit configure as a process argument
        Assert.False(System.Text.RegularExpressions.Regex.IsMatch(src, @"Arguments\s*=\s*[^\n]*configure", System.Text.RegularExpressions.RegexOptions.IgnoreCase),
            "Found secedit/process Arguments containing configure");
        Assert.False(src.Contains("\"/configure", StringComparison.OrdinalIgnoreCase) || src.Contains("'/configure", StringComparison.OrdinalIgnoreCase),
            "Found quoted /configure argument");
    }

    [Fact]
    public void StatusLabels_separates_not_configured_from_different()
    {
        Assert.Equal("Not configured", StatusLabels.For(CompareStatus.Missing));
        Assert.Equal("Configured differently", StatusLabels.For(CompareStatus.Different));
        Assert.Equal("(not configured)", StatusLabels.Actual(null, CompareStatus.Missing));
        Assert.Equal("1", StatusLabels.Actual("1", CompareStatus.Different));
    }

    [Fact]
    public void FormatCheckError_prefers_error_over_empty_value()
    {
        var c = new LocalCheck { Value = "", Error = "exit 1: access denied", NeedsElevation = true };
        Assert.Equal("exit 1: access denied", WindowsLocalScan.FormatCheckError(c));
        var empty = new LocalCheck { Value = null, Error = null, NeedsElevation = true };
        Assert.Contains("needs elevation", WindowsLocalScan.FormatCheckError(empty));
    }

}
