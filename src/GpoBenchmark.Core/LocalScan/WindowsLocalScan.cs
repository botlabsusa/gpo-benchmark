using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Parsing;

namespace GpoBenchmark.Core.LocalScan;

/// <summary>
/// Windows-only read-only probes against shipped baseline rules.
/// Never writes registry or policy. secedit is invoked only with /export to a temp INF.
/// Unit tests cover parsers via fixtures — do not invoke live on the Linux build box.
/// </summary>
public sealed class WindowsLocalScan : ILocalScan
{
    public bool IsSupported => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    public async Task<LocalScanBundle> ScanAgainstBaselineAsync(BaselineDocument baseline, LocalScanOptions? options = null, CancellationToken ct = default)
    {
        options ??= new LocalScanOptions();
        if (!IsSupported)
            return await new UnsupportedLocalScan().ScanAgainstBaselineAsync(baseline, options, ct);

        var bundle = new LocalScanBundle
        {
            IsElevated = IsProcessElevated(),
            HostName = Environment.MachineName,
            UserName = Environment.UserName,
            Candidate = new BaselineDocument
            {
                BaselineId = $"local-{Environment.MachineName}",
                Sources = { new SourceInfo { Type = "local_scan", Path = Environment.MachineName } }
            }
        };

        var rules = new List<PolicyRule>();
        var regDump = new StringBuilder();
        regDump.AppendLine("# registry reads (read-only OpenSubKey)");
        regDump.AppendLine($"# elevated={bundle.IsElevated} host={bundle.HostName} user={bundle.UserName} at={bundle.CollectedAt:u}");

        // --- Registry (Machine → HKLM, User → HKCU) + secedit_registry ---
        var seenReg = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in baseline.Rules.Where(x => x.Kind is "registry" or "secedit_registry"))
        {
            var key = NormalizeRegKeyForHive(r.RegistryKey, r.Scope);
            var valueName = r.RegistryValue ?? "";
            var dedupe = $"{r.Scope}|{key}|{valueName}";
            if (!seenReg.Add(dedupe)) continue;

            var hive = string.Equals(r.Scope, "User", StringComparison.OrdinalIgnoreCase) ? "HKCU" : "HKLM";
            var full = $"{hive}\\{key}\\{valueName}";
            var check = ReadRegistryValue(full, r.Scope);
            check.Id = r.Id;
            check.Name = r.SettingName ?? valueName;
            check.RegistryKey = key;
            check.RegistryValue = valueName;
            check.Scope = r.Scope;
            bundle.Checks.Add(check);
            regDump.AppendLine($"{full}\t{(check.NeedsElevation ? "NEEDS_ELEVATION" : check.Succeeded ? "OK" : "MISS")}\t{check.Value ?? ""}\t{check.Error ?? ""}");

            if (check.NeedsElevation) bundle.RegistryNeedsElevation++;
            else if (check.Succeeded && check.Value is not null)
            {
                bundle.RegistryReadOk++;
                rules.Add(new PolicyRule
                {
                    Id = r.Id,
                    Kind = r.Kind == "secedit_registry" ? "secedit_registry" : "registry",
                    Scope = r.Scope,
                    SettingName = r.SettingName,
                    RegistryKey = key, // hive applied below for secedit_registry
                    RegistryValue = valueName,
                    RegistryType = r.RegistryType,
                    Data = check.Value,
                    SourceGpo = "Local effective",
                    SourceFile = "registry"
                });
            }
            else bundle.RegistryMissing++;
        }

        // Fix registry keys to match baseline shape (baselines often omit HKLM\ for registry kind)
        foreach (var pr in rules.Where(x => x.Kind is "registry"))
        {
            pr.RegistryKey = StripHive(pr.RegistryKey);
        }
        foreach (var pr in rules.Where(x => x.Kind is "secedit_registry"))
        {
            // baseline secedit_registry keeps HKLM\ prefix
            if (pr.RegistryKey is not null && !pr.RegistryKey.StartsWith("HKLM\\", StringComparison.OrdinalIgnoreCase)
                && !pr.RegistryKey.StartsWith("HKCU\\", StringComparison.OrdinalIgnoreCase))
                pr.RegistryKey = "HKLM\\" + pr.RegistryKey;
        }

