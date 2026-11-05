using System.Globalization;
using System.Text;
using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Reports;

namespace GpoBenchmark.Core.Presentation;

/// <summary>
/// Shared results surface for GUI summary/detail and report writers.
/// Numbers come only from <see cref="ScoreReport"/> + <see cref="ReportNarrative"/>.
/// </summary>
public sealed class ResultsPresentation
{
    public ResultsPresentation(ScoreReport report)
    {
        Report = report ?? throw new ArgumentNullException(nameof(report));
        Breakdown = ReportNarrative.Breakdown(report);
        TopRisks = ReportNarrative.TopRisks(report).Select(SettingRowVm.From).ToList();
        CategoryBars = report.Categories.Where(c => c.Scored)
            .Select(c => new CategoryBarItem(
                c.Key,
                c.Label,
                c.Weight,
                report.CategoryScores.GetValueOrDefault(c.Key) ?? 0))
            .ToList();
        DetailRows = report.HighImpactRows.Select(SettingRowVm.From).ToList();
        // Full baseline also available for detail "all settings" mode
        FullBaselineRows = report.FullBaselineRows.Select(SettingRowVm.From).ToList();
    }

    public ScoreReport Report { get; }
    public double OverallScore => Report.OverallScore;
    public string Verdict => ReportNarrative.Verdict(Report.OverallScore);
    public string FormattedGeneratedAt => ReportTime.Format(Report.GeneratedAt);
    public (int Pass, int NotConfigured, int Different, int Stronger) Breakdown { get; }
    public IReadOnlyList<SettingRowVm> TopRisks { get; }
    public IReadOnlyList<CategoryBarItem> CategoryBars { get; }
    public IReadOnlyList<SettingRowVm> DetailRows { get; }
    public IReadOnlyList<SettingRowVm> FullBaselineRows { get; }

    public string FullMatchSummary =>
        $"Full baseline match: {Report.FullBaseline.Matched} of {Report.FullBaseline.Total} ({Report.FullBaseline.MatchPercent:0.0}%)";

    public static string DefaultExportBaseName(ScoreReport report)
    {
        var machine = Sanitize(Environment.MachineName);
        var baseline = Sanitize(report.BaselineId);
        var when = TimeZoneInfo.ConvertTime(report.GeneratedAt, TimeZoneInfo.Local);
        return $"{baseline}-{machine}-{when:yyyyMMdd-HHmm}";
    }

    public string DefaultExportBaseName() => DefaultExportBaseName(Report);

    public IEnumerable<SettingRowVm> FilterDetail(
        string? statusFilter,
        string? categoryFilter,
        string? severityFilter,
        string? search,
        bool useFullBaseline = false)
    {
        IEnumerable<SettingRowVm> rows = useFullBaseline ? FullBaselineRows : DetailRows;
        if (!string.IsNullOrWhiteSpace(statusFilter) && statusFilter is not "All")
            rows = rows.Where(r => string.Equals(r.StatusKey, statusFilter, StringComparison.OrdinalIgnoreCase)
                                   || string.Equals(r.StatusLabel, statusFilter, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(categoryFilter) && categoryFilter is not "All")
            rows = rows.Where(r => string.Equals(r.Category, categoryFilter, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(severityFilter) && severityFilter is not "All")
            rows = rows.Where(r => string.Equals(r.Severity, severityFilter, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            rows = rows.Where(r =>
                Contains(r.Setting, q) || Contains(r.Expected, q) || Contains(r.Actual, q)
                || Contains(r.GpoPath, q) || Contains(r.RegistryKey, q) || Contains(r.Id, q)
                || Contains(r.StatusLabel, q));
        }
        return rows;
    }

    static bool Contains(string? hay, string needle) =>
        !string.IsNullOrEmpty(hay) && hay.Contains(needle, StringComparison.OrdinalIgnoreCase);

    static string Sanitize(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
            sb.Append(char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '-');
        return sb.ToString().Trim('-');
    }
}

public sealed record CategoryBarItem(string Key, string Label, int Weight, double Score);

public sealed class SettingRowVm
{
    public string Id { get; init; } = "";
    public string Setting { get; init; } = "";
    public string Category { get; init; } = "";
    public string Severity { get; init; } = "";
    public string Expected { get; init; } = "";
    public string Actual { get; init; } = "";
    public double? Points { get; init; }
    public string StatusKey { get; init; } = "";
    public string StatusLabel { get; init; } = "";
    public string GpoPath { get; init; } = "";
    public string RegistryKey { get; init; } = "";
    public string RegistryValue { get; init; } = "";
    public string WhyItMatters { get; init; } = "";
    public string RegistryDisplay => string.IsNullOrEmpty(RegistryKey)
        ? ""
        : string.IsNullOrEmpty(RegistryValue) ? RegistryKey : $"{RegistryKey}\\{RegistryValue}";

    public static SettingRowVm From(SettingResult r) => new()
    {
        Id = r.Id,
        Setting = r.Setting ?? "",
        Category = r.Category ?? "",
        Severity = SeverityOf(r),
        Expected = r.Expected ?? "",
        Actual = StatusLabels.Actual(r.Actual, r.Status),
        Points = r.Points,
        StatusKey = r.Status.ToString(),
        StatusLabel = StatusLabels.For(r.Status),
        GpoPath = r.GpoPath ?? "",
        RegistryKey = r.RegistryKey ?? "",
        RegistryValue = r.RegistryValue ?? "",
        WhyItMatters = ReportNarrative.WhyItMatters(r)
    };

    /// <summary>Severity derived only from status / points — no invented catalog facts.</summary>
    public static string SeverityOf(SettingResult r) => r.Status switch
    {
        CompareStatus.Match or CompareStatus.MatchUnconfigured => "Match",
        CompareStatus.Stronger => "Stronger",
        CompareStatus.Missing or CompareStatus.Removed or CompareStatus.Disabled => "High",
        CompareStatus.Weakened or CompareStatus.Different or CompareStatus.WithoutUefiLock => "Medium",
        CompareStatus.Unknown => "Unknown",
        CompareStatus.Unscored => "Unscored",
        _ => "Other"
    };
}
