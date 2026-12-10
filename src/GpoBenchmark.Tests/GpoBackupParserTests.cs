using System.Text;
using GpoBenchmark.Core.Model;
using GpoBenchmark.Core.Parsing;

namespace GpoBenchmark.Tests;

public sealed class GpoBackupParserTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "gpob-test-" + Guid.NewGuid().ToString("N"));

    public GpoBackupParserTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    static void WriteBkupInfo(string gpoDir, string? displayName)
    {
        Directory.CreateDirectory(gpoDir);
        var xml = displayName is null ? "<BackupInst/>" : $"<BackupInst><GPODisplayName><![CDATA[{displayName}]]></GPODisplayName></BackupInst>";
        File.WriteAllText(Path.Combine(gpoDir, "bkupInfo.xml"), xml);
    }

    static byte[] BuildPol(params (string key, string value, uint type, byte[] data)[] entries)
    {
        var ms = new MemoryStream();
        void Raw(params byte[] b) => ms.Write(b, 0, b.Length);
        void Ch(char c) => Raw(Encoding.Unicode.GetBytes(new[] { c }));
        void Str(string s) { Raw(Encoding.Unicode.GetBytes(s)); Raw(0, 0); }
        Raw((byte)'P', (byte)'R', (byte)'e', (byte)'g', 1, 0, 0, 0);
        foreach (var e in entries)
        {
            Ch('['); Str(e.key); Ch(';'); Str(e.value); Ch(';');
            Raw(BitConverter.GetBytes(e.type)); Ch(';');
            Raw(BitConverter.GetBytes((uint)e.data.Length)); Ch(';');
            Raw(e.data); Ch(']');
        }
        return ms.ToArray();
    }

    string MakeGpo(string name, string? displayName, byte[]? machinePol = null, string? gptTmpl = null, string? auditCsv = null)
    {
        var gdir = Path.Combine(_root, "GPOs", name);
        WriteBkupInfo(gdir, displayName);
        var machine = Path.Combine(gdir, "DomainSysvol", "GPO", "Machine");
        Directory.CreateDirectory(machine);
        if (machinePol is not null) File.WriteAllBytes(Path.Combine(machine, "registry.pol"), machinePol);
        if (gptTmpl is not null)
        {
            var d = Path.Combine(machine, "microsoft", "windows nt", "SecEdit");
            Directory.CreateDirectory(d);
            File.WriteAllText(Path.Combine(d, "GptTmpl.inf"), gptTmpl);
        }
        if (auditCsv is not null)
        {
            var d = Path.Combine(machine, "microsoft", "windows nt", "Audit");
            Directory.CreateDirectory(d);
            File.WriteAllText(Path.Combine(d, "audit.csv"), auditCsv);
        }
        return gdir;
    }

    [Fact]
    public void ParseRoot_GposFolderWithEmptyGpo_ReturnsCandidateDocumentWithNoRules()
    {
        MakeGpo("{AAAA}", "Test GPO");
        var doc = GpoBackupParser.ParseRoot(_root);
        Assert.Equal("candidate", doc.BaselineId);
        var src = Assert.Single(doc.Sources);
        Assert.Equal("gpo_backup", src.Type);
        Assert.Equal(_root, src.Path);
        Assert.Empty(doc.Rules);
        Assert.Equal(0, doc.Summary.Total);
    }

    [Fact]
    public void ParseRoot_CustomBaselineId_IsUsed()
    {
        MakeGpo("{AAAA}", "Test GPO");
        Assert.Equal("my-id", GpoBackupParser.ParseRoot(_root, "my-id").BaselineId);
    }

    [Fact]
    public void ParseRoot_SingleGpoFolderWithoutGposSubfolder_IsAccepted()
    {
        var single = Path.Combine(_root, "single");
        WriteBkupInfo(single, "Single");
        Directory.CreateDirectory(Path.Combine(single, "DomainSysvol", "GPO", "Machine"));
        var doc = GpoBackupParser.ParseRoot(single);
        Assert.Empty(doc.Rules);
        Assert.Equal(single, doc.Sources[0].Path);
    }

    [Fact]
    public void ParseRoot_FolderWithoutGposOrBkupInfo_ThrowsDirectoryNotFound()
    {
        var empty = Path.Combine(_root, "empty");
        Directory.CreateDirectory(empty);
        var ex = Assert.Throws<DirectoryNotFoundException>(() => GpoBackupParser.ParseRoot(empty));
        Assert.Contains("No GPOs/", ex.Message);
    }

    [Fact]
    public void ParseRoot_NonexistentFolder_ThrowsDirectoryNotFound()
    {
        Assert.Throws<DirectoryNotFoundException>(() => GpoBackupParser.ParseRoot(Path.Combine(_root, "does-not-exist")));
    }

    [Fact]
    public void ParseRoot_SkipsGpoSubfoldersWithoutBkupInfo()
    {
        MakeGpo("{AAAA}", "Has Info", gptTmpl: "[System Access]\r\nMinimumPasswordLength = 14\r\n");
        var orphan = Path.Combine(_root, "GPOs", "{BBBB}", "DomainSysvol", "GPO", "Machine", "microsoft", "windows nt", "SecEdit");
        Directory.CreateDirectory(orphan);
        File.WriteAllText(Path.Combine(orphan, "GptTmpl.inf"), "[System Access]\r\nMinimumPasswordAge = 1\r\n");
        var doc = GpoBackupParser.ParseRoot(_root);
        var rule = Assert.Single(doc.Rules);
        Assert.Equal("MinimumPasswordLength", rule.SeceditItem);
    }

    [Fact]
    public void ParseOneGpo_WithRegistryPolGptTmplAndAuditCsv_ReturnsAllThreeKinds()
    {
        var pol = BuildPol((@"Software\Contoso\Test", "Flag", 4, BitConverter.GetBytes(1u)));
        var gdir = MakeGpo("{AAAA}", "Test GPO", pol,
            "[System Access]\r\nMinimumPasswordLength = 14\r\n",
            "Machine Name,Policy Target,Subcategory,Subcategory GUID,Inclusion Setting,Exclusion Setting,Setting Value\r\n,System,Credential Validation,{0CCE923F-69AE-11D9-BED3-505054503030},Success,,1\r\n");

        var rules = GpoBackupParser.ParseOneGpo(gdir);

        var reg = Assert.Single(rules, r => r.Kind == "registry");
        Assert.Equal("Computer", reg.Scope);
        Assert.Equal(@"Software\Contoso\Test", reg.RegistryKey);
        Assert.Equal("Flag", reg.RegistryValue);
        Assert.Equal("REG_DWORD", reg.RegistryType);
        Assert.Equal("1", reg.Data);
        Assert.Equal("Flag", reg.SettingName);
        Assert.Equal("Test GPO", reg.SourceGpo);

        var sec = Assert.Single(rules, r => r.Kind == "secedit");
        Assert.Equal("MinimumPasswordLength", sec.SeceditItem);
        Assert.Equal("14", sec.Data);

        var aud = Assert.Single(rules, r => r.Kind == "audit");
        Assert.Equal("{0CCE923F-69AE-11D9-BED3-505054503030}", aud.AuditGuid);
        Assert.Equal("1", aud.Data);
        Assert.All(rules, r => Assert.Equal("Test GPO", r.SourceGpo));
    }

    [Fact]
    public void ParseOneGpo_UserSideRegistryPol_GetsUserScope()
    {
        var gdir = MakeGpo("{AAAA}", "Test GPO");
        var user = Path.Combine(gdir, "DomainSysvol", "GPO", "User");
        Directory.CreateDirectory(user);
        File.WriteAllBytes(Path.Combine(user, "registry.pol"),
            BuildPol((@"Software\Contoso\Test", "UserFlag", 4, BitConverter.GetBytes(0u))));
        var rule = Assert.Single(GpoBackupParser.ParseOneGpo(gdir));
        Assert.Equal("User", rule.Scope);
        Assert.Equal("UserFlag", rule.RegistryValue);
    }

    [Fact]
    public void ParseOneGpo_RegistryPolEntryWithWildcardValue_UsesKeyLeafAsSettingName()
    {
        var gdir = MakeGpo("{AAAA}", "Test GPO",
            BuildPol((@"Software\Contoso\Test\Leaf", "*", 1, Encoding.Unicode.GetBytes("x\0"))));
        var rule = Assert.Single(GpoBackupParser.ParseOneGpo(gdir));
        Assert.Equal("Leaf", rule.SettingName);
    }

    [Fact]
    public void ParseOneGpo_NoPolicyFiles_ReturnsEmptyList()
    {
        var gdir = MakeGpo("{AAAA}", "Test GPO");
        Assert.Empty(GpoBackupParser.ParseOneGpo(gdir));
    }

    [Fact]
    public void ParseOneGpo_MissingDisplayNameElement_FallsBackToFolderName()
    {
        var gdir = MakeGpo("{CCCC}", null, gptTmpl: "[System Access]\r\nMinimumPasswordLength = 14\r\n");
        var rule = Assert.Single(GpoBackupParser.ParseOneGpo(gdir));
        Assert.Equal("{CCCC}", rule.SourceGpo);
    }

    [Fact]
    public void ParseOneGpo_RegistryPolWithBadHeader_ThrowsInvalidDataException()
    {
        var gdir = MakeGpo("{AAAA}", "Test GPO", new byte[] { 1, 2, 3 });
        Assert.Throws<InvalidDataException>(() => GpoBackupParser.ParseOneGpo(gdir));
    }

    [Fact]
    public void Dedupe_DuplicateRegistryRules_KeepsOneAndLastWins()
    {
        var rules = new List<PolicyRule>
        {
            new() { Kind = "registry", Scope = "Computer", RegistryKey = @"HKLM\Software\Contoso\Test", RegistryValue = "Bar", Data = "first" },
            new() { Kind = "registry", Scope = "Computer", RegistryKey = @"hklm\software\contoso\test", RegistryValue = "BAR", Data = "second" }
        };
        var result = GpoBackupParser.Dedupe(rules);
        Assert.Equal("second", Assert.Single(result).Data);
    }

    [Fact]
    public void Dedupe_SameRegistryKeyInDifferentScopes_IsNotMerged()
    {
        var rules = new List<PolicyRule>
        {
            new() { Kind = "registry", Scope = "Computer", RegistryKey = @"Software\Contoso\Test", RegistryValue = "Bar" },
            new() { Kind = "registry", Scope = "User", RegistryKey = @"Software\Contoso\Test", RegistryValue = "Bar" }
        };
        Assert.Equal(2, GpoBackupParser.Dedupe(rules).Count);
    }

    [Fact]
    public void Dedupe_DuplicateSeceditRules_KeepsOne()
    {
        var rules = new List<PolicyRule>
        {
            new() { Kind = "secedit", SeceditSection = "System Access", SeceditItem = "MinimumPasswordLength" },
            new() { Kind = "secedit", SeceditSection = "System Access", SeceditItem = "minimumpasswordlength" }
        };
        Assert.Single(GpoBackupParser.Dedupe(rules));
    }

    [Fact]
    public void Dedupe_DuplicateAuditRulesWithDifferentGuidCase_KeepsOne()
    {
        var rules = new List<PolicyRule>
        {
            new() { Kind = "audit", AuditGuid = "{ABC}" },
            new() { Kind = "audit", AuditGuid = "{abc}" }
        };
        Assert.Single(GpoBackupParser.Dedupe(rules));
    }

    [Fact]
    public void Summarize_CountsRulesByKindAndListsDistinctSortedGpoNames()
    {
        var rules = new List<PolicyRule>
        {
            new() { Kind = "registry", SourceGpo = "B GPO" },
            new() { Kind = "registry", SourceGpo = "A GPO" },
            new() { Kind = "secedit", SourceGpo = "A GPO" },
            new() { Kind = "audit", SourceGpo = null }
        };
        var s = GpoBackupParser.Summarize(rules);
        Assert.Equal(4, s.Total);
        Assert.Equal(2, s.ByKind["registry"]);
        Assert.Equal(1, s.ByKind["secedit"]);
        Assert.Equal(1, s.ByKind["audit"]);
        Assert.Equal(2, s.GpoCount);
        Assert.Equal(new[] { "A GPO", "B GPO" }, s.Gpos);
    }

    [Fact]
    public void Summarize_EmptyList_ReturnsZeroes()
    {
        var s = GpoBackupParser.Summarize(new List<PolicyRule>());
        Assert.Equal(0, s.Total);
        Assert.Empty(s.ByKind);
        Assert.Equal(0, s.GpoCount);
    }
}
