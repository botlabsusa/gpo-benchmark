using System.Text.Json;
using System.Text.Json.Serialization;
using GpoBenchmark.Core.Model;

namespace GpoBenchmark.Core.Reports;

public static class JsonReportWriter
{
    public static void Write(ScoreReport report, string path)
    {
        var opts = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter() }
        };
        File.WriteAllText(path, JsonSerializer.Serialize(report, opts));
    }
}
