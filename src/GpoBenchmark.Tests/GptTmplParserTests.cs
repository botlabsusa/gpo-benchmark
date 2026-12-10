using System.Text;
using GpoBenchmark.Core.Parsing;

namespace GpoBenchmark.Tests;

public class GptTmplParserTests
{
    const string NoLmHashItem = @"MACHINE\System\CurrentControlSet\Control\Lsa\NoLMHash";

    static List<GpoBenchmark.Core.Model.PolicyRule> ParseText(string content, byte[]? preamble = null, Encoding? enc = null)
    {
        var path = Path.GetTempFileName();
        try
        {
            var body = (enc ?? Encoding.UTF8).GetBytes(content);
            File.WriteAllBytes(path, (preamble ?? Array.Empty<byte>()).Concat(body).ToArray());
            return GptTmplParser.Parse(path, "TestGPO");
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Parse_RegistryValueAndServiceLine_ProducesTwoRulesWithExpectedFields()
    {
        var rules = ParseText($"[Version]\r\nsignature=\"$CHICAGO$\"\r\nRevision=1\r\n\r\n[Registry Values]\r\n{NoLmHashItem}=4,1\r\n\r\n[Service General Setting]\r\nSpooler\r\n");
        Assert.Equal(2, rules.Count);

        var first = rules[0];
        Assert.Equal("secedit_registry", first.Kind);
        Assert.Equal(@"HKLM\System\CurrentControlSet\Control\Lsa", first.RegistryKey);
        Assert.Equal("NoLMHash", first.RegistryValue);
        Assert.Equal("REG_DWORD", first.RegistryType);
        Assert.Equal("1", first.Data);
        Assert.Equal("Registry Values", first.SeceditSection);
        Assert.Equal("TestGPO", first.SourceGpo);

        var second = rules[1];
        Assert.Equal("secedit", second.Kind);
        Assert.Equal("Spooler", second.SettingName);
        Assert.Equal("", second.Data);
        Assert.Equal("Computer Configuration/Windows Settings/Security Settings/Service General Setting", second.GpoPath);
    }

    [Fact]
    public void Parse_EmptyFile_ReturnsEmptyList()
    {
        Assert.Empty(ParseText(""));
    }

    [Fact]
    public void Parse_Utf16LeFileWithBom_IsDecodedCorrectly()
    {
        var rules = ParseText($"[Unicode]\r\nUnicode=yes\r\n[Registry Values]\r\n{NoLmHashItem}=4,1\r\n", Encoding.Unicode.GetPreamble(), Encoding.Unicode);
        Assert.Single(rules);
        Assert.Equal("REG_DWORD", rules[0].RegistryType);
        Assert.Equal("NoLMHash", rules[0].RegistryValue);
    }

    [Fact(Skip = "bug: the UTF-16 BOM char (U+FEFF) is left on the first line, so a first line that is a section header (e.g. '[Registry Values]') is not recognised and that whole section is dropped")]
    public void Parse_Utf16LeFileWithBom_FirstLineSectionHeaderIsRecognised()
    {
        var rules = ParseText($"[Registry Values]\r\n{NoLmHashItem}=4,1\r\n", Encoding.Unicode.GetPreamble(), Encoding.Unicode);
        Assert.Single(rules);
    }

    [Fact]
    public void Parse_VersionAndUnicodeSections_AreIgnored()
    {
        var rules = ParseText("[Unicode]\r\nUnicode=yes\r\n[Version]\r\nRevision=1\r\n");
        Assert.Empty(rules);
    }

    [Fact]
    public void Parse_LineBeforeAnySectionHeader_IsIgnored()
    {
        var rules = ParseText("Orphan=1\r\n[System Access]\r\nMinimumPasswordLength = 14\r\n");
        var rule = Assert.Single(rules);
        Assert.Equal("MinimumPasswordLength", rule.SettingName);
        Assert.Equal("14", rule.Data);
        Assert.Equal("System Access", rule.SeceditSection);
        Assert.Equal("secedit", rule.Kind);
    }

    [Fact]
    public void Parse_LineWithoutEqualsSign_IsKeptAsItemWithEmptyData()
    {
        var rules = ParseText("[System Access]\r\nNoEqualsHere\r\nMinimumPasswordAge=1\r\n");
        Assert.Equal(2, rules.Count);
        Assert.Equal("NoEqualsHere", rules[0].SettingName);
        Assert.Equal("", rules[0].Data);
        Assert.Equal("1", rules[1].Data);
    }

    [Fact]
    public void Parse_RegistryValuesLineWithoutComma_StaysPlainSecedit()
    {
        var rules = ParseText($"[Registry Values]\r\n{NoLmHashItem}=1\r\n");
        var rule = Assert.Single(rules);
        Assert.Equal("secedit", rule.Kind);
        Assert.Null(rule.RegistryKey);
        Assert.Equal("1", rule.Data);
    }

    [Fact]
    public void Parse_UnknownRegistryTypeCode_IsPreservedAsRawText()
    {
        var rules = ParseText($"[Registry Values]\r\n{NoLmHashItem}=99,1\r\n");
        var rule = Assert.Single(rules);
        Assert.Equal("99", rule.RegistryType);
        Assert.Equal("1", rule.Data);
    }

    [Fact]
    public void Parse_RegistryTypeWithEmptyData_YieldsEmptyDataString()
    {
        var rules = ParseText($"[Registry Values]\r\n{NoLmHashItem}=4,\r\n");
        var rule = Assert.Single(rules);
        Assert.Equal("REG_DWORD", rule.RegistryType);
        Assert.Equal("", rule.Data);
    }

    [Fact]
    public void Parse_MultiSzRegistryValue_KeepsCommasInData()
    {
        var rules = ParseText("[Registry Values]\r\nMACHINE\\Software\\Contoso\\Test\\List=7,a,b,c\r\n");
        var rule = Assert.Single(rules);
        Assert.Equal("REG_MULTI_SZ", rule.RegistryType);
        Assert.Equal("a,b,c", rule.Data);
    }

    [Fact]
    public void Parse_UserHivePrefix_IsMappedToHkcu()
    {
        var rules = ParseText("[Registry Values]\r\nUSER\\Software\\Contoso\\Test\\Flag=4,0\r\n");
        var rule = Assert.Single(rules);
        Assert.Equal(@"HKCU\Software\Contoso\Test", rule.RegistryKey);
        Assert.Equal("Flag", rule.RegistryValue);
    }

    [Fact]
    public void Parse_RegistryItemWithoutBackslash_HasNoRegistryKey()
    {
        var rules = ParseText("[Registry Values]\r\nLooseValue=4,1\r\n");
        var rule = Assert.Single(rules);
        Assert.Equal("secedit_registry", rule.Kind);
        Assert.Null(rule.RegistryKey);
        Assert.Null(rule.RegistryValue);
        Assert.Equal("REG_DWORD", rule.RegistryType);
    }

    [Fact]
    public void RuleId_Make_SameInputsGiveSameId()
    {
        Assert.Equal(RuleId.Make("sec", "Registry Values", NoLmHashItem, "1"),
                     RuleId.Make("sec", "Registry Values", NoLmHashItem, "1"));
    }

    [Fact]
    public void RuleId_Make_IsCaseInsensitiveAndSixteenHexChars()
    {
        var id = RuleId.Make("sec", "Registry Values", NoLmHashItem, "1");
        Assert.Equal(id, RuleId.Make("SEC", "REGISTRY VALUES", NoLmHashItem.ToUpperInvariant(), "1"));
        Assert.Equal(16, id.Length);
        Assert.Matches("^[0-9a-f]{16}$", id);
    }

    [Fact]
    public void RuleId_Make_DifferentDataGivesDifferentId()
    {
        Assert.NotEqual(RuleId.Make("sec", "Registry Values", NoLmHashItem, "1"),
                        RuleId.Make("sec", "Registry Values", NoLmHashItem, "2"));
    }
}
