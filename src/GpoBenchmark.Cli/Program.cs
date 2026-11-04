using System.CommandLine;
using GpoBenchmark.Core.Compare;
using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Parsing;
using GpoBenchmark.Core.Reports;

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
    var ms = BaselineStore.Load(baseline);
    var cand = input.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(input)
        ? BaselineStore.LoadFromFile(input)
        : InputLoader.Load(input, label ?? Path.GetFileName(input.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
    var report = new ScoringEngine().Compare(ms, cand, label ?? cand.BaselineId);
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
    var ext = Path.GetExtension(outPath).ToLowerInvariant();
    switch (ext)
    {
        case ".html": case ".htm": HtmlReportWriter.Write(report, outPath); break;
        case ".pdf": PdfReportWriter.Write(report, outPath); break;
        case ".json": JsonReportWriter.Write(report, outPath); break;
        default: throw new InvalidOperationException("Unsupported --out extension; use .html, .pdf, or .json");
    }
    Console.WriteLine($"Overall {report.OverallScore:0.0}  full {report.FullBaseline.Matched}/{report.FullBaseline.Total} ({report.FullBaseline.MatchPercent:0.0}%)");
    Console.WriteLine($"Wrote {outPath}");
}, baselineOpt, inputOpt, outOpt, labelOpt);

var list = new Command("list-baselines", "List embedded Microsoft baselines");
list.SetHandler(() =>
{
    foreach (var id in BaselineStore.ListIds())
        Console.WriteLine(id);
});

var root = new RootCommand("GPO Benchmark — score GPO backups against Microsoft SCT baselines")
{
    compare, list
};
return await root.InvokeAsync(args);
