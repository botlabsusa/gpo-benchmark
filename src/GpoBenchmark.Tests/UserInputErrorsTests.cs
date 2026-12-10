using System.Text.Json;
using System.Xml;
using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Parsing;

namespace GpoBenchmark.Tests;

public sealed class UserInputErrorsTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "gpob-uie-" + Guid.NewGuid().ToString("N"));

    public UserInputErrorsTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void MissingInputFile_IsAUserInputError()
    {
        var ex = Assert.ThrowsAny<Exception>(() => InputLoader.Load(Path.Combine(_dir, "missing.xml")));
        Assert.True(UserInputErrors.IsUserInputError(ex));
    }

    [Fact]
    public void MalformedBaselineJsonFile_IsAUserInputError()
    {
        var p = Path.Combine(_dir, "bad.json");
        File.WriteAllText(p, "{ not json");
        var ex = Assert.ThrowsAny<Exception>(() => BaselineStore.LoadFromFile(p));
        Assert.IsAssignableFrom<JsonException>(ex);
        Assert.True(UserInputErrors.IsUserInputError(ex));
    }

    [Fact]
    public void UnrecognizedInputFile_IsAUserInputError()
    {
        var p = Path.Combine(_dir, "x.txt");
        File.WriteAllText(p, "hello");
        Assert.True(UserInputErrors.IsUserInputError(Assert.ThrowsAny<Exception>(() => InputLoader.Load(p))));
    }

    [Fact]
    public void UnknownBundledBaselineId_IsAUserInputError()
    {
        Assert.True(UserInputErrors.IsUserInputError(Assert.ThrowsAny<Exception>(() => BaselineStore.Load("no-such-baseline"))));
    }

    [Fact]
    public void MalformedPolicyRulesXml_IsAUserInputError()
    {
        var p = Path.Combine(_dir, "bad.PolicyRules");
        File.WriteAllText(p, "<PolicyRules><ComputerConfig></PolicyRules>");
        var ex = Assert.ThrowsAny<Exception>(() => InputLoader.Load(p));
        Assert.IsType<XmlException>(ex);
        Assert.True(UserInputErrors.IsUserInputError(ex));
    }

    [Theory]
    [MemberData(nameof(ProgrammingErrors))]
    public void ProgrammingErrors_AreNotClassifiedAsUserInputErrors(Exception ex)
    {
        Assert.False(UserInputErrors.IsUserInputError(ex));
    }

    public static IEnumerable<object[]> ProgrammingErrors() => new[]
    {
        new object[] { new NullReferenceException() },
        new object[] { new ArgumentOutOfRangeException("x") },
        new object[] { new IndexOutOfRangeException() },
        new object[] { new OutOfMemoryException() }
    };
}
