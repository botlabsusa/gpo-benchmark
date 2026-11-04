using GpoBenchmark.Core.LocalScan;
using GpoBenchmark.Core.Parsing;

namespace GpoBenchmark.Tests;

public class ParserTests
{
    static string Fix(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    [Fact]
    public void PregReader_reads_registry_pol_from_sct_sample_if_present()
    {
        // Prefer a known extracted SCT GPO if available on the box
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
        var r = await scan.RunAsync(Array.Empty<string>());
        Assert.Contains(r.Checks, c => c.Error != null && c.Error.Contains("Windows"));
    }
}