        // --- secedit /export (read-only) to temp ---
        string? seceditInf = null;
        var seceditCheck = await ExportSeceditAsync(ct);
        bundle.Checks.Add(seceditCheck);
        if (seceditCheck.Succeeded && !string.IsNullOrEmpty(seceditCheck.Value))
        {
            seceditInf = seceditCheck.Value;
            bundle.SeceditInfPath = "(in-memory)";
            var parsed = ParseSeceditInfSections(seceditInf);
            foreach (var r in baseline.Rules.Where(x => x.Kind == "secedit"))
            {
                var item = (r.SeceditItem ?? r.SettingName ?? "").Split('=', 2)[0].Trim();
                var section = r.SeceditSection ?? "";
                string? data = null;
                if (!string.IsNullOrEmpty(section) && parsed.TryGetValue($"{section}:{item}", out var v1))
                    data = v1;
                else if (parsed.TryGetValue(item, out var v2))
                    data = v2;

                var ok = data is not null;
                bundle.Checks.Add(new LocalCheck
                {
                    Id = r.Id,
                    Name = item,
                    Source = "secedit",
                    Succeeded = ok,
                    Value = data,
                    NeedsElevation = !ok && !bundle.IsElevated && seceditCheck.NeedsElevation,
                    Error = ok ? null : "not present in secedit export",
                    Scope = r.Scope
                });
                if (ok)
                {
                    bundle.SeceditOk++;
                    rules.Add(new PolicyRule
                    {
                        Id = r.Id,
                        Kind = "secedit",
                        Scope = r.Scope,
                        SettingName = r.SettingName,
                        SeceditSection = r.SeceditSection,
                        SeceditItem = item,
                        Data = data,
                        SourceGpo = "Local effective",
                        SourceFile = "secedit"
                    });
                }
            }
        }

        // --- auditpol ---
        var auditCheck = await RunCaptureAsync("auditpol.exe", "/get /category:* /r", "auditpol", needsElevationHint: true, ct);
        bundle.Checks.Add(auditCheck);
        bundle.AuditpolCsv = auditCheck.Succeeded ? auditCheck.Value : null;
        if (auditCheck.Succeeded && auditCheck.Value is not null)
        {
            var byGuid = ParseAuditpolByGuid(auditCheck.Value);
            foreach (var r in baseline.Rules.Where(x => x.Kind == "audit"))
            {
                var guid = (r.AuditGuid ?? "").Trim().ToLowerInvariant();
                byGuid.TryGetValue(guid, out var data);
                var ok = data is not null;
                bundle.Checks.Add(new LocalCheck
                {
                    Id = r.Id,
                    Name = r.AuditName ?? guid,
                    Source = "auditpol",
                    Succeeded = ok,
                    Value = data,
                    NeedsElevation = !ok && auditCheck.NeedsElevation,
                    Error = ok ? null : "subcategory not in auditpol output",
                    Scope = r.Scope
                });
                if (ok)
                {
                    bundle.AuditOk++;
                    rules.Add(new PolicyRule
                    {
                        Id = r.Id,
                        Kind = "audit",
                        Scope = r.Scope,
                        SettingName = r.AuditName,
                        AuditGuid = r.AuditGuid,
                        AuditName = r.AuditName,
                        Data = data,
                        SourceGpo = "Local effective",
                        SourceFile = "auditpol"
                    });
                }
            }
        }
        else if (auditCheck.NeedsElevation)
        {
            foreach (var r in baseline.Rules.Where(x => x.Kind == "audit"))
            {
                bundle.Checks.Add(new LocalCheck
                {
                    Id = r.Id,
                    Name = r.AuditName ?? r.Id,
                    Source = "auditpol",
                    Succeeded = false,
                    NeedsElevation = true,
                    Error = auditCheck.Error ?? "needs elevation",
                    Scope = r.Scope
                });
            }
        }

        // --- Supplemental WMI (informational; not scored into full baseline unless keys overlap) ---
        bundle.Checks.Add(await RunCaptureAsync("powershell.exe",
            "-NoProfile -Command \"Get-CimInstance -ClassName Win32_DeviceGuard -Namespace root\\Microsoft\\Windows\\DeviceGuard | ConvertTo-Json -Compress\"",
            "wmi-deviceguard", needsElevationHint: false, ct));
        // BitLocker: do not swallow errors; empty success is treated as failure (often needs elevation).
        bundle.Checks.Add(await RunCaptureAsync("powershell.exe",
            "-NoProfile -Command \"try { $v = Get-BitLockerVolume -ErrorAction Stop | Select-Object MountPoint,VolumeStatus,ProtectionStatus; if ($null -eq $v) { [Console]::Error.WriteLine('Get-BitLockerVolume returned no volumes'); exit 2 }; $v | ConvertTo-Json -Compress } catch { [Console]::Error.WriteLine($_.Exception.Message); exit 1 }\"",
            "wmi-bitlocker", needsElevationHint: true, ct));
        bundle.Checks.Add(await RunCaptureAsync("powershell.exe",
            "-NoProfile -Command \"try { Get-MpPreference -ErrorAction Stop | Select-Object AttackSurfaceReductionRules_Ids,AttackSurfaceReductionRules_Actions,EnableNetworkProtection,EnableControlledFolderAccess | ConvertTo-Json -Compress } catch { [Console]::Error.WriteLine($_.Exception.Message); exit 1 }\"",
            "wmi-defender", needsElevationHint: false, ct));

