using System.Text.Json;
using System.Text.Json.Serialization;
using GpoBenchmark.Core.Model;

namespace GpoBenchmark.Core.Reports;

public static class JsonReportWriter
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static void Write(ScoreReport report, string path) =>
        File.WriteAllText(path, JsonSerializer.Serialize(report, Options));

    public static ScoreReport Load(string path)
    {
        var json = File.ReadAllText(path);
        return LoadFromJson(json, path);
    }

    public static ScoreReport LoadFromJson(string json, string? label = null) =>
        JsonSerializer.Deserialize<ScoreReport>(json, Options)
        ?? throw new InvalidDataException("Could not deserialize ScoreReport" + (label is null ? "" : ": " + label));

    public static ScoreReport LoadFromStream(Stream stream, string? label = null)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        return LoadFromJson(reader.ReadToEnd(), label);
    }
}

