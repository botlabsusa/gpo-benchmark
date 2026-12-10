using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Parsing;
using Xunit;

namespace GpoBenchmark.Tests;

public class AuditCsvParserTests
{
    [Fact]
    public void Parse_Returns_Empty_List_When_File_Is_Empty()
    {
        var tempPath = Path.GetTempFileName();
        File.WriteAllText(tempPath, "");
        var result = AuditCsvParser.Parse(tempPath, "TestGPO");
        Assert.Empty(result);
        File.Delete(tempPath);
    }

    [Fact]
    public void Parse_Returns_Empty_List_When_File_Contains_Only_A_Newline()
    {
        var tempPath = Path.GetTempFileName();
        File.WriteAllText(tempPath, "\n");
        var result = AuditCsvParser.Parse(tempPath, "TestGPO");
        Assert.Empty(result);
        File.Delete(tempPath);
    }

    [Fact]
    public void Parse_Returns_Empty_List_When_Subcategory_GUID_Header_Is_Missing()
    {
        var tempPath = Path.GetTempFileName();
        File.WriteAllText(tempPath, "Subcategory,Setting Value\nTest,Enabled");
        var result = AuditCsvParser.Parse(tempPath, "TestGPO");
        Assert.Empty(result);
        File.Delete(tempPath);
    }

    [Fact]
    public void Parse_Parses_Valid_CSV_Correctly()
    {
        var tempPath = Path.GetTempFileName();
        File.WriteAllText(tempPath, @"Subcategory GUID,Subcategory,Setting Value
{12345678-1234-1234-1234-123456789012},Test Category,Enabled");
        var result = AuditCsvParser.Parse(tempPath, "TestGPO");
        Assert.Single(result);
        var rule = result[0];
        Assert.Equal("audit", rule.Kind);
        Assert.Equal("Computer", rule.Scope);
        Assert.Equal("Test Category", rule.SettingName);
        Assert.Equal("Computer Configuration/Windows Settings/Security Settings/Advanced Audit Policy Configuration", rule.GpoPath);
        Assert.Equal("Enabled", rule.Data);
        Assert.Equal("{12345678-1234-1234-1234-123456789012}", rule.AuditGuid);
        Assert.Equal("Test Category", rule.AuditName);
        Assert.Equal("TestGPO", rule.SourceGpo);
        Assert.Equal(tempPath, rule.SourceFile);
        File.Delete(tempPath);
    }

    [Fact]
    public void Parse_Ignores_Whitespace_Lines()
    {
        var tempPath = Path.GetTempFileName();
        File.WriteAllText(tempPath, @"Subcategory GUID,Subcategory,Setting Value

{12345678-1234-1234-1234-123456789012},Test Category,Enabled

");
        var result = AuditCsvParser.Parse(tempPath, "TestGPO");
        Assert.Single(result);
        File.Delete(tempPath);
    }

    [Fact]
    public void Parse_Ignores_Empty_GUIDs()
    {
        var tempPath = Path.GetTempFileName();
        File.WriteAllText(tempPath, @"Subcategory GUID,Subcategory,Setting Value
,Test Category,Enabled");
        var result = AuditCsvParser.Parse(tempPath, "TestGPO");
        Assert.Empty(result);
        File.Delete(tempPath);
    }

    [Fact]
    public void Parse_Handles_UTF8_With_BOM()
    {
        var tempPath = Path.GetTempFileName();
        var utf8Bytes = Encoding.UTF8.GetBytes("\uFEFFSubcategory GUID,Subcategory,Setting Value\n{12345678-1234-1234-1234-123456789012},Test Category,Enabled");
        File.WriteAllBytes(tempPath, utf8Bytes);
        var result = AuditCsvParser.Parse(tempPath, "TestGPO");
        Assert.Single(result);
        File.Delete(tempPath);
    }

    [Fact]
    public void Parse_Handles_UTF16LE_With_BOM()
    {
        var tempPath = Path.GetTempFileName();
        var text = "Machine Name,Policy Target,Subcategory,Subcategory GUID,Inclusion Setting,Exclusion Setting,Setting Value\r\n" +
                   ",System,Test Category,{12345678-1234-1234-1234-123456789012},Success,,1\r\n";
        var bytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(text)).ToArray();
        File.WriteAllBytes(tempPath, bytes);
        var result = AuditCsvParser.Parse(tempPath, "TestGPO");
        Assert.Single(result);
        Assert.Equal("{12345678-1234-1234-1234-123456789012}", result[0].AuditGuid);
        Assert.Equal("1", result[0].Data);
        File.Delete(tempPath);
    }

    [Fact]
    public void Parse_Handles_Quoted_Fields()
    {
        var tempPath = Path.GetTempFileName();
        File.WriteAllText(tempPath, @"Subcategory GUID,Subcategory,Setting Value
""{12345678-1234-1234-1234-123456789012}"",Test Category,Enabled");
        var result = AuditCsvParser.Parse(tempPath, "TestGPO");
        Assert.Single(result);
        File.Delete(tempPath);
    }

    [Fact]
    public void Parse_Handles_Missing_Columns()
    {
        var tempPath = Path.GetTempFileName();
        File.WriteAllText(tempPath, @"Subcategory GUID,Subcategory,Setting Value
{12345678-1234-1234-1234-123456789012},Test Category");
        var result = AuditCsvParser.Parse(tempPath, "TestGPO");
        Assert.Single(result);
        Assert.Equal("", result[0].Data); // Missing value should be empty string
        File.Delete(tempPath);
    }

    [Fact]
    public void Parse_Handles_Mixed_Case_Header_Names()
    {
        var tempPath = Path.GetTempFileName();
        File.WriteAllText(tempPath, @"subcategory guid,Subcategory,SETTING VALUE
{12345678-1234-1234-1234-123456789012},Test Category,Enabled");
        var result = AuditCsvParser.Parse(tempPath, "TestGPO");
        Assert.Single(result);
        File.Delete(tempPath);
    }
}
