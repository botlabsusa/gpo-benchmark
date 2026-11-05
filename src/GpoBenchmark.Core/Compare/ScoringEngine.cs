using System.Text.Json;
using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Scoring;

namespace GpoBenchmark.Core.Compare;

public sealed class ScoringEngine
{
    readonly ScoringCatalog _catalog;

    public ScoringEngine(ScoringCatalog? catalog = null)
    {
        _catalog = catalog ?? ScoringCatalog.LoadEmbedded();
    }

    public ScoreReport Compare(BaselineDocument ms, BaselineDocument candidate, string? candidateLabel = null)
    {
        var msIdx = new RuleIndex(ms);
        var candIdx = new RuleIndex(candidate);
        var high = new List<SettingResult>();
        foreach (var s in _catalog.Settings)
            high.Add(ScoreRow(s, candIdx, msIdx));

        var cats = _catalog.Categories.Select(c => new CategoryWeight
        {
            Key = c.Key, Label = c.Label, Weight = c.Weight,
            Scored = c.Scored && c.Key != "acct"
        }).ToList();

        var (catScores, overall) = Overall(high, cats);
        var (full, fullRows) = FullBaseline(ms, candIdx);

        return new ScoreReport
        {
            BaselineId = ms.BaselineId,
            CandidateLabel = candidateLabel ?? candidate.BaselineId,
            GeneratedAt = DateTimeOffset.Now,
            OverallScore = overall,
            CategoryScores = catScores,
            Categories = cats,
            HighImpactRows = high,
            FullBaseline = full,
            FullBaselineRows = fullRows,
            CandidateGpos = candIdx.Gpos.OrderBy(x => x).ToList(),
            BaselineGpos = msIdx.Gpos.OrderBy(x => x).ToList()
        };
    }

