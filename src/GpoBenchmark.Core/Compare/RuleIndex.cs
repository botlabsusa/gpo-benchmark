using System.Text.RegularExpressions;
using GpoBenchmark.Core.Model;

namespace GpoBenchmark.Core.Compare;

public sealed class RuleIndex
{
    public Dictionary<(string Key, string Value), PolicyRule> Reg { get; } = new();
    public Dictionary<string, PolicyRule> Sec { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, PolicyRule> Audit { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Gpos { get; } = new(StringComparer.OrdinalIgnoreCase);
    public BaselineDocument Doc { get; }

    public RuleIndex(BaselineDocument doc)
    {
        Doc = doc;
        foreach (var r in doc.Rules)
        {
            if (!string.IsNullOrEmpty(r.SourceGpo)) Gpos.Add(r.SourceGpo);
            if (r.Kind is "registry" or "secedit_registry")
            {
                var key = NormKey(r.RegistryKey);
                var val = (r.RegistryValue ?? "").ToLowerInvariant();
                if (!string.IsNullOrEmpty(key))
                    Reg[(key, val)] = r;
            }
            if (r.Kind is "secedit" or "secedit_registry")
            {
                var item = r.SeceditItem ?? r.SettingName ?? "";
                if (item.Contains('=')) item = item.Split('=', 2)[0];
                item = item.Trim();
                if (item.Length > 0)
                {
                    Sec[item] = r;
                    if (r.Data is not null && !item.Contains('='))
                    {
                        // Privilege Rights often store SID list in Data with item as right name
                    }
                }
                // Also index "SeXxx=data" form from setting_name
                var sn = r.SettingName ?? "";
                if (sn.Contains('='))
                {
                    var parts = sn.Split('=', 2);
                    Sec[parts[0].Trim()] = new PolicyRule
                    {
                        Kind = r.Kind,
                        SeceditItem = parts[0].Trim(),
                        Data = parts[1].Trim(),
                        SourceGpo = r.SourceGpo
                    };
                }
            }
            if (r.Kind == "audit" && !string.IsNullOrEmpty(r.AuditGuid))
                Audit[r.AuditGuid] = r;
        }
    }

    public PolicyRule? FindReg(string key, string value)
    {
        var k = NormKey(key);
        var v = (value ?? "").ToLowerInvariant();
        return Reg.TryGetValue((k, v), out var r) ? r : null;
    }

    public bool GpoPresent(string needle) =>
        Gpos.Any(g => g.Contains(needle, StringComparison.OrdinalIgnoreCase));

    public static string NormKey(string? k)
    {
        k ??= "";
        k = k.Replace('/', '\\');
        k = Regex.Replace(k, @"^(HKLM|HKEY_LOCAL_MACHINE|MACHINE)\\", "", RegexOptions.IgnoreCase);
        k = Regex.Replace(k, @"^(HKCU|HKEY_CURRENT_USER|USER)\\", "", RegexOptions.IgnoreCase);
        return k.ToLowerInvariant();
    }
}
