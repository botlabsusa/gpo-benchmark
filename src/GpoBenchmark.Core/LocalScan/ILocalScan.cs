namespace GpoBenchmark.Core.LocalScan;

/// <summary>Read-only local security posture probes. Never modifies policy or registry.</summary>
public interface ILocalScan
{
    bool IsSupported { get; }
    Task<LocalScanBundle> ScanAgainstBaselineAsync(Model.BaselineDocument baseline, LocalScanOptions? options = null, CancellationToken ct = default);
}

public sealed class LocalScanOptions
{
    /// <summary>If set, write raw collected outputs (registry dump, secedit INF, auditpol CSV, WMI JSON, errors).</summary>
    public string? RawDumpDirectory { get; set; }
}

public sealed class LocalScanBundle
{
    public bool IsElevated { get; set; }
    public string HostName { get; set; } = "";
    public string UserName { get; set; } = "";
    public DateTimeOffset CollectedAt { get; set; } = DateTimeOffset.Now;
    public List<LocalCheck> Checks { get; set; } = new();
    /// <summary>Candidate document built from live reads, shaped like shipped rules for ScoringEngine.</summary>
    public Model.BaselineDocument Candidate { get; set; } = new();
    public string? SeceditInfPath { get; set; }
    public string? AuditpolCsv { get; set; }
    public int RegistryReadOk { get; set; }
    public int RegistryMissing { get; set; }
    public int RegistryNeedsElevation { get; set; }
    public int SeceditOk { get; set; }
    public int AuditOk { get; set; }
}

public sealed class LocalCheck
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Value { get; set; }
    public bool NeedsElevation { get; set; }
    public bool Succeeded { get; set; }
    public string? Error { get; set; }
    public string Source { get; set; } = ""; // registry | secedit | auditpol | wmi
    public string? Scope { get; set; }
    public string? RegistryKey { get; set; }
    public string? RegistryValue { get; set; }
}

/// <summary>Non-Windows stub used on the build box / Linux CI.</summary>
public sealed class UnsupportedLocalScan : ILocalScan
{
    public bool IsSupported => false;
    public Task<LocalScanBundle> ScanAgainstBaselineAsync(Model.BaselineDocument baseline, LocalScanOptions? options = null, CancellationToken ct = default)
        => Task.FromResult(new LocalScanBundle
        {
            Checks =
            {
                new LocalCheck
                {
                    Id = "platform",
                    Name = "Local scan",
                    Succeeded = false,
                    Error = "Local scan requires Windows.",
                    Source = "platform"
                }
            },
            Candidate = new Model.BaselineDocument { BaselineId = "local-scan-unsupported" }
        });
}