        rules = GpoBackupParser.Dedupe(rules);
        bundle.Candidate.Rules = rules;
        bundle.Candidate.Summary = GpoBackupParser.Summarize(rules);

        if (!string.IsNullOrEmpty(options.RawDumpDirectory))
            WriteRawDump(options.RawDumpDirectory, bundle, regDump.ToString(), seceditCheck, auditCheck);

        return bundle;
    }

    static void WriteRawDump(string dir, LocalScanBundle bundle, string regDump, LocalCheck seceditCheck, LocalCheck auditCheck)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "registry-reads.tsv"), regDump);

        if (seceditCheck.Succeeded && !string.IsNullOrWhiteSpace(seceditCheck.Value))
            File.WriteAllText(Path.Combine(dir, "secedit-export.inf"), seceditCheck.Value);
        else
            File.WriteAllText(Path.Combine(dir, "secedit-export.error.txt"),
                FormatCheckError(seceditCheck));

        if (auditCheck.Succeeded && !string.IsNullOrWhiteSpace(auditCheck.Value))
            File.WriteAllText(Path.Combine(dir, "auditpol.csv"), auditCheck.Value);
        else
            File.WriteAllText(Path.Combine(dir, "auditpol.error.txt"),
                FormatCheckError(auditCheck));

        foreach (var c in bundle.Checks.Where(c => c.Source.StartsWith("wmi-", StringComparison.Ordinal)))
        {
            if (c.Succeeded && !string.IsNullOrWhiteSpace(c.Value))
                File.WriteAllText(Path.Combine(dir, c.Source + ".json"), c.Value);
            else
                File.WriteAllText(Path.Combine(dir, c.Source + ".error.txt"), FormatCheckError(c));
        }

        var meta = new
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
            errors = bundle.Checks.Where(c => !c.Succeeded).Select(c => new
            {
                c.Id, c.Name, c.Source, c.NeedsElevation, c.Error
            })
        };
        File.WriteAllText(Path.Combine(dir, "scan-meta.json"),
            JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static bool IsProcessElevated()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return false;
        try
        {
            using var id = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(id);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    public static LocalCheck ReadRegistryValue(string fullPath, string? scope = null)
    {
        var check = new LocalCheck
        {
            Id = fullPath,
            Name = fullPath,
            Source = "registry",
            Scope = scope,
            NeedsElevation = false
        };
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            check.Succeeded = false;
            check.Error = "not Windows";
            return check;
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
            if (key is null)
            {
                // Absent key is a valid "not configured" observation, not elevation failure
                check.Succeeded = true;
                check.Value = null;
                check.Error = "key not found";
                return check;
            }
            var v = key.GetValue(valueName);
            if (v is null)
            {
                check.Succeeded = true;
                check.Value = null;
                check.Error = "value not found";
                return check;
            }
            check.Value = FormatRegValue(v);
            check.Succeeded = true;
        }
        catch (UnauthorizedAccessException ex)
        {
            check.Succeeded = false;
            check.NeedsElevation = true;
            check.Error = ex.Message;
        }
        catch (System.Security.SecurityException ex)
        {
            check.Succeeded = false;
            check.NeedsElevation = true;
            check.Error = ex.Message;
        }
        catch (Exception ex)
        {
            check.Succeeded = false;
            check.Error = ex.Message;
            // SYSTEM keys often need admin when access denied via other exception types
            if (fullPath.Contains("\\SYSTEM\\", StringComparison.OrdinalIgnoreCase)
                && !IsProcessElevated())
                check.NeedsElevation = true;
        }
        return check;
    }

    static string FormatRegValue(object v) => v switch
    {
        byte[] b => Convert.ToHexString(b),
        string[] a => string.Join("\0", a),
        int i => i.ToString(),
        long l => l.ToString(),
        _ => Convert.ToString(v) ?? ""
    };

    public static (string hive, string key, string value) SplitReg(string full)
    {
        var parts = full.Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3) throw new ArgumentException(full);
        return (parts[0], string.Join('\\', parts[1..^1]), parts[^1]);
    }

    static string NormalizeRegKeyForHive(string? registryKey, string? scope)
    {
        var k = registryKey ?? "";
        k = k.Replace('/', '\\');
        k = Regex.Replace(k, @"^(HKLM|HKEY_LOCAL_MACHINE|MACHINE)\\", "", RegexOptions.IgnoreCase);
        k = Regex.Replace(k, @"^(HKCU|HKEY_CURRENT_USER|USER)\\", "", RegexOptions.IgnoreCase);
        return k;
    }

    static string? StripHive(string? k)
    {
        if (k is null) return null;
        k = Regex.Replace(k, @"^(HKLM|HKEY_LOCAL_MACHINE|MACHINE)\\", "", RegexOptions.IgnoreCase);
        k = Regex.Replace(k, @"^(HKCU|HKEY_CURRENT_USER|USER)\\", "", RegexOptions.IgnoreCase);
        return k;
    }

    /// <summary>Parse auditpol /r CSV keyed by subcategory GUID → Setting Value (1/2/3).</summary>
    public static Dictionary<string, string> ParseAuditpolByGuid(string csv)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var r = new StringReader(csv);
        var header = r.ReadLine();
        if (header is null) return map;
        var colsHeader = SplitCsv(header);
        int idxGuid = IndexOf(colsHeader, "Subcategory GUID");
        int idxVal = IndexOf(colsHeader, "Setting Value");
        int idxIncl = IndexOf(colsHeader, "Inclusion Setting");
        int idxName = IndexOf(colsHeader, "Subcategory");
        string? line;
        while ((line = r.ReadLine()) is not null)
        {
            var cols = SplitCsv(line);
            if (cols.Count == 0) continue;
            var guid = idxGuid >= 0 && idxGuid < cols.Count ? cols[idxGuid].Trim().ToLowerInvariant() : "";
            var val = idxVal >= 0 && idxVal < cols.Count ? cols[idxVal].Trim() : "";
            if (string.IsNullOrEmpty(val) && idxIncl >= 0 && idxIncl < cols.Count)
                val = InclusionToCode(cols[idxIncl]);
            if (!string.IsNullOrEmpty(guid) && !string.IsNullOrEmpty(val))
                map[guid] = val;
            // also by name for fixture tests
            if (idxName >= 0 && idxName < cols.Count)
            {
                var name = cols[idxName].Trim();
                if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(val))
                    map["name:" + name] = val;
            }
        }
        return map;
    }

    /// <summary>Parse auditpol /r CSV into subcategory name → Inclusion Setting (legacy fixture helper).</summary>
    public static Dictionary<string, string> ParseAuditpolCsv(string csv)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var r = new StringReader(csv);
        var header = r.ReadLine();
        if (header is null) return map;
        string? line;
        while ((line = r.ReadLine()) is not null)
        {
            var cols = SplitCsv(line);
            if (cols.Count < 5) continue;
            var name = cols[2].Trim();
            var setting = cols[4].Trim();
            if (!string.IsNullOrEmpty(name)) map[name] = setting;
        }
        return map;
    }

    public static Dictionary<string, string> ParseSeceditInf(string inf)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in ParseSeceditInfSections(inf))
            map[k] = v;
        return map;
    }

    public static Dictionary<string, string> ParseSeceditInfSections(string inf)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? sec = null;
        foreach (var raw in inf.Split('\n'))
        {
            var line = raw.Trim().TrimEnd('\r');
            if (line.StartsWith('[') && line.EndsWith(']')) { sec = line.Trim('[', ']'); continue; }
            if (sec is null || !line.Contains('=')) continue;
            if (sec is "Privilege Rights" or "Registry Values" or "System Access" or "Event Audit")
            {
                var i = line.IndexOf('=');
                var left = line[..i].Trim();
                var right = line[(i + 1)..].Trim();
                map[$"{sec}:{left}"] = right;
                map[left] = right;
            }
        }
        return map;
    }

    static string InclusionToCode(string inclusion)
    {
        var s = inclusion.Trim().ToLowerInvariant();
        bool success = s.Contains("success");
        bool failure = s.Contains("failure");
        if (success && failure) return "3";
        if (success) return "1";
        if (failure) return "2";
        if (s is "no auditing" or "none" or "") return "0";
        return inclusion.Trim();
    }

    static List<string> SplitCsv(string line)
    {
        var list = new List<string>();
        var sb = new StringBuilder();
        bool inQ = false;
        foreach (var ch in line)
        {
            if (ch == '"') { inQ = !inQ; continue; }
            if (ch == ',' && !inQ) { list.Add(sb.ToString()); sb.Clear(); continue; }
            sb.Append(ch);
        }
        list.Add(sb.ToString());
        return list;
    }

    static int IndexOf(List<string> cols, string name)
    {
        for (int i = 0; i < cols.Count; i++)
            if (string.Equals(cols[i].Trim(), name, StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    static async Task<LocalCheck> ExportSeceditAsync(CancellationToken ct)
    {
        var check = new LocalCheck
        {
            Id = "secedit-export",
            Name = "secedit /export",
            Source = "secedit",
            NeedsElevation = !IsProcessElevated()
        };
        string? temp = null;
        try
        {
            temp = Path.Combine(Path.GetTempPath(), $"gpo-benchmark-secedit-{Guid.NewGuid():N}.inf");
            // Strictly export only (never invoke configure)
            var args = $"/export /cfg \"{temp}\"";
            var psi = new ProcessStartInfo("secedit.exe", args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("secedit start failed");
            var stdout = await p.StandardOutput.ReadToEndAsync(ct);
            var stderr = await p.StandardError.ReadToEndAsync(ct);
            await p.WaitForExitAsync(ct);
            if (p.ExitCode != 0 || !File.Exists(temp))
            {
                check.Succeeded = false;
                check.Error = $"exit {p.ExitCode}: {stderr} {stdout}".Trim();
                if (!IsProcessElevated()) check.NeedsElevation = true;
                return check;
            }
            check.Value = File.ReadAllText(temp);
            check.Succeeded = true;
            check.NeedsElevation = false;
        }
        catch (Exception ex)
        {
            check.Succeeded = false;
            check.Error = ex.Message;
            if (!IsProcessElevated()) check.NeedsElevation = true;
        }
        finally
        {
            if (temp is not null)
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { /* ignore */ }
            }
        }
        return check;
    }

    public static string FormatCheckError(LocalCheck c)
    {
        if (!string.IsNullOrWhiteSpace(c.Error)) return c.Error!;
        if (!string.IsNullOrWhiteSpace(c.Value)) return c.Value!;
        if (c.NeedsElevation) return "needs elevation (no stdout/stderr captured)";
        return "command failed with empty output";
    }

    static async Task<LocalCheck> RunCaptureAsync(string file, string args, string source, bool needsElevationHint, CancellationToken ct)
    {
        var check = new LocalCheck
        {
            Id = source,
            Name = $"{file} {args}",
            Source = source,
            NeedsElevation = needsElevationHint && !IsProcessElevated()
        };
        try
        {
            var psi = new ProcessStartInfo(file, args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("start failed");
            var stdout = await p.StandardOutput.ReadToEndAsync(ct);
            var stderr = await p.StandardError.ReadToEndAsync(ct);
            await p.WaitForExitAsync(ct);
            var hasOut = !string.IsNullOrWhiteSpace(stdout);
            check.Succeeded = p.ExitCode == 0 && hasOut;
            if (check.Succeeded)
            {
                check.Value = stdout.TrimEnd();
                check.NeedsElevation = false;
            }
            else
            {
                check.Value = null;
                var detail = !string.IsNullOrWhiteSpace(stderr) ? stderr.Trim()
                    : !string.IsNullOrWhiteSpace(stdout) ? stdout.Trim()
                    : "(no stdout/stderr)";
                check.Error = $"exit {p.ExitCode}: {detail}";
                if (needsElevationHint && !IsProcessElevated())
                {
                    check.NeedsElevation = true;
                    if (string.IsNullOrWhiteSpace(stderr) && string.IsNullOrWhiteSpace(stdout))
                        check.Error = $"exit {p.ExitCode}: needs elevation (empty output)";
                }
            }
        }
        catch (Exception ex)
        {
            check.Succeeded = false;
            check.Value = null;
            check.Error = ex.Message;
            if (needsElevationHint && !IsProcessElevated()) check.NeedsElevation = true;
        }
        return check;
    }
}
