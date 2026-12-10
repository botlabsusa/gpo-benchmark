using System.Xml;
using GpoBenchmark.Core.Parsing;

namespace GpoBenchmark.Tests;

public sealed class GpResultParserTests : IDisposable
{
    readonly List<string> _files = new();

    string Write(string content)
    {
        var p = Path.GetTempFileName();
        File.WriteAllText(p, content);
        _files.Add(p);
        return p;
    }

    public void Dispose() { foreach (var f in _files) { try { File.Delete(f); } catch { } } }

    const string Ns = "http://schemas.microsoft.com/GroupPolicy/2006/07";

    [Fact]
    public void LooksLike_FileContainingRsop_ReturnsTrue()
    {
        Assert.True(GpResultParser.LooksLike(Write("<Rsop>Some content</Rsop>")));
    }

    [Fact]
    public void LooksLike_FileContainingGpoAndExtensionData_ReturnsTrue()
    {
        Assert.True(GpResultParser.LooksLike(Write("<GPO><ExtensionData>Some content</ExtensionData></GPO>")));
    }

    [Fact]
    public void LooksLike_FileWithGpoButNoExtensionData_ReturnsFalse()
    {
        Assert.False(GpResultParser.LooksLike(Write("<GPO>Only the name</GPO>")));
    }

    [Fact]
    public void LooksLike_UnrelatedXml_ReturnsFalse()
    {
        Assert.False(GpResultParser.LooksLike(Write("<SomeOtherTag>Content</SomeOtherTag>")));
    }

    [Fact]
    public void LooksLike_MissingFile_ReturnsFalseInsteadOfThrowing()
    {
        Assert.False(GpResultParser.LooksLike(Path.Combine(Path.GetTempPath(), "gpob-no-such-file-" + Guid.NewGuid().ToString("N") + ".xml")));
    }

    [Fact]
    public void LooksLike_OnlyInspectsTheFirst4000Characters()
    {
        var path = Write(new string(' ', 4100) + "<Rsop/>");
        Assert.False(GpResultParser.LooksLike(path));
    }

    [Fact]
    public void Parse_PolicyElementWithKeyValueNameAndValue_ProducesOneRegistryRule()
    {
        var path = Write($@"<?xml version='1.0' encoding='utf-8'?>
<Root xmlns='{Ns}'>
  <ExtensionData>
    <Policy>
      <Key>HKLM\Software\Contoso\Test</Key>
      <ValueName>Flag</ValueName>
      <Value>123</Value>
    </Policy>
  </ExtensionData>
</Root>");

        var doc = GpResultParser.Parse(path, "my-label");

        Assert.Equal("my-label", doc.BaselineId);
        var src = Assert.Single(doc.Sources);
        Assert.Equal("gpresult_xml", src.Type);
        Assert.Equal(path, src.Path);
        var rule = Assert.Single(doc.Rules);
        Assert.Equal("registry", rule.Kind);
        Assert.Equal("Computer", rule.Scope);
        Assert.Equal(@"HKLM\Software\Contoso\Test", rule.RegistryKey);
        Assert.Equal("Flag", rule.RegistryValue);
        Assert.Equal("Flag", rule.SettingName);
        Assert.Equal("123", rule.Data);
        Assert.Equal("gpresult", rule.SourceGpo);
        Assert.Equal(1, doc.Summary.Total);
    }

    [Fact]
    public void Parse_DefaultBaselineId_IsGpresult()
    {
        var path = Write("<Root><ExtensionData/></Root>");
        Assert.Equal("gpresult", GpResultParser.Parse(path).BaselineId);
    }

    [Fact]
    public void Parse_NoExtensionData_ReturnsEmptyRuleList()
    {
        var path = Write($"<Root xmlns='{Ns}'><OtherData>Some content</OtherData></Root>");
        var doc = GpResultParser.Parse(path);
        Assert.Empty(doc.Rules);
        Assert.Equal(0, doc.Summary.Total);
    }

    [Fact]
    public void Parse_PolicyWithoutKeyOrValueName_IsSkipped()
    {
        var path = Write($@"<Root xmlns='{Ns}'><ExtensionData><Policy><SomeOtherElement>x</SomeOtherElement></Policy></ExtensionData></Root>");
        Assert.Empty(GpResultParser.Parse(path).Rules);
    }

    [Fact]
    public void Parse_DuplicateKeyAndValueName_AreDeduplicated()
    {
        var one = @"<Policy><Key>HKLM\Software\Contoso\Test</Key><ValueName>Flag</ValueName><Value>1</Value></Policy>";
        var path = Write($"<Root><ExtensionData>{one}{one}</ExtensionData></Root>");
        Assert.Single(GpResultParser.Parse(path).Rules);
    }

    [Fact]
    public void Parse_RegistrySettingWithKeyAttribute_UsesAttributeValues()
    {
        var path = Write(@"<Root><ExtensionData><RegistrySetting Key=""HKLM\Software\Contoso\Test"" ValueName=""Flag""><Data>7</Data></RegistrySetting></ExtensionData></Root>");
        var rule = Assert.Single(GpResultParser.Parse(path).Rules);
        Assert.Equal(@"HKLM\Software\Contoso\Test", rule.RegistryKey);
        Assert.Equal("Flag", rule.RegistryValue);
        Assert.Equal("7", rule.Data);
    }

    [Fact]
    public void Parse_MalformedXml_ThrowsXmlException()
    {
        var path = Write("<Root><ExtensionData><Policy></ExtensionData>");
        Assert.Throws<XmlException>(() => GpResultParser.Parse(path));
    }

    [Fact]
    public void Parse_ExternalEntityInDoctype_IsNotResolved()
    {
        var secret = Write("TOP-SECRET-CONTENT");
        var uri = new Uri(secret).AbsoluteUri;
        var path = Write($@"<?xml version='1.0'?>
<!DOCTYPE Root [<!ENTITY ext SYSTEM '{uri}'>]>
<Root><ExtensionData><Policy><Key>HKLM\Software\Contoso\Test</Key><ValueName>Flag</ValueName><Value>&ext;</Value></Policy></ExtensionData></Root>");

        string? data = null;
        try { data = GpResultParser.Parse(path).Rules.FirstOrDefault()?.Data; }
        catch (XmlException) { /* refusing the document is also acceptable */ }

        Assert.DoesNotContain("TOP-SECRET-CONTENT", data ?? "");
    }
}
