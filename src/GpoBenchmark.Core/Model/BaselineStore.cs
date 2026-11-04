using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GpoBenchmark.Core.Model;

public static class BaselineStore
{
    static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    // Our Python JSON uses snake_case keys — map explicitly
    static readonly JsonSerializerOptions OptsSnake = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public static IReadOnlyList<string> ListIds()
    {
        var asm = typeof(BaselineStore).Assembly;
        return asm.GetManifestResourceNames()
            .Where(n => n.StartsWith("GpoBenchmark.Baselines.", StringComparison.Ordinal)
                        && n.EndsWith(".json", StringComparison.Ordinal)
                        && !n.EndsWith("INDEX.json", StringComparison.Ordinal))
            .Select(n => n["GpoBenchmark.Baselines.".Length..^".json".Length])
            .OrderBy(s => s)
            .ToList();
    }

    public static BaselineDocument Load(string baselineId)
    {
        var name = $"GpoBenchmark.Baselines.{baselineId}.json";
        var asm = typeof(BaselineStore).Assembly;
        using var s = asm.GetManifestResourceStream(name)
            ?? throw new FileNotFoundException($"Embedded baseline not found: {baselineId}. Available: {string.Join(", ", ListIds())}");
        return JsonSerializer.Deserialize<BaselineDocument>(s, CreateOptions())
            ?? throw new InvalidDataException($"Failed to deserialize {baselineId}");
    }

    public static BaselineDocument LoadFromFile(string path)
    {
        using var s = File.OpenRead(path);
        return JsonSerializer.Deserialize<BaselineDocument>(s, CreateOptions())
            ?? throw new InvalidDataException(path);
    }

    public static JsonSerializerOptions CreateOptions()
    {
        var o = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };
        o.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
        return o;
    }
}
