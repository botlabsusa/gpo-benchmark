using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace GpoBenchmark.Core.LocalScan;

/// <summary>
/// Windows-only read-only probes. Compiled on all TFMs but only executes on Windows.
/// Unit tests cover output parsers via fixtures — do not invoke live on the build box.
/// </summary>
public sealed class WindowsLocalScan : ILocalScan
{
    public bool IsSupported => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    public async Task<LocalScanResult> RunAsync(IEnumerable<string> registryPaths, CancellationToken ct = default)
    {
        if (!IsSupported)
            return await new UnsupportedLocalScan().RunAsync(registryPaths, ct);

        var result = new LocalScanResult();
        foreach (var path in registryPaths)
            result.Checks.Add(ReadRegistryValue(path));

        result.Checks.Add(await RunCaptureAsync("secedit", "/export /cfg \"%TEMP%\\gpo-benchmark-secedit.inf\"", "secedit", ct));
        result.Checks.Add(await RunCaptureAsync("auditpol", "/get /category:* /r", "auditpol", ct));
        result.Checks.Add(await RunCaptureAsync("powershell",
            "-NoProfile -Command \"Get-CimInstance -ClassName Win32_DeviceGuard -Namespace root\\Microsoft\\Windows\\DeviceGuard | ConvertTo-Json -Compress\"",
            "wmi-deviceguard", ct));
        result.Checks.Add(await RunCaptureAsync("powershell",
            "-NoProfile -Command \"Get-BitLockerVolume -ErrorAction SilentlyContinue | Select-Object MountPoint,VolumeStatus,ProtectionStatus | ConvertTo-Json -Compress\"",
            "wmi-bitlocker", ct));
        result.Checks.Add(await RunCaptureAsync("powershell",
            "-NoProfile -Command \"Get-MpPreference -ErrorAction SilentlyContinue | Select-Object AttackSurfaceReductionRules_Ids,EnableNetworkProtection | ConvertTo-Json -Compress\"",
            "wmi-defender", ct));
        return result;
    }

    public static LocalCheck ReadRegistryValue(string fullPath)
    {
        // fullPath like HKLM\Software\...\ValueName — parsed only; live Registry key open is Windows-only via reflection-free Process? 
        // Use Microsoft.Win32.Registry when on Windows.
        var check = new LocalCheck { Id = fullPath, Name = fullPath, Source = "registry", ElevationRequired = fullPath.Contains("SYSTEM\\", StringComparison.OrdinalIgnoreCase) };
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            check.Succeeded = false; check.Error = "not Windows"; return check;
        }
        try
        {
            var (hiveName, keyPath, valueName) = SplitReg(fullPath);
            using var baseKey = hiveName.ToUpperInvariant() switch
            {
                "HKLM" or "HKEY_LOCAL_MACHINE" => Microsoft.Win32.Registry.LocalMachine,
                "HKCU" or "HKEY_CURRENT_USER" => Microsoft.Win32.Registry.CurrentUser,
                _ => throw new ArgumentException(hiveName)
            };
            using var key = baseKey.OpenSubKey(keyPath, writable: false);
            if (key is null) { check.Succeeded = false; check.Error = "key not found"; return check; }
            var v = key.GetValue(valueName);
            check.Value = v switch
            {
                null => null,
                byte[] b => Convert.ToHexString(b),
                string[] a => string.Join(",", a),
                _ => Convert.ToString(v)
            };
            check.Succeeded = true;
        }
        catch (UnauthorizedAccessException ex) { check.Succeeded = false; check.ElevationRequired = true; check.Error = ex.Message; }
        catch (Exception ex) { check.Succeeded = false; check.Error = ex.Message; }
        return check;
    }

    public static (string hive, string key, string value) SplitReg(string full)
    {
        var parts = full.Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3) throw new ArgumentException(full);
        return (parts[0], string.Join('\\', parts[1..^1]), parts[^1]);
    }

    /// <summary>Parse auditpol /r CSV output into subcategory=value map (fixture-testable).</summary>
    public static Dictionary<string, string> ParseAuditpolCsv(string csv)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var r = new StringReader(csv);
        var header = r.ReadLine();
        if (header is null) return map;
        string? line;
        while ((line = r.ReadLine()) is not null)
        {
            var cols = line.Split(',');
            if (cols.Length < 7) continue;
            // Machine Name, Policy Target, Subcategory, Subcategory GUID, Inclusion Setting, Exclusion Setting, ...
            var name = cols[2].Trim().Trim('"');
            var setting = cols[4].Trim().Trim('"');
            if (!string.IsNullOrEmpty(name)) map[name] = setting;
        }
        return map;
    }

    /// <summary>Parse secedit INF export for [Privilege Rights] and [Registry Values] (fixture-testable).</summary>
    public static Dictionary<string, string> ParseSeceditInf(string inf)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? sec = null;
        foreach (var raw in inf.Split('\n'))
        {
            var line = raw.Trim().TrimEnd('\r');
            if (line.StartsWith('[') && line.EndsWith(']')) { sec = line.Trim('[', ']'); continue; }
            if (sec is null || !line.Contains('=')) continue;
            if (sec is "Privilege Rights" or "Registry Values" or "System Access")
            {
                var i = line.IndexOf('=');
                map[$"{sec}:{line[..i].Trim()}"] = line[(i + 1)..].Trim();
            }
        }
        return map;
    }

    static async Task<LocalCheck> RunCaptureAsync(string file, string args, string source, CancellationToken ct)
    {
        var check = new LocalCheck { Id = source, Name = $"{file} {args}", Source = source, ElevationRequired = source is "secedit" or "auditpol" or "wmi-bitlocker" };
        try
        {
            var psi = new ProcessStartInfo(file, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("start failed");
            var stdout = await p.StandardOutput.ReadToEndAsync(ct);
            var stderr = await p.StandardError.ReadToEndAsync(ct);
            await p.WaitForExitAsync(ct);
            check.Value = string.IsNullOrWhiteSpace(stdout) ? stderr : stdout;
            check.Succeeded = p.ExitCode == 0;
            if (!check.Succeeded) check.Error = $"exit {p.ExitCode}: {stderr}";
        }
        catch (Exception ex) { check.Succeeded = false; check.Error = ex.Message; check.ElevationRequired = true; }
        return check;
    }
}
