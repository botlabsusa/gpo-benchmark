using System.Xml.Linq;
using GpoBenchmark.Core.Model;

namespace GpoBenchmark.Core.Parsing;

/// <summary>
/// Best-effort parser for Get-GPOReport / gpresult /RSOP XML.
/// Extracts ExtensionData RegistrySettings and SecurityOptions when present.
/// </summary>
public static class GpResultParser
{
    public static bool LooksLike(string path)
    {
        try
        {
            var head = File.ReadAllText(path);
            if (head.Length > 4000) head = head[..4000];
            return head.Contains("Rsop", StringComparison.OrdinalIgnoreCase)
                || head.Contains("GPO", StringComparison.OrdinalIgnoreCase)
                   && head.Contains("ExtensionData", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    public static BaselineDocument Parse(string path, string baselineId = "gpresult")
    {
        var doc = XDocument.Load(path);
        var rules = new List<PolicyRule>();
        XNamespace? ns = doc.Root?.Name.Namespace;

        foreach (var ext in doc.Descendants().Where(e => e.Name.LocalName == "ExtensionData"))
        {
            foreach (var q in ext.Descendants().Where(e => e.Name.LocalName is "Policy" or "RegistrySetting" or "Key"))
            {
                // Very defensive: pull Name/Key/Value/Type/Data-like children
                var key = (string?)q.Elements().FirstOrDefault(e => e.Name.LocalName is "Key" or "Path" or "RegistryKey")
                          ?? (string?)q.Attribute("Key");
                var val = (string?)q.Elements().FirstOrDefault(e => e.Name.LocalName is "ValueName" or "Name" or "Value")
                          ?? (string?)q.Attribute("ValueName");
                var data = (string?)q.Elements().FirstOrDefault(e => e.Name.LocalName is "Value" or "Data" or "SettingNumber" or "SettingString");
                if (string.IsNullOrEmpty(key) && string.IsNullOrEmpty(val)) continue;
                key ??= "";
                val ??= "";
                rules.Add(new PolicyRule
                {
                    Id = RuleId.Make("reg", "Computer", key, val),
                    Kind = "registry",
                    Scope = "Computer",
                    SettingName = val,
                    RegistryKey = key,
                    RegistryValue = val,
                    Data = data,
                    SourceGpo = "gpresult",
                    SourceFile = path
                });
            }
        }

        rules = GpoBackupParser.Dedupe(rules);
        return new BaselineDocument
        {
            BaselineId = baselineId,
            Sources = new List<SourceInfo> { new() { Type = "gpresult_xml", Path = path } },
            Summary = GpoBackupParser.Summarize(rules),
            Rules = rules
        };
    }
}
