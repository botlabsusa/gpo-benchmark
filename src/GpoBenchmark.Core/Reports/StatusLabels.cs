using GpoBenchmark.Core.Model;

namespace GpoBenchmark.Core.Reports;

/// <summary>Human-readable labels for report status. Scoring enums unchanged.</summary>
public static class StatusLabels
{
    public static string For(CompareStatus status) => status switch
    {
        CompareStatus.Match => "Match",
        CompareStatus.MatchUnconfigured => "Match (not configured)",
        CompareStatus.Different => "Configured differently",
        CompareStatus.Missing => "Not configured",
        CompareStatus.Removed => "Removed / absent",
        CompareStatus.Weakened => "Weakened",
        CompareStatus.Stronger => "Stronger",
        CompareStatus.Disabled => "Disabled",
        CompareStatus.WithoutUefiLock => "Without UEFI lock",
        CompareStatus.Unscored => "Unscored",
        CompareStatus.Unknown => "Needs elevation / unknown",
        _ => status.ToString()
    };

    /// <summary>Display actual value; null Missing means policy not set on this machine.</summary>
    public static string Actual(string? actual, CompareStatus status)
    {
        if (!string.IsNullOrEmpty(actual)) return actual;
        return status switch
        {
            CompareStatus.Missing => "(not configured)",
            CompareStatus.Removed => "(absent)",
            CompareStatus.Unknown => "(needs elevation)",
            _ => ""
        };
    }
}
