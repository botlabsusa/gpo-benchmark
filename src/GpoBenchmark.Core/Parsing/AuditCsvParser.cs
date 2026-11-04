using System.Globalization;
using System.Text;
using GpoBenchmark.Core.Model;

namespace GpoBenchmark.Core.Parsing;

public static class AuditCsvParser
{
    public static List<PolicyRule> Parse(string path, string gpoName)
    {
        var raw = File.ReadAllBytes(path);
        string txt = raw.Length >= 2 && ((raw[0] == 0xFF && raw[1] == 0xFE) || (raw[0] == 0xFE && raw[1] == 0xFF))
            ? Encoding.Unicode.GetString(raw)
            : Encoding.UTF8.GetString(raw).TrimStart('\uFEFF');

        var rules = new List<PolicyRule>();
        using var reader = new StringReader(txt);
        var headerLine = reader.ReadLine();
        if (headerLine is null) return rules;
        var headers = SplitCsv(headerLine);
        int gi = IndexOf(headers, "Subcategory GUID");
        int ni = IndexOf(headers, "Subcategory");
        int vi = IndexOf(headers, "Setting Value");
        if (gi < 0) return rules;

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var cols = SplitCsv(line);
            var guid = Get(cols, gi);
            if (string.IsNullOrWhiteSpace(guid)) continue;
            var name = Get(cols, ni);
            var val = Get(cols, vi);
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
                SourceGpo = gpoName,
                SourceFile = path
            });
        }
        return rules;
    }

    static int IndexOf(string[] h, string name)
    {
        for (int i = 0; i < h.Length; i++)
            if (string.Equals(h[i].Trim(), name, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
    static string Get(string[] cols, int i) => i >= 0 && i < cols.Length ? cols[i].Trim() : "";
    static string[] SplitCsv(string line)
    {
        var list = new List<string>();
        var sb = new StringBuilder();
        bool q = false;
        foreach (var c in line)
        {
            if (c == '"') { q = !q; continue; }
            if (c == ',' && !q) { list.Add(sb.ToString()); sb.Clear(); continue; }
            sb.Append(c);
        }
        list.Add(sb.ToString());
        return list.ToArray();
    }
}
