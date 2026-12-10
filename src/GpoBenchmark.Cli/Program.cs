using System.CommandLine;
using System.Text;
using GpoBenchmark.Core.Compare;
using GpoBenchmark.Core.LocalScan;
using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Parsing;
using GpoBenchmark.Core.Reports;

try { Console.OutputEncoding = Encoding.UTF8; } catch { /* ignore */ }

var baselineOpt = new Option<string>("--baseline", "Bundled baseline id (e.g. win11-26h2-v2)") { IsRequired = true };
var inputOpt = new Option<string>("--input", "GPO backup folder, PolicyRules XML, gpresult XML, or rules JSON") { IsRequired = true };
var outOpt = new Option<string>("--out", "Output path (.html / .pdf / .json)") { IsRequired = true };
var labelOpt = new Option<string?>("--label", () => null, "Candidate label in the report");

var compare = new Command("compare", "Score an input against a bundled Microsoft baseline")
{
    baselineOpt, inputOpt, outOpt, labelOpt
};
compare.SetHandler((baseline, input, outPath, label) =>
{
    try
    {
        var ms = BaselineStore.Load(baseline);
        var cand = input.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(input)
            ? BaselineStore.LoadFromFile(input)
            : InputLoader.Load(input, label ?? Path.GetFileName(input.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
        var report = new ScoringEngine().Compare(ms, cand, label ?? cand.BaselineId);
        WriteReport(report, outPath);
        Console.WriteLine($"Overall {report.OverallScore:0.0}  full {report.FullBaseline.Matched}/{report.FullBaseline.Total} ({report.FullBaseline.MatchPercent:0.0}%)");
        Console.WriteLine($"Wrote {outPath}");
    }
    catch (Exception ex) when (UserInputErrors.IsUserInputError(ex))
    {
        Console.Error.WriteLine($"error: {ex.Message}");
        Environment.ExitCode = 2;
    }
}, baselineOpt, inputOpt, outOpt, labelOpt);

var list = new Command("list-baselines", "List embedded Microsoft baselines");
list.SetHandler(() =>
{
    foreach (var id in BaselineStore.ListIds())
        Console.WriteLine(id);
});

var scanBaseline = new Option<string>("--baseline", () => "win11-26h2-v2", "Bundled baseline id to scan against");
var scanOut = new Option<string>("--out", "Output directory for report.html / report.pdf / report.json") { IsRequired = true };
var rawDump = new Option<string?>(
    "--raw-dump",
    description: "Write raw collected outputs (registry TSV, secedit INF, auditpol CSV, WMI JSON). Optional DIR; bare flag defaults to <out>\\raw. Omit to skip.",
    parseArgument: result =>
    {
        // Bare --raw-dump → ""; --raw-dump DIR → DIR; absent → null (via default).
        if (result.Tokens.Count == 0)
            return string.Empty;
        return result.Tokens[0].Value;
    })
{
    Arity = ArgumentArity.ZeroOrOne
};

var scanLocal = new Command("scan-local", "Read-only local Windows scan against a bundled baseline (no policy changes)")
{
    scanBaseline, scanOut, rawDump
};
scanLocal.SetHandler(async (baseline, outDir, raw) =>
{
    ILocalScan scanner = OperatingSystem.IsWindows()
        ? new WindowsLocalScan()
        : new UnsupportedLocalScan();
    if (!scanner.IsSupported)
    {
        Console.Error.WriteLine("scan-local requires Windows.");
        Environment.ExitCode = 2;
        return;
    }

    var ms = BaselineStore.Load(baseline);
    Directory.CreateDirectory(outDir);
    string? rawDir = null;
    if (raw is not null) // flag present (bare → "" or explicit path)
    {
        rawDir = string.IsNullOrWhiteSpace(raw) ? Path.Combine(outDir, "raw") : raw;
        Directory.CreateDirectory(rawDir);
    }

    Console.WriteLine($"Scanning local effective settings vs {baseline} (elevated={WindowsLocalScan.IsProcessElevated()})...");
    var bundle = await scanner.ScanAgainstBaselineAsync(ms, new LocalScanOptions { RawDumpDirectory = rawDir });

    var report = new ScoringEngine().Compare(ms, bundle.Candidate, bundle.Candidate.BaselineId);
    var needsElevationCount = bundle.Checks.Count(c => c.NeedsElevation);
    // Annotate high-impact rows that need elevation when actual missing due to access
    var needsElev = bundle.Checks.Where(c => c.NeedsElevation).Select(c => c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
    foreach (var row in report.HighImpactRows)
    {
        if (needsElev.Contains(row.Id) && row.Actual is null && row.Status is CompareStatus.Missing or CompareStatus.Removed)
            row.Status = CompareStatus.Unknown; // surface as needs elevation in UI via Actual note
        if (needsElev.Contains(row.Id) && row.Actual is null)
            row.Actual = "(needs elevation)";
    }

    WriteReport(report, Path.Combine(outDir, "report.html"));
    WriteReport(report, Path.Combine(outDir, "report.pdf"));
    WriteReport(report, Path.Combine(outDir, "report.json"));

    // Also write a scan summary JSON
    var summaryPath = Path.Combine(outDir, "scan-summary.json");
    await File.WriteAllTextAsync(summaryPath, System.Text.Json.JsonSerializer.Serialize(new
    {
        bundle.IsElevated,
        bundle.HostName,
        bundle.UserName,
        bundle.CollectedAt,
        bundle.RegistryReadOk,
        bundle.RegistryMissing,
        bundle.RegistryNeedsElevation,
        bundle.SeceditOk,
        bundle.AuditOk,
        report.OverallScore,
        Full = report.FullBaseline,
        NeedsElevationCount = needsElevationCount,
        FullNotConfigured = report.FullBaseline.Missing,
        FullDifferent = report.FullBaseline.Different,
        Attribution = report.Attribution
    }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));

    Console.WriteLine($"Elevated: {bundle.IsElevated}");
    Console.WriteLine($"Registry OK={bundle.RegistryReadOk} notConfigured={bundle.RegistryMissing} registryNeedsElevation={bundle.RegistryNeedsElevation}");
    Console.WriteLine($"NeedsElevationCount={needsElevationCount}  Secedit mapped={bundle.SeceditOk}  Audit mapped={bundle.AuditOk}");
    Console.WriteLine($"Overall {report.OverallScore:0.0}  full {report.FullBaseline.Matched}/{report.FullBaseline.Total} (matched / notConfigured={report.FullBaseline.Missing} / different={report.FullBaseline.Different})");
    Console.WriteLine($"Reports -> {outDir}");
    if (rawDir is not null)
        Console.WriteLine($"Raw dump -> {rawDir}");
    if (!bundle.IsElevated && needsElevationCount > 0)
        Console.WriteLine("NOTE: Some checks need elevation. Re-run from an elevated prompt for a complete scan.");
}, scanBaseline, scanOut, rawDump);


var renderIn = new Option<string>("--from-json", "Existing report.json to re-render") { IsRequired = true };
var renderOut = new Option<string>("--out", "Output directory for report.html / report.pdf (and optional refreshed report.json)") { IsRequired = true };
var render = new Command("render-report", "Re-render HTML and PDF from an existing report.json (no re-scan)")
{
    renderIn, renderOut
};
render.SetHandler((fromJson, outDir) =>
{
    try
    {
        var report = JsonReportWriter.Load(fromJson);
        Directory.CreateDirectory(outDir);
        WriteReport(report, Path.Combine(outDir, "report.html"));
        WriteReport(report, Path.Combine(outDir, "report.pdf"));
        WriteReport(report, Path.Combine(outDir, "report.json"));
        Console.WriteLine($"Overall {report.OverallScore:0.0}  full {report.FullBaseline.Matched}/{report.FullBaseline.Total} ({report.FullBaseline.MatchPercent:0.0}%)");
        Console.WriteLine($"Wrote HTML/PDF/JSON -> {outDir}");
    }
    catch (Exception ex) when (UserInputErrors.IsUserInputError(ex))
    {
        Console.Error.WriteLine($"error: {ex.Message}");
        Environment.ExitCode = 2;
    }
}, renderIn, renderOut);

var root = new RootCommand("GPO Benchmark - score GPO backups / local scan against Microsoft SCT baselines")
{
    compare, list, scanLocal, render
};
// Handlers report failures through Environment.ExitCode; returning System.CommandLine's own result alone would hide it.
var exitCode = await root.InvokeAsync(args);
return exitCode != 0 ? exitCode : Environment.ExitCode;

static void WriteReport(ScoreReport report, string outPath)
{
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
    var ext = Path.GetExtension(outPath).ToLowerInvariant();
    switch (ext)
    {
        case ".html": case ".htm": HtmlReportWriter.Write(report, outPath); break;
        case ".pdf": PdfReportWriter.Write(report, outPath); break;
        case ".json": JsonReportWriter.Write(report, outPath); break;
        default: throw new InvalidOperationException("Unsupported output extension; use .html, .pdf, or .json");
    }
}
