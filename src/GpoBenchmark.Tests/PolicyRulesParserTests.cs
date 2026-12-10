using GpoBenchmark.Core.Parsing;

namespace GpoBenchmark.Tests;

public sealed class PolicyRulesParserTests : IDisposable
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

    [Fact]
    public void Parse_ComputerConfigElement_MapsAllRegistryFields()
    {
        var path = Write(@"<PolicyRules>
  <ComputerConfig>
    <Key>Software\Contoso\Test</Key>
    <Value>Bar</Value>
    <RegType>REG_SZ</RegType>
    <RegData>testvalue</RegData>
    <PolicyName>TestGPO</PolicyName>
    <SourceFile>source-a.pol</SourceFile>
  </ComputerConfig>
</PolicyRules>");

        var rule = Assert.Single(PolicyRulesParser.Parse(path));

        Assert.Equal("registry", rule.Kind);
        Assert.Equal("Computer", rule.Scope);
        Assert.Equal("Bar", rule.SettingName);
        Assert.Equal(@"Software\Contoso\Test", rule.RegistryKey);
        Assert.Equal("Bar", rule.RegistryValue);
        Assert.Equal("REG_SZ", rule.RegistryType);
        Assert.Equal("testvalue", rule.Data);
        Assert.Equal("TestGPO", rule.SourceGpo);
        Assert.Equal("source-a.pol", rule.SourceFile);
        Assert.False(string.IsNullOrEmpty(rule.Id));
    }

    [Fact]
    public void Parse_UserConfigElement_GetsUserScope()
    {
        var path = Write(@"<PolicyRules><UserConfig><Key>Software\Contoso\Test</Key><Value>Flag</Value><RegType>REG_DWORD</RegType><RegData>1</RegData><PolicyName>UserGPO</PolicyName></UserConfig></PolicyRules>");
        var rule = Assert.Single(PolicyRulesParser.Parse(path));
        Assert.Equal("User", rule.Scope);
        Assert.Equal("registry", rule.Kind);
        Assert.Equal("REG_DWORD", rule.RegistryType);
        Assert.Equal("1", rule.Data);
    }

    [Fact]
    public void Parse_SecurityTemplateElement_SplitsLineItemOnFirstEquals()
    {
        var path = Write(@"<PolicyRules>
  <SecurityTemplate Section=""System Access"">
    <LineItem>MinimumPasswordLength=14</LineItem>
    <PolicyName>SecGPO</PolicyName>
    <SourceFile>sec.inf</SourceFile>
  </SecurityTemplate>
</PolicyRules>");

        var rule = Assert.Single(PolicyRulesParser.Parse(path));

        Assert.Equal("secedit", rule.Kind);
        Assert.Equal("Computer", rule.Scope);
        Assert.Equal("MinimumPasswordLength", rule.SettingName);
        Assert.Equal("MinimumPasswordLength", rule.SeceditItem);
        Assert.Equal("System Access", rule.SeceditSection);
        Assert.Equal("14", rule.Data);
        Assert.Equal("Computer Configuration/Windows Settings/Security Settings/System Access", rule.GpoPath);
        Assert.Equal("SecGPO", rule.SourceGpo);
        Assert.Equal("sec.inf", rule.SourceFile);
    }

    [Fact]
    public void Parse_SecurityTemplateLineItemWithoutEquals_HasEmptyData()
    {
        var path = Write(@"<PolicyRules><SecurityTemplate Section=""Service General Setting""><LineItem>Spooler</LineItem></SecurityTemplate></PolicyRules>");
        var rule = Assert.Single(PolicyRulesParser.Parse(path));
        Assert.Equal("Spooler", rule.SeceditItem);
        Assert.Equal("", rule.Data);
    }

    [Fact]
    public void Parse_SecurityTemplateLineItemWithEqualsInData_KeepsRemainderAsData()
    {
        var path = Write(@"<PolicyRules><SecurityTemplate Section=""Privilege Rights""><LineItem>SeExampleRight = *S-1-5-32-544,a=b</LineItem></SecurityTemplate></PolicyRules>");
        var rule = Assert.Single(PolicyRulesParser.Parse(path));
        Assert.Equal("SeExampleRight", rule.SeceditItem);
        Assert.Equal("*S-1-5-32-544,a=b", rule.Data);
    }

    [Fact]
    public void Parse_AuditSubcategoryElement_MapsGuidNameAndSetting()
    {
        var path = Write(@"<PolicyRules>
  <AuditSubcategory>
    <GUID>{0cce923f-69ae-11d9-bed3-505054503030}</GUID>
    <Name>Credential Validation</Name>
    <Setting>3</Setting>
    <PolicyName>AuditGPO</PolicyName>
    <SourceFile>audit.csv</SourceFile>
  </AuditSubcategory>
</PolicyRules>");

        var rule = Assert.Single(PolicyRulesParser.Parse(path));

        Assert.Equal("audit", rule.Kind);
        Assert.Equal("Computer", rule.Scope);
        Assert.Equal("Credential Validation", rule.SettingName);
        Assert.Equal("Credential Validation", rule.AuditName);
        Assert.Equal("{0cce923f-69ae-11d9-bed3-505054503030}", rule.AuditGuid);
        Assert.Equal("3", rule.Data);
        Assert.Equal("Computer Configuration/Windows Settings/Security Settings/Advanced Audit Policy Configuration", rule.GpoPath);
        Assert.Equal("AuditGPO", rule.SourceGpo);
        Assert.Equal("audit.csv", rule.SourceFile);
    }

    [Fact]
    public void Parse_MissingChildElements_FallBackToEmptyStringsAndInputPathAsSource()
    {
        var path = Write("<PolicyRules><ComputerConfig></ComputerConfig></PolicyRules>");
        var rule = Assert.Single(PolicyRulesParser.Parse(path));
        Assert.Equal("", rule.RegistryKey);
        Assert.Equal("", rule.RegistryValue);
        Assert.Equal("", rule.RegistryType);
        Assert.Equal("", rule.Data);
        Assert.Equal("", rule.SourceGpo);
        Assert.Equal(path, rule.SourceFile);
    }

    [Fact]
    public void Parse_LeadingByteOrderMark_IsIgnored()
    {
        var path = Write("\uFEFF<PolicyRules><ComputerConfig><Key>Software\\Contoso\\Test</Key><Value>V</Value></ComputerConfig></PolicyRules>");
        var rule = Assert.Single(PolicyRulesParser.Parse(path));
        Assert.Equal(@"Software\Contoso\Test", rule.RegistryKey);
    }

    [Fact]
    public void Parse_FragmentWithoutPolicyRulesRoot_IsWrappedAutomatically()
    {
        var path = Write(@"<ComputerConfig><Key>Software\Contoso\Test</Key><Value>V</Value></ComputerConfig>
<UserConfig><Key>Software\Contoso\Test</Key><Value>W</Value></UserConfig>");
        var rules = PolicyRulesParser.Parse(path);
        Assert.Equal(2, rules.Count);
        Assert.Equal("Computer", rules[0].Scope);
        Assert.Equal("User", rules[1].Scope);
    }

    [Fact]
    public void Parse_UnknownElements_AreIgnored()
    {
        var path = Write(@"<PolicyRules><Comment>hello</Comment><ComputerConfig><Key>Software\Contoso\Test</Key><Value>V</Value></ComputerConfig></PolicyRules>");
        Assert.Single(PolicyRulesParser.Parse(path));
    }

    [Fact]
    public void Parse_EmptyFile_ReturnsEmptyList()
    {
        Assert.Empty(PolicyRulesParser.Parse(Write("")));
    }

    [Fact]
    public void Parse_MalformedXml_ThrowsXmlException()
    {
        var path = Write("<PolicyRules><ComputerConfig><Key>Test</Key></PolicyRules>");
        Assert.Throws<System.Xml.XmlException>(() => PolicyRulesParser.Parse(path));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("")]
    public void Parse_WildcardOrEmptyValueName_UsesLastKeySegmentAsSettingName(string value)
    {
        var path = Write($@"<PolicyRules><ComputerConfig><Key>Software\Contoso\Test\Leaf</Key><Value>{value}</Value></ComputerConfig></PolicyRules>");
        var rule = Assert.Single(PolicyRulesParser.Parse(path));
        Assert.Equal("Leaf", rule.SettingName);
    }

    [Fact]
    public void Parse_MultipleEntries_AreReturnedInDocumentOrder()
    {
        var path = Write(@"<PolicyRules>
<ComputerConfig><Key>Software\Contoso\A</Key><Value>1</Value></ComputerConfig>
<UserConfig><Key>Software\Contoso\B</Key><Value>2</Value></UserConfig>
<SecurityTemplate Section=""System Access""><LineItem>X=1</LineItem></SecurityTemplate>
</PolicyRules>");
        var rules = PolicyRulesParser.Parse(path);
        Assert.Equal(new[] { "registry", "registry", "secedit" }, rules.Select(r => r.Kind).ToArray());
        Assert.Equal(new[] { "Computer", "User", "Computer" }, rules.Select(r => r.Scope).ToArray());
    }

    [Fact]
    public void Parse_SameInputTwice_YieldsSameRuleIds()
    {
        var path = Write(@"<PolicyRules><ComputerConfig><Key>Software\Contoso\A</Key><Value>1</Value></ComputerConfig></PolicyRules>");
        Assert.Equal(PolicyRulesParser.Parse(path)[0].Id, PolicyRulesParser.Parse(path)[0].Id);
    }

    [Fact]
    public void Parse_RealMicrosoftPolicyRulesSnippet_Parses()
    {
        // Structure copied from the shipped Microsoft SCT .PolicyRules layout (element names only).
        var path = Write(@"<PolicyRules>
<ComputerConfig><Key>Software\Policies\Microsoft\Internet Explorer\Download</Key><Value>RunInvalidSignatures</Value><RegType>REG_DWORD</RegType><RegData>0</RegData><SourceFile>x\registry.pol</SourceFile><PolicyName>MSFT Internet Explorer 11 - Computer</PolicyName></ComputerConfig>
<SecurityTemplate Section=""System Access""><LineItem>LSAAnonymousNameLookup=0</LineItem><SourceFile>x\GptTmpl.inf</SourceFile><PolicyName>MSFT Windows Server 2022 - Domain Controller</PolicyName></SecurityTemplate>
</PolicyRules>");
        var rules = PolicyRulesParser.Parse(path);
        Assert.Equal(2, rules.Count);
        Assert.Equal("RunInvalidSignatures", rules[0].RegistryValue);
        Assert.Equal("LSAAnonymousNameLookup", rules[1].SeceditItem);
        Assert.Equal("0", rules[1].Data);
    }
}
