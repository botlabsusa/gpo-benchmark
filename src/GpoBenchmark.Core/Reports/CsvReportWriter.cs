using System.Globalization;
using System.Text;
using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Presentation;

namespace GpoBenchmark.Core.Reports;

public static class CsvReportWriter
{
    public static void Write(ScoreReport report, string path)
    {
        var pres = new ResultsPresentation(report);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ordered = new List<SettingRowVm>();
        foreach (var r in pres.DetailRows.Concat(pres.FullBaselineRows))
        {
            if (!seen.Add(r.Id)) continue;
            ordered.Add(r);
        }

        var sb = new StringBuilder();
        sb.AppendLine("Id,Setting,Category,Severity,Expected,Actual,Points,Status,GpoPath,RegistryKey,RegistryValue");
        foreach (var r in ordered)
        {
            sb.Append(Esc(r.Id)).Append(',')
              .Append(Esc(r.Setting)).Append(',')
              .Append(Esc(r.Category)).Append(',')
              .Append(Esc(r.Severity)).Append(',')
              .Append(Esc(r.Expected)).Append(',')
              .Append(Esc(r.Actual)).Append(',')
              .Append(r.Points?.ToString("0.#", CultureInfo.InvariantCulture) ?? "").Append(',')
              .Append(Esc(r.StatusLabel)).Append(',')
              .Append(Esc(r.GpoPath)).Append(',')
              .Append(Esc(r.RegistryKey)).Append(',')
              .Append(Esc(r.RegistryValue))
              .AppendLine();
        }
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    static string Esc(string? s)
    {
        s ??= "";
        if (s.Contains('"') || s.Contains(',') || s.Contains('\n') || s.Contains('\r'))
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }
}
