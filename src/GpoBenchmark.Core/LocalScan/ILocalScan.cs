namespace GpoBenchmark.Core.LocalScan;

/// <summary>Read-only local security posture probes. Never modifies policy.</summary>
public interface ILocalScan
{
    bool IsSupported { get; }
    Task<LocalScanResult> RunAsync(IEnumerable<string> registryPaths, CancellationToken ct = default);
}

public sealed class LocalScanResult
{
    public List<LocalCheck> Checks { get; set; } = new();
}

public sealed class LocalCheck
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Value { get; set; }
    public bool ElevationRequired { get; set; }
    public bool Succeeded { get; set; }
    public string? Error { get; set; }
    public string Source { get; set; } = ""; // registry | secedit | auditpol | wmi
}

/// <summary>Non-Windows stub used on the build box / Linux CI.</summary>
public sealed class UnsupportedLocalScan : ILocalScan
{
    public bool IsSupported => false;
    public Task<LocalScanResult> RunAsync(IEnumerable<string> registryPaths, CancellationToken ct = default)
        => Task.FromResult(new LocalScanResult
        {
            Checks = new List<LocalCheck>
            {
                new() { Id = "platform", Name = "Local scan", Succeeded = false, Error = "Local scan requires Windows.", Source = "platform" }
            }
        });
}
