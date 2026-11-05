using GpoBenchmark.Core.Model;

namespace GpoBenchmark.Core.Reports;

/// <summary>Plain-language copy derived only from score, category, and severity — no invented facts.</summary>
public static class ReportNarrative
{
    public static string Verdict(double overall)
    {
        if (overall >= 85)
            return "This environment closely follows the Microsoft security baseline.";
        if (overall >= 60)
            return "This environment partially matches the Microsoft security baseline, with notable gaps.";
        if (overall >= 30)
            return "This environment falls well short of the Microsoft security baseline.";
        return "This environment has little of the Microsoft security baseline applied.";
    }

    public static string CategoryPlain(string? keyOrLabel) => (keyOrLabel ?? "").ToLowerInvariant() switch
    {
        "cred" or "credential protection" => "credential protection",
        "auth" or "authentication (ntlm/kerberos/ldap)" => "authentication hardening",
        "net" or "network protocols / smb" => "network protocol hardening",
        "exp" or "exploit / attack surface (asr, vbs)" => "exploit mitigations",
        "user" or "user/admin control (uac, smartscreen)" => "user and administrator controls",
        "rdp" or "remote access / rdp" => "remote access hardening",
        "data" or "data protection (bitlocker/usb)" => "data protection",
        "acct" or "account policy" => "account policy",
        _ => string.IsNullOrWhiteSpace(keyOrLabel) ? "security settings" : keyOrLabel.Trim()
    };

    /// <summary>One why-it-matters line from category + severity only.</summary>
    public static string WhyItMatters(SettingResult row)
    {
        var area = CategoryPlain(row.Category);
        return row.Status switch
        {
            CompareStatus.Missing or CompareStatus.Removed or CompareStatus.Disabled =>
                $"Microsoft baseline {area} is not applied for this setting.",
            CompareStatus.Different or CompareStatus.Weakened or CompareStatus.WithoutUefiLock =>
                $"This {area} setting is present but weaker than the Microsoft baseline.",
            CompareStatus.Stronger =>
                $"This {area} setting is stricter than the Microsoft baseline.",
            CompareStatus.Match or CompareStatus.MatchUnconfigured =>
                $"This {area} setting matches the Microsoft baseline.",
            CompareStatus.Unknown =>
                $"This {area} setting could not be fully read (often needs elevation).",
            _ => $"This {area} setting differs from the Microsoft baseline."
        };
    }


    /// <summary>One-line plain-English takeaway from computed category score and high-impact counts only.</summary>
    public static string CategoryTakeaway(string? labelOrKey, double score, int highImpactTotal, int matchingOrStronger, int fallingShort)
    {
        var area = CategoryPlain(labelOrKey);
        if (highImpactTotal <= 0)
            return $"Takeaway: No high-impact settings are scored in {area} for this baseline.";
        if (score >= 90)
            return $"Takeaway: {area} scores {score:0.#} of 100 — nearly at the Microsoft baseline ({matchingOrStronger} of {highImpactTotal} high-impact settings match or are stronger).";
        if (score >= 50)
            return $"Takeaway: {area} scores {score:0.#} of 100 — partial coverage ({matchingOrStronger} of {highImpactTotal} high-impact settings match or are stronger; {fallingShort} fall short).";
        if (score <= 0)
            return $"Takeaway: {area} scores 0 of 100 — none of the {highImpactTotal} high-impact baseline controls match Microsoft.";
        return $"Takeaway: {area} scores {score:0.#} of 100 — well below the Microsoft baseline ({matchingOrStronger} of {highImpactTotal} high-impact settings match or are stronger; {fallingShort} fall short).";
    }

    public static IEnumerable<SettingResult> TopRisks(ScoreReport report, int take = 6)
    {
        return report.HighImpactRows
            .Where(r => (r.Points is null || r.Points < 2) && r.Status is not CompareStatus.Unscored
                and not CompareStatus.Match and not CompareStatus.MatchUnconfigured and not CompareStatus.Stronger)
            .OrderBy(r => r.Points ?? 0)
            .ThenBy(r => r.Category)
            .ThenBy(r => r.Setting)
            .Take(take);
    }

    public static (int Pass, int NotConfigured, int Different, int Stronger) Breakdown(ScoreReport report)
    {
        int pass = 0, nc = 0, diff = 0, strong = 0;
        foreach (var r in report.FullBaselineRows)
        {
            switch (r.Status)
            {
                case CompareStatus.Match:
                case CompareStatus.MatchUnconfigured:
                    pass++; break;
                case CompareStatus.Missing:
                case CompareStatus.Removed:
                    nc++; break;
                case CompareStatus.Different:
                case CompareStatus.Weakened:
                case CompareStatus.WithoutUefiLock:
                case CompareStatus.Disabled:
                    diff++; break;
                case CompareStatus.Stronger:
                    strong++; break;
                default:
                    // Unknown / Extra / Unscored: count as not configured for breakdown honesty
                    if (r.Actual is null) nc++; else diff++;
                    break;
            }
        }
        // Stronger often appears only on high-impact scoring path
        if (strong == 0)
            strong = report.HighImpactRows.Count(r => r.Status == CompareStatus.Stronger);
        return (pass, nc, diff, strong);
    }
}
