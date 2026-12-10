using GpoBenchmark.Core.Parsing;

namespace GpoBenchmark.Tests;

public sealed class InputLoaderTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "gpob-loader-" + Guid.NewGuid().ToString("N"));

    public InputLoaderTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    string WriteFile(string name, string content)
    {
        var p = Path.Combine(_dir, name);
        File.WriteAllText(p, content);
        return p;
    }

    const string OneRule = @"<ComputerConfig><Key>Software\Contoso\Test</Key><Value>Flag</Value><RegType>REG_DWORD</RegType><RegData>1</RegData></ComputerConfig>";

    [Fact]
    public void Load_BaselineJsonFile_UsesBaselineIdFromTheFileNotTheLabel()
    {
        var path = WriteFile("baseline.json", @"{""baseline_id"": ""from-file"", ""rules"": []}");
        var doc = InputLoader.Load(path, "label-ignored");
        Assert.Equal("from-file", doc.BaselineId);
        Assert.Empty(doc.Rules);
    }

    [Fact]
    public void Load_PolicyRulesExtension_ParsesAsPolicyRules()
    {
        var path = WriteFile("test.PolicyRules", "<PolicyRules>" + OneRule + "</PolicyRules>");
        var doc = InputLoader.Load(path, "mine");
        Assert.Equal("mine", doc.BaselineId);
        var src = Assert.Single(doc.Sources);
        Assert.Equal("policyrules", src.Type);
        Assert.Equal(path, src.Path);
        Assert.Single(doc.Rules);
        Assert.Equal(1, doc.Summary.Total);
    }

    [Fact]
    public void Load_PolicyRulesExtensionIsCaseInsensitive()
    {
        var path = WriteFile("test.policyrules", "<PolicyRules>" + OneRule + "</PolicyRules>");
        Assert.Equal("policyrules", InputLoader.Load(path).Sources[0].Type);
    }

    [Fact]
    public void Load_XmlFileContainingComputerConfig_IsTreatedAsPolicyRules()
    {
        var path = WriteFile("rules.xml", "<PolicyRules>" + OneRule + "</PolicyRules>");
        var doc = InputLoader.Load(path, "mine");
        Assert.Equal("policyrules", doc.Sources[0].Type);
        Assert.Single(doc.Rules);
    }

    [Fact]
    public void Load_PolicyRulesWithDuplicateEntries_AreDeduplicated()
    {
        var path = WriteFile("dupes.PolicyRules", "<PolicyRules>" + OneRule + OneRule + "</PolicyRules>");
        Assert.Single(InputLoader.Load(path).Rules);
    }

    [Fact]
    public void Load_XmlFileWithExtensionData_IsTreatedAsGpresultReport()
    {
        var path = WriteFile("report.xml", @"<Rsop><ExtensionData><Policy><Key>HKLM\Software\Contoso\Test</Key><ValueName>Flag</ValueName><Value>1</Value></Policy></ExtensionData></Rsop>");
        var doc = InputLoader.Load(path, "mine");
        Assert.Equal("mine", doc.BaselineId);
        Assert.Equal("gpresult_xml", doc.Sources[0].Type);
        Assert.Single(doc.Rules);
    }

    [Fact]
    public void Load_FolderWithGposSubfolder_ParsesAsGpoBackup()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "GPOs"));
        var doc = InputLoader.Load(_dir, "mine");
        Assert.Equal("mine", doc.BaselineId);
        Assert.Equal("gpo_backup", doc.Sources[0].Type);
        Assert.Equal(_dir, doc.Sources[0].Path);
    }

    [Fact]
    public void Load_FolderWithBkupInfoXml_ParsesAsSingleGpoBackup()
    {
        File.WriteAllText(Path.Combine(_dir, "bkupInfo.xml"), "<BackupInst/>");
        var doc = InputLoader.Load(_dir, "mine");
        Assert.Equal("gpo_backup", doc.Sources[0].Type);
        Assert.Empty(doc.Rules);
    }

    [Fact]
    public void Load_GpoBackupNestedOneLevelDown_IsFound()
    {
        var nested = Path.Combine(_dir, "extracted-pack");
        Directory.CreateDirectory(Path.Combine(nested, "GPOs"));
        var doc = InputLoader.Load(_dir, "mine");
        Assert.Equal(nested, doc.Sources[0].Path);
    }

    [Fact]
    public void Load_FolderWithoutGpoBackup_ThrowsInvalidOperationException()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => InputLoader.Load(_dir));
        Assert.Contains("No GPO backup found", ex.Message);
    }

    [Fact]
    public void Load_MissingPath_ThrowsFileNotFoundException()
    {
        Assert.Throws<FileNotFoundException>(() => InputLoader.Load(Path.Combine(_dir, "missing.xml")));
    }

    [Fact]
    public void Load_UnrecognizedFile_ThrowsInvalidOperationException()
    {
        var path = WriteFile("test.unknown", "some content");
        var ex = Assert.Throws<InvalidOperationException>(() => InputLoader.Load(path));
        Assert.Contains("Unrecognized input", ex.Message);
    }

    [Fact]
    public void Load_XmlFileThatIsNeitherPolicyRulesNorGpresult_ThrowsInvalidOperationException()
    {
        var path = WriteFile("other.xml", "<Something>else</Something>");
        Assert.Throws<InvalidOperationException>(() => InputLoader.Load(path));
    }
}
