using GpoBenchmark.Core.Model;

namespace GpoBenchmark.Core.Parsing;

public static class InputLoader
{
    public static BaselineDocument Load(string path, string label = "candidate")
    {
        if (Directory.Exists(path))
        {
            // GPO backup root or SCT pack root containing GPOs/
            var gpos = Path.Combine(path, "GPOs");
            if (Directory.Exists(gpos) || File.Exists(Path.Combine(path, "bkupInfo.xml")))
                return GpoBackupParser.ParseRoot(path, label);
            // maybe nested one level (SCT zip extract)
            foreach (var sub in Directory.EnumerateDirectories(path))
            {
                if (Directory.Exists(Path.Combine(sub, "GPOs")))
                    return GpoBackupParser.ParseRoot(sub, label);
            }
            throw new InvalidOperationException($"No GPO backup found under {path}");
        }
        if (!File.Exists(path))
            throw new FileNotFoundException(path);

        if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            return BaselineStore.LoadFromFile(path);

        if (path.EndsWith(".PolicyRules", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && File.ReadAllText(path).Contains("<ComputerConfig>", StringComparison.Ordinal))
        {
            var rules = PolicyRulesParser.Parse(path);
            rules = GpoBackupParser.Dedupe(rules);
            return new BaselineDocument
            {
                BaselineId = label,
                Sources = new List<SourceInfo> { new() { Type = "policyrules", Path = path } },
                Summary = GpoBackupParser.Summarize(rules),
                Rules = rules
            };
        }
        if (GpResultParser.LooksLike(path))
            return GpResultParser.Parse(path, label);

        throw new InvalidOperationException($"Unrecognized input: {path}");
    }
}
