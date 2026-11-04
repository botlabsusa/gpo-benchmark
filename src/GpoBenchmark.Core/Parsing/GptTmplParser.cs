using System.Text;
using System.Text.RegularExpressions;
using GpoBenchmark.Core.Model;

namespace GpoBenchmark.Core.Parsing;

public static class GptTmplParser
{
    static readonly Dictionary<string, string> InfRegTypes = new()
    {
        ["0"] = "REG_NONE", ["1"] = "REG_SZ", ["2"] = "REG_EXPAND_SZ",
        ["3"] = "REG_BINARY", ["4"] = "REG_DWORD", ["7"] = "REG_MULTI_SZ"
    };

    public static List<PolicyRule> Parse(string path, string gpoName)
    {
        var raw = File.ReadAllBytes(path);
        string txt = raw.Length >= 2 && raw[0] == 0xFF && raw[1] == 0xFE
            ? Encoding.Unicode.GetString(raw)
            : Encoding.UTF8.GetString(raw);
        var rules = new List<PolicyRule>();
        string? sec = null;
        foreach (var rawLine in txt.Split('\n'))
        {
            var line = rawLine.Trim().TrimEnd('\r');
            if (line.Length == 0) continue;
            var m = Regex.Match(line, @"^\[(.*)\]$");
            if (m.Success) { sec = m.Groups[1].Value; continue; }
            if (sec is null or "Unicode" or "Version") continue;

            string item, data;
            if (sec == "Service General Setting") { item = line; data = ""; }
            else if (line.Contains('='))
            {
                var idx = line.IndexOf('=');
                item = line[..idx].Trim(); data = line[(idx + 1)..].Trim();
            }
            else { item = line; data = ""; }

            string? regKey = null, regVal = null, regType = null;
            string kind = "secedit";
            if (sec == "Registry Values" && data.Contains(','))
            {
                kind = "secedit_registry";
                if (item.Contains('\\'))
                {
                    var last = item.LastIndexOf('\\');
                    regKey = item[..last];
                    regVal = item[(last + 1)..];
                    if (regKey.StartsWith("MACHINE\\", StringComparison.OrdinalIgnoreCase))
                        regKey = "HKLM\\" + regKey[8..];
                    else if (regKey.StartsWith("USER\\", StringComparison.OrdinalIgnoreCase))
                        regKey = "HKCU\\" + regKey[5..];
                }
                var parts = data.Split(',', 2);
                regType = InfRegTypes.GetValueOrDefault(parts[0], parts[0]);
                data = parts.Length > 1 ? parts[1] : "";
            }

            rules.Add(new PolicyRule
            {
                Id = RuleId.Make("sec", sec, item, data),
                Kind = kind,
                Scope = "Computer",
                SettingName = item,
                GpoPath = $"Computer Configuration/Windows Settings/Security Settings/{sec}",
                RegistryKey = regKey,
                RegistryValue = regVal,
                RegistryType = regType,
                Data = data,
                SeceditSection = sec,
                SeceditItem = item,
                SourceGpo = gpoName,
                SourceFile = path
            });
        }
        return rules;
    }
}

public static class RuleId
{
    public static string Make(params string[] parts)
    {
        var raw = string.Join('|', parts).ToLowerInvariant();
        var hash = System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }
}
