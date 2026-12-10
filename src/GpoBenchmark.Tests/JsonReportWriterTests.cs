using System.Text;
using System.Text.Json;
using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Reports;

namespace GpoBenchmark.Tests;

public sealed class JsonReportWriterTests : IDisposable
{
    readonly string _path = Path.Combine(Path.GetTempPath(), "gpob-json-" + Guid.NewGuid().ToString("N") + ".json");

    public void Dispose() { try { File.Delete(_path); } catch { } }

    static ScoreReport Sample() => new()
    {
        BaselineId = "win11-25h2",
        CandidateLabel = "candidate-1",
        GeneratedAt = new DateTimeOffset(2026, 11, 4, 12, 0, 0, TimeSpan.FromHours(-6)),
        OverallScore = 85.5,
        CategoryScores = { ["cred"] = 100, ["auth"] = null },
        Categories = { new CategoryWeight { Key = "cred", Label = "Credential protection", Weight = 20 } },
        HighImpactRows =
        {
            new SettingResult { Id = "r1", Setting = "S", Category = "cred", Expected = "1", Actual = "1", Points = 2, Status = CompareStatus.Match }
        },
        FullBaseline = new FullBaselineMatch { Total = 10, Matched = 7, Missing = 2, Different = 1, MatchPercent = 70 }
    };

    [Fact]
    public void Write_ProducesIndentedCamelCaseJsonWithEnumNames()
    {
        JsonReportWriter.Write(Sample(), _path);
        var text = File.ReadAllText(_path);
        Assert.Contains("\"baselineId\": \"win11-25h2\"", text);
        Assert.Contains("\"overallScore\": 85.5", text);
        Assert.Contains("\"status\": \"Match\"", text);
        Assert.Contains("\n", text);
    }

    [Fact]
    public void WriteThenLoad_RoundTripsTheReport()
    {
        var original = Sample();
        JsonReportWriter.Write(original, _path);

        var loaded = JsonReportWriter.Load(_path);

        Assert.Equal(original.BaselineId, loaded.BaselineId);
        Assert.Equal(original.CandidateLabel, loaded.CandidateLabel);
        Assert.Equal(original.GeneratedAt, loaded.GeneratedAt);
        Assert.Equal(85.5, loaded.OverallScore);
        Assert.Equal(100, loaded.CategoryScores["cred"]);
        Assert.Null(loaded.CategoryScores["auth"]);
        var row = Assert.Single(loaded.HighImpactRows);
        Assert.Equal(CompareStatus.Match, row.Status);
        Assert.Equal(2, row.Points);
        Assert.Equal(7, loaded.FullBaseline.Matched);
        Assert.Equal(original.Attribution, loaded.Attribution);
    }

    [Fact]
    public void LoadFromJson_PropertyNamesAreCaseInsensitive()
    {
        var report = JsonReportWriter.LoadFromJson("{\"BASELINEID\": \"x\", \"OverallScore\": 12.5}");
        Assert.Equal("x", report.BaselineId);
        Assert.Equal(12.5, report.OverallScore);
    }

    [Fact]
    public void LoadFromJson_EnumAcceptedAsString()
    {
        var report = JsonReportWriter.LoadFromJson("{\"highImpactRows\":[{\"id\":\"r\",\"status\":\"Stronger\"}]}");
        Assert.Equal(CompareStatus.Stronger, report.HighImpactRows[0].Status);
    }

    [Fact]
    public void LoadFromJson_InvalidJson_ThrowsJsonException()
    {
        Assert.ThrowsAny<JsonException>(() => JsonReportWriter.LoadFromJson("{ invalid json }"));
    }

    [Fact]
    public void LoadFromJson_EmptyString_ThrowsJsonException()
    {
        Assert.ThrowsAny<JsonException>(() => JsonReportWriter.LoadFromJson(""));
    }

    [Fact]
    public void LoadFromJson_JsonNullLiteral_ThrowsInvalidDataExceptionIncludingLabel()
    {
        var ex = Assert.Throws<InvalidDataException>(() => JsonReportWriter.LoadFromJson("null", "my-label"));
        Assert.Contains("my-label", ex.Message);
    }

    [Fact]
    public void LoadFromStream_ValidStream_ReturnsReport()
    {
        var json = JsonSerializer.Serialize(Sample(), JsonReportWriter.Options);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var loaded = JsonReportWriter.LoadFromStream(stream);
        Assert.Equal("win11-25h2", loaded.BaselineId);
        Assert.Equal(85.5, loaded.OverallScore);
    }

    [Fact]
    public void LoadFromStream_LeavesTheStreamOpen()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("{}"));
        JsonReportWriter.LoadFromStream(stream);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void LoadFromStream_InvalidJson_ThrowsJsonException()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("{ invalid json }"));
        Assert.ThrowsAny<JsonException>(() => JsonReportWriter.LoadFromStream(stream));
    }

    [Fact]
    public void LoadFromStream_EmptyStream_ThrowsJsonException()
    {
        using var stream = new MemoryStream(Array.Empty<byte>());
        Assert.ThrowsAny<JsonException>(() => JsonReportWriter.LoadFromStream(stream));
    }

    [Fact]
    public void Load_MissingFile_ThrowsFileNotFoundException()
    {
        Assert.Throws<FileNotFoundException>(() => JsonReportWriter.Load(_path));
    }
}
