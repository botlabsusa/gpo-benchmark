using System.Xml.Linq;
using GpoBenchmark.Core.Model;

namespace GpoBenchmark.Core.Parsing;

public static class PolicyRulesParser
{
    public static List<PolicyRule> Parse(string path)
    {
        var text = File.ReadAllText(path);
        text = text.TrimStart('\uFEFF');
        if (!text.Contains("<PolicyRules", StringComparison.Ordinal))
            text = "<PolicyRules>" + text + "</PolicyRules>";
        var root = XElement.Parse(text);
        var rules = new List<PolicyRule>();
        foreach (var el in root.Elements())
        {
            var tag = el.Name.LocalName;
            if (tag is "ComputerConfig" or "UserConfig")
            {
                var scope = tag == "ComputerConfig" ? "Computer" : "User";
                var key = (string?)el.Element("Key") ?? "";
                var val = (string?)el.Element("Value") ?? "";
                var rtype = (string?)el.Element("RegType") ?? "";
                var data = (string?)el.Element("RegData") ?? "";
                var gpo = (string?)el.Element("PolicyName") ?? "";
                var src = (string?)el.Element("SourceFile") ?? path;
                rules.Add(new PolicyRule
                {
                    Id = RuleId.Make("reg", scope, key, val),
                    Kind = "registry",
                    Scope = scope,
                    SettingName = string.IsNullOrEmpty(val) || val == "*" ? key.Split('\\').LastOrDefault() : val,
                    RegistryKey = key,
                    RegistryValue = val,
                    RegistryType = rtype,
                    Data = data,
                    SourceGpo = gpo,
                    SourceFile = src
                });
            }
            else if (tag == "SecurityTemplate")
            {
                var sec = (string?)el.Attribute("Section") ?? "";
                var line = (string?)el.Element("LineItem") ?? "";
                var gpo = (string?)el.Element("PolicyName") ?? "";
                var src = (string?)el.Element("SourceFile") ?? path;
                string item, data;
                var eq = line.IndexOf('=');
                if (eq >= 0) { item = line[..eq].Trim(); data = line[(eq + 1)..].Trim(); }
                else { item = line; data = ""; }
                rules.Add(new PolicyRule
                {
                    Id = RuleId.Make("sec", sec, item, data),
                    Kind = "secedit",
                    Scope = "Computer",
                    SettingName = item,
                    GpoPath = $"Computer Configuration/Windows Settings/Security Settings/{sec}",
                    Data = data,
                    SeceditSection = sec,
                    SeceditItem = item,
                    SourceGpo = gpo,
                    SourceFile = src
                });
            }
            else if (tag == "AuditSubcategory")
            {
                var guid = (string?)el.Element("GUID") ?? "";
                var name = (string?)el.Element("Name") ?? "";
                var val = (string?)el.Element("Setting") ?? "";
                var gpo = (string?)el.Element("PolicyName") ?? "";
                var src = (string?)el.Element("SourceFile") ?? path;
                rules.Add(new PolicyRule
                {
                    Id = RuleId.Make("audit", guid),
                    Kind = "audit",
                    Scope = "Computer",
                    SettingName = name,
                    GpoPath = "Computer Configuration/Windows Settings/Security Settings/Advanced Audit Policy Configuration",
                    Data = val,
                    AuditGuid = guid,
                    AuditName = name,
                    SourceGpo = gpo,
                    SourceFile = src
                });
            }
        }
        return rules;
    }
}
