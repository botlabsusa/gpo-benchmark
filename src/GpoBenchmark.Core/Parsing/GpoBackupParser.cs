using System.Text.RegularExpressions;
using GpoBenchmark.Core.Model;

namespace GpoBenchmark.Core.Parsing;

public static class GpoBackupParser
{
    public static BaselineDocument ParseRoot(string rootPath, string baselineId = "candidate")
    {
        var root = new DirectoryInfo(rootPath);
        var gposDir = new DirectoryInfo(Path.Combine(root.FullName, "GPOs"));
        var rules = new List<PolicyRule>();
        if (gposDir.Exists)
        {
            foreach (var d in gposDir.EnumerateDirectories().OrderBy(d => d.Name))
            {
                if (File.Exists(Path.Combine(d.FullName, "bkupInfo.xml")))
                    rules.AddRange(ParseOneGpo(d.FullName));
            }
        }
        else if (File.Exists(Path.Combine(root.FullName, "bkupInfo.xml")))
        {
            rules.AddRange(ParseOneGpo(root.FullName));
        }
        else
            throw new DirectoryNotFoundException($"No GPOs/ under {rootPath}");

        rules = Dedupe(rules);
        return new BaselineDocument
        {
            BaselineId = baselineId,
            Sources = new List<SourceInfo> { new() { Type = "gpo_backup", Path = rootPath } },
            Summary = Summarize(rules),
            Rules = rules
        };
    }

    public static List<PolicyRule> ParseOneGpo(string gdir)
    {
        var name = GpName(gdir);
        var rules = new List<PolicyRule>();
        foreach (var (side, scope) in new[] { ("Machine", "Computer"), ("User", "User") })
        {
            var p = Path.Combine(gdir, "DomainSysvol", "GPO", side, "registry.pol");
            if (File.Exists(p))
            {
                foreach (var e in PregReader.Read(p))
                {
                    rules.Add(new PolicyRule
                    {
                        Id = RuleId.Make("reg", scope, e.Key, e.Value),
                        Kind = "registry",
                        Scope = scope,
                        SettingName = string.IsNullOrEmpty(e.Value) || e.Value == "*" ? e.Key.Split('\\').LastOrDefault() : e.Value,
                        RegistryKey = e.Key,
                        RegistryValue = e.Value,
                        RegistryType = PregReader.Types.GetValueOrDefault(e.Type, e.Type.ToString()),
                        Data = PregReader.Decode(e.Type, e.Data),
                        SourceGpo = name,
                        SourceFile = p
                    });
                }
            }
        }
        var inf = Path.Combine(gdir, "DomainSysvol", "GPO", "Machine", "microsoft", "windows nt", "SecEdit", "GptTmpl.inf");
        if (File.Exists(inf)) rules.AddRange(GptTmplParser.Parse(inf, name));
        var audit = Path.Combine(gdir, "DomainSysvol", "GPO", "Machine", "microsoft", "windows nt", "Audit", "audit.csv");
        if (File.Exists(audit)) rules.AddRange(AuditCsvParser.Parse(audit, name));
        return rules;
    }

    static string GpName(string gdir)
    {
        var t = File.ReadAllText(Path.Combine(gdir, "bkupInfo.xml"));
        var m = Regex.Match(t, @"<GPODisplayName><!\[CDATA\[(.*?)\]\]>");
        return m.Success ? m.Groups[1].Value : new DirectoryInfo(gdir).Name;
    }

    public static List<PolicyRule> Dedupe(List<PolicyRule> rules)
    {
        var seen = new Dictionary<string, PolicyRule>();
        foreach (var r in rules)
        {
            string k = r.Kind switch
            {
                "registry" or "secedit_registry" => $"reg|{r.Scope}|{(r.RegistryKey ?? "").ToLowerInvariant()}|{(r.RegistryValue ?? "").ToLowerInvariant()}",
                "secedit" => $"sec|{r.SeceditSection}|{(r.SeceditItem ?? "").ToLowerInvariant()}",
                "audit" => $"audit|{(r.AuditGuid ?? "").ToLowerInvariant()}",
                _ => $"other|{r.Id}"
            };
            seen[k] = r;
        }
        return seen.Values.ToList();
    }

    public static BaselineSummary Summarize(List<PolicyRule> rules)
    {
        var by = rules.GroupBy(r => r.Kind).ToDictionary(g => g.Key, g => g.Count());
        var gpos = rules.Select(r => r.SourceGpo).Where(s => !string.IsNullOrEmpty(s)).Distinct().OrderBy(s => s).Cast<string>().ToList();
        return new BaselineSummary { Total = rules.Count, ByKind = by, GpoCount = gpos.Count, Gpos = gpos };
    }
}
