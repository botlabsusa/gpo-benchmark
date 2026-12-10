# Input formats

`compare --input` (and the GUI's compare mode) accepts four kinds of input. `InputLoader.Load` picks the parser from the path, checking in this order.

| # | Input | How it is recognised | Parser |
|---|---|---|---|
| 1 | GPO backup folder | A directory that contains a `GPOs` subfolder, or a `bkupInfo.xml` file. If neither is in the folder itself, each immediate subfolder is checked for a `GPOs` subfolder (for example an extracted SCT zip). | `GpoBackupParser` |
| 2 | Rules JSON | A file whose name ends in `.json` (any case). | `BaselineStore.LoadFromFile` |
| 3 | PolicyRules | A file ending in `.PolicyRules` (any case), or a `.xml` file whose text contains `<ComputerConfig>` (case-sensitive). | `PolicyRulesParser` |
| 4 | gpresult / Get-GPOReport XML | Any other existing file whose first 4000 characters contain `Rsop`, or contain both `GPO` and `ExtensionData` (both checks are case-insensitive). | `GpResultParser` |

A folder with none of the markers raises "No GPO backup found under ...". A path that does not exist raises "file not found". Any other file raises "Unrecognized input". The CLI reports these as `error: ...` with exit code 2.

After parsing, the rules are de-duplicated. Registry rules are keyed by scope, key and value name; security-template rules by section and item; audit rules by subcategory GUID. All comparisons are case-insensitive, and if the same key appears twice the later entry wins.

## 1. GPO backup folder

The layout produced by a GPMC backup / the SCT `GPOs` folder:

```
<root>\GPOs\{GUID}\bkupInfo.xml
<root>\GPOs\{GUID}\DomainSysvol\GPO\Machine\registry.pol
<root>\GPOs\{GUID}\DomainSysvol\GPO\User\registry.pol
<root>\GPOs\{GUID}\DomainSysvol\GPO\Machine\microsoft\windows nt\SecEdit\GptTmpl.inf
<root>\GPOs\{GUID}\DomainSysvol\GPO\Machine\microsoft\windows nt\Audit\audit.csv
```

- Only subfolders of `GPOs` that contain a `bkupInfo.xml` are read. The GPO display name comes from its `<GPODisplayName><![CDATA[...]]>` element; if that is missing the folder name is used.
- `registry.pol` is read for both Machine and User scope (PReg version 1). A file that does not start with a valid PReg header raises "bad PReg header".
- `GptTmpl.inf` (security template) and `audit.csv` (advanced audit policy) are read from the Machine side only. `GptTmpl.inf` may be UTF-8 or UTF-16 LE with a byte-order mark. `audit.csv` needs a header row with a `Subcategory GUID` column (and uses `Subcategory` and `Setting Value` when present); without that column no audit rules are produced.
- A folder that itself holds a `bkupInfo.xml` (and no `GPOs` subfolder) is treated as a single GPO backup.

## 2. Rules JSON

A serialized `BaselineDocument` (`baseline_id`, `sources`, `summary`, `rules[]` ...) using snake_case property names, as shipped in `rules/*.json`. Comments and trailing commas are allowed. The `baseline_id` stored in the file is kept; the `--label` is only used for the report. Malformed JSON is reported as an error.

## 3. PolicyRules

The XML written by Microsoft Policy Analyzer. The root is `<PolicyRules>`; if the root tag is missing the content is wrapped in one automatically. A leading byte-order mark is ignored. Recognised child elements:

| Element | Fields read | Becomes |
|---|---|---|
| `ComputerConfig`, `UserConfig` | `Key`, `Value`, `RegType`, `RegData`, `PolicyName`, `SourceFile` | A registry rule with Computer or User scope. When `Value` is empty or `*`, the last segment of `Key` is used as the setting name. |
| `SecurityTemplate` | `Section` attribute, `LineItem` (`Item=Data`, split at the first `=`), `PolicyName`, `SourceFile` | A security-template rule. |
| `AuditSubcategory` | `GUID`, `Name`, `Setting`, `PolicyName`, `SourceFile` | An audit rule. |

Other elements are ignored. Missing child elements are not an error: the corresponding fields are simply empty. Malformed XML is reported as an error.

## 4. gpresult / Get-GPOReport XML

A best-effort reader. It looks for `ExtensionData` elements, and inside them for `Policy`, `RegistrySetting` or `Key` elements, taking the first child (or attribute) named:

- key: `Key`, `Path` or `RegistryKey` (attribute `Key`)
- value name: `ValueName`, `Name` or `Value` (attribute `ValueName`)
- data: `Value`, `Data`, `SettingNumber` or `SettingString`

Everything found is treated as a Computer-scope registry rule with the GPO name `gpresult`. Security-template and audit settings are not extracted from these reports, and a report whose structure does not use the element names above will produce few or no rules. DTDs and external entities in the XML are not resolved.

## Reading the result

The compare step then scores the loaded rules against the chosen baseline; see [scoring.md](scoring.md). Rules that this tool cannot find in the input count as "not configured" in the report, so an input in a format that only partly parses will score lower, not error out.
