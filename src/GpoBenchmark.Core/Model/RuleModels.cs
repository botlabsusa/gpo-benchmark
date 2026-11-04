namespace GpoBenchmark.Core.Model;

public sealed class BaselineDocument
{
    public string BaselineId { get; set; } = "";
    public List<SourceInfo> Sources { get; set; } = new();
    public BaselineSummary Summary { get; set; } = new();
    public List<PolicyRule> Rules { get; set; } = new();
}

public sealed class SourceInfo
{
    public string Type { get; set; } = "";
    public string? BaselineId { get; set; }
    public string? Path { get; set; }
}

public sealed class BaselineSummary
{
    public int Total { get; set; }
    public Dictionary<string, int> ByKind { get; set; } = new();
    public int GpoCount { get; set; }
    public List<string> Gpos { get; set; } = new();
}

public sealed class PolicyRule
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = ""; // registry | secedit | secedit_registry | audit
    public string Scope { get; set; } = ""; // Computer | User
    public string? SettingName { get; set; }
    public string? GpoPath { get; set; }
    public string? RegistryKey { get; set; }
    public string? RegistryValue { get; set; }
    public string? RegistryType { get; set; }
    public string? Data { get; set; }
    public string? SeceditSection { get; set; }
    public string? SeceditItem { get; set; }
    public string? AuditGuid { get; set; }
    public string? AuditName { get; set; }
    public string? SourceGpo { get; set; }
    public string? SourceFile { get; set; }
}

public enum CompareStatus
{
    Match,
    Different,
    Missing,
    Extra,
    Stronger,
    Weakened,
    Removed,
    Disabled,
    WithoutUefiLock,
    MatchUnconfigured,
    Unscored,
    Unknown
}

public sealed class SettingResult
{
    public string Id { get; set; } = "";
    public string? Setting { get; set; }
    public string Category { get; set; } = "";
    public string? GpoPath { get; set; }
    public string? RegistryKey { get; set; }
    public string? RegistryValue { get; set; }
    public string? Expected { get; set; }
    public string? Actual { get; set; }
    public double? Points { get; set; }
    public CompareStatus Status { get; set; }
    public string Kind { get; set; } = "high_impact"; // high_impact | full_baseline
    public string? SourceGpo { get; set; }
}

public sealed class ScoreReport
{
    public string BaselineId { get; set; } = "";
    public string CandidateLabel { get; set; } = "";
    public DateTimeOffset GeneratedAt { get; set; } = DateTimeOffset.UtcNow;
    public double OverallScore { get; set; }
    public Dictionary<string, double?> CategoryScores { get; set; } = new();
    public List<CategoryWeight> Categories { get; set; } = new();
    public List<SettingResult> HighImpactRows { get; set; } = new();
    public FullBaselineMatch FullBaseline { get; set; } = new();
    public List<SettingResult> FullBaselineRows { get; set; } = new();
    public List<string> CandidateGpos { get; set; } = new();
    public List<string> BaselineGpos { get; set; } = new();
    public string Attribution { get; set; } =
        "Baselines derived from Microsoft Security Compliance Toolkit (Download Center id 55319). Not affiliated with or endorsed by Microsoft.";
}

public sealed class FullBaselineMatch
{
    public int Total { get; set; }
    public int Matched { get; set; }
    public int Missing { get; set; }
    public int Different { get; set; }
    public double MatchPercent { get; set; }
}

public sealed class CategoryWeight
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public int Weight { get; set; }
    public bool Scored { get; set; } = true;
}