    static (Dictionary<string, double?> scores, double overall) Overall(List<SettingResult> rows, List<CategoryWeight> cats)
    {
        var scored = cats.Where(c => c.Scored).ToList();
        var byCat = rows.Where(r => r.Points.HasValue).GroupBy(r => r.Category)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Points!.Value).ToList());
        var catScores = new Dictionary<string, double?>();
        foreach (var c in scored)
        {
            if (!byCat.TryGetValue(c.Key, out var pts) || pts.Count == 0)
            { catScores[c.Key] = null; continue; }
            var msSum = 2.0 * pts.Count;
            catScores[c.Key] = Math.Round(100.0 * pts.Sum() / msSum, 1);
        }
        var wsum = scored.Sum(c => c.Weight);
        var ov = scored.Where(c => catScores[c.Key].HasValue)
            .Sum(c => catScores[c.Key]!.Value * c.Weight) / wsum;
        return (catScores, Math.Round(ov, 1));
    }

    static (FullBaselineMatch match, List<SettingResult> rows) FullBaseline(BaselineDocument ms, RuleIndex cand)
    {
        int total = 0, matched = 0, missing = 0, different = 0;
        var rows = new List<SettingResult>();
        foreach (var r in ms.Rules)
        {
            total++;
            CompareStatus st;
            string? actual = null;
            if (r.Kind is "registry" or "secedit_registry")
            {
                var hit = cand.FindReg(r.RegistryKey ?? "", r.RegistryValue ?? "");
                if (hit is null) { missing++; st = CompareStatus.Missing; }
                else if (string.Equals(hit.Data, r.Data, StringComparison.Ordinal)) { matched++; st = CompareStatus.Match; actual = hit.Data; }
                else { different++; st = CompareStatus.Different; actual = hit.Data; }
            }
            else if (r.Kind == "secedit")
            {
                var item = r.SeceditItem ?? r.SettingName ?? "";
                if (item.Contains('=')) item = item.Split('=', 2)[0];
                item = item.Trim();
                if (!cand.Sec.TryGetValue(item, out var hit)) { missing++; st = CompareStatus.Missing; }
                else if (string.Equals(hit.Data, r.Data, StringComparison.Ordinal)) { matched++; st = CompareStatus.Match; actual = hit.Data; }
                else { different++; st = CompareStatus.Different; actual = hit.Data; }
            }
            else if (r.Kind == "audit")
            {
                if (!cand.Audit.TryGetValue(r.AuditGuid ?? "", out var hit)) { missing++; st = CompareStatus.Missing; }
                else if (string.Equals(hit.Data, r.Data, StringComparison.Ordinal)) { matched++; st = CompareStatus.Match; actual = hit.Data; }
                else { different++; st = CompareStatus.Different; actual = hit.Data; }
            }
            else { missing++; st = CompareStatus.Missing; }

            rows.Add(new SettingResult
            {
                Id = r.Id,
                Setting = r.SettingName,
                Category = r.Kind,
                GpoPath = r.GpoPath,
                RegistryKey = r.RegistryKey,
                RegistryValue = r.RegistryValue,
                Expected = r.Data,
                Actual = actual,
                Status = st,
                Kind = "full_baseline",
                SourceGpo = r.SourceGpo,
                Points = st == CompareStatus.Match ? 2 : (st == CompareStatus.Different ? 1 : 0)
            });
        }
        return (new FullBaselineMatch
        {
            Total = total, Matched = matched, Missing = missing, Different = different,
            MatchPercent = total == 0 ? 0 : Math.Round(100.0 * matched / total, 1)
        }, rows);
    }

    SettingResult ScoreRow(CatalogSetting setting, RuleIndex cand, RuleIndex msIdx)
    {
        var sid = setting.Id;
        var exp = setting.MsExpected;
        string? ExpStr(string k)
        {
            if (exp is null || !exp.TryGetValue(k, out var el)) return null;
            return el.ValueKind switch
            {
                JsonValueKind.String => el.GetString(),
                JsonValueKind.Number => el.ToString(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => el.ToString()
            };
        }
        bool ExpBool(string k) => exp is not null && exp.TryGetValue(k, out var el) && el.ValueKind == JsonValueKind.True;

        var result = new SettingResult
        {
            Id = sid,
            Setting = setting.Setting,
            Category = setting.Cat,
            GpoPath = setting.GpoPath,
            Kind = "high_impact"
        };

        if (setting.Kind == "gpo_presence")
        {
            var needle = sid == "8" ? "Credential Guard" : sid == "21" ? "Domain Security" : "";
            var present = cand.GpoPresent(needle);
            var msPresent = msIdx.GpoPresent(needle) || ExpBool("gpo_present");
            result.Actual = present ? "present" : "absent";
            result.Expected = msPresent ? "present" : "absent";
            if (!setting.Scored) { result.Points = null; result.Status = CompareStatus.Unscored; return result; }
            result.Points = present ? 2 : 0;
            result.Status = present ? CompareStatus.Match : CompareStatus.Removed;
            return result;
        }

        if (setting.Kind == "secedit")
        {
            var item = setting.SeceditItem ?? "";
            cand.Sec.TryGetValue(item, out var r);
            msIdx.Sec.TryGetValue(item, out var m);
            result.Actual = r?.Data;
            result.Expected = m?.Data ?? ExpStr("contains") ?? ExpStr("data");
            if (r is null) { result.Points = 0; result.Status = CompareStatus.Missing; }
            else if (ExpStr("contains") is string contains && (result.Actual ?? "").Contains(contains, StringComparison.OrdinalIgnoreCase))
            {
                result.Points = 2; result.Status = CompareStatus.Match;
                if ((result.Actual ?? "").Contains("*S-1-5-32-546", StringComparison.OrdinalIgnoreCase)
                    && (result.Expected ?? "").Count(c => c == '*') < (result.Actual ?? "").Count(c => c == '*'))
                { result.Points = 3; result.Status = CompareStatus.Stronger; }
            }
            else if (result.Actual == result.Expected) { result.Points = 2; result.Status = CompareStatus.Match; }
            else { result.Points = 1; result.Status = CompareStatus.Weakened; }
            return result;
        }

        // registry
        PolicyRule? hit = null, msHit = null;
        foreach (var lu in setting.Lookups)
        {
            hit ??= cand.FindReg(lu.Key, lu.Value);
            msHit ??= msIdx.FindReg(lu.Key, lu.Value);
            if (hit is not null) { result.RegistryKey = lu.Key; result.RegistryValue = lu.Value; }
        }
        result.Actual = hit?.Data;
        result.Expected = msHit?.Data ?? ExpStr("data");

        if (ExpBool("not_in_ms"))
        {
            if (hit is null) { result.Points = 2; result.Status = CompareStatus.MatchUnconfigured; result.Expected = "(not configured)"; }
            else { result.Points = 3; result.Status = CompareStatus.Stronger; result.Expected = "(not configured)"; }
            return result;
        }

        // ASR (id 14): present with rules configured = match
        if (ExpBool("present") && sid == "14")
        {
            if (hit is null) { result.Points = 0; result.Status = CompareStatus.Removed; }
            else { result.Points = 2; result.Status = CompareStatus.Match; }
            return result;
        }

        if (hit is null)
        {
            if (msHit is not null || ExpStr("data") is not null)
            { result.Points = 0; result.Status = CompareStatus.Removed; }
            else { result.Points = 2; result.Status = CompareStatus.MatchUnconfigured; }
            return result;
        }

        // UEFI-lock aware
        if (sid is "10" or "11" or "12" or "13")
        {
            if (result.Actual == "1") { result.Points = 2; result.Status = CompareStatus.Match; }
            else if (result.Actual == "2") { result.Points = 1.5; result.Status = CompareStatus.WithoutUefiLock; }
            else if (result.Actual is "0" or "") { result.Points = 0; result.Status = CompareStatus.Disabled; }
            else { result.Points = 1; result.Status = CompareStatus.Weakened; }
            return result;
        }

        if (sid == "20")
        {
            if (string.Equals(result.Actual, "Block", StringComparison.OrdinalIgnoreCase)) { result.Points = 2; result.Status = CompareStatus.Match; }
            else if (string.Equals(result.Actual, "Warn", StringComparison.OrdinalIgnoreCase)) { result.Points = 1; result.Status = CompareStatus.Weakened; }
            else { result.Points = 0; result.Status = CompareStatus.Removed; }
            return result;
        }

        if (sid == "N2")
        {
            if (result.Actual == "1") { result.Points = 2; result.Status = CompareStatus.Match; }
            else if (result.Actual == "2") { result.Points = 3; result.Status = CompareStatus.Stronger; }
            else { result.Points = 1; result.Status = CompareStatus.Weakened; }
            return result;
        }

        if (sid == "1")
        {
            if (result.Actual == "2") { result.Points = 2; result.Status = CompareStatus.Match; }
            else if (result.Actual == "1") { result.Points = 1; result.Status = CompareStatus.Weakened; }
            else { result.Points = 0; result.Status = CompareStatus.Removed; }
            return result;
        }

        if (sid is "2" or "3")
        {
            if (!int.TryParse(result.Actual, out var n)) { result.Points = 0; result.Status = CompareStatus.Removed; }
            else if (n == 768) { result.Points = 2; result.Status = CompareStatus.Match; }
            else if (n >= 785) { result.Points = 3; result.Status = CompareStatus.Stronger; }
            else if (n > 0 && n < 768) { result.Points = 1; result.Status = CompareStatus.Weakened; }
            else { result.Points = 0; result.Status = CompareStatus.Removed; }
            return result;
        }

        if (result.Expected is not null && result.Actual == result.Expected)
        { result.Points = 2; result.Status = CompareStatus.Match; }
        else if (result.Expected is not null)
        {
            if (int.TryParse(result.Actual, out var a) && int.TryParse(result.Expected, out var e) && a > e && sid != "5")
            { result.Points = 3; result.Status = CompareStatus.Stronger; }
            else { result.Points = 1; result.Status = CompareStatus.Weakened; }
        }
        else { result.Points = 2; result.Status = CompareStatus.Match; }
        return result;
    }
}
