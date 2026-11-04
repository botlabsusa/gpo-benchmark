using System.Text.Json;
using System.Text.Json.Serialization;
using GpoBenchmark.Core.Model;

namespace GpoBenchmark.Core.Scoring;

public sealed class ScoringCatalog
{
    public int Version { get; set; }
    public string BaselineId { get; set; } = "";
    public Dictionary<string, string> Points { get; set; } = new();
    public List<CategoryDef> Categories { get; set; } = new();
    public List<string> Notes { get; set; } = new();
    public List<CatalogSetting> Settings { get; set; } = new();

    public static ScoringCatalog LoadEmbedded(string name = "catalog-win11-26h2-v2")
    {
        var res = $"GpoBenchmark.Scoring.{name}.json";
        var asm = typeof(ScoringCatalog).Assembly;
        using var s = asm.GetManifestResourceStream(res)
            ?? throw new FileNotFoundException(res);
        return JsonSerializer.Deserialize<ScoringCatalog>(s, BaselineStore.CreateOptions())
            ?? throw new InvalidDataException(res);
    }
}

public sealed class CategoryDef
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public int Weight { get; set; }
    public bool Scored { get; set; } = true;
}

public sealed class CatalogSetting
{
    public string Id { get; set; } = "";
    public string Cat { get; set; } = "";
    public string Setting { get; set; } = "";
    public string? GpoPath { get; set; }
    public string? MsLabel { get; set; }
    public string Kind { get; set; } = "registry";
    public List<RegLookup> Lookups { get; set; } = new();
    public string? SeceditItem { get; set; }
    public bool Scored { get; set; } = true;
    public Dictionary<string, JsonElement>? MsExpected { get; set; }
}

public sealed class RegLookup
{
    public string Hive { get; set; } = "HKLM";
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public string? Full { get; set; }
}
