# P40 code-review triage - GPO Benchmark (2026-12-09)

Scope: the 14 review drafts in `out/review/` (local LLM, unverified). Every finding was checked against the source on branch `p40/review-tests-docs`.
Line numbers below are **real** source lines on that branch, after the CLI error-handling change; the drafts' own line numbers were wrong in several places.
Severity is my rating, which differs from the drafts' where noted. Product code was **not** changed for any finding here. Five real bugs are pinned by skipped tests (listed at the end); the rest are notes for a later pass.

## Confirmed findings

| # | Location | Severity | Finding | One-line fix |
|---|---|---|---|---|
| 1 | `Parsing/PregReader.cs:33-36` | medium | The declared data `size` (uint32) is not checked against the remaining bytes. A truncated `registry.pol` makes `new byte[size]` / `Buffer.BlockCopy` throw `ArgumentException` (or allocate a huge buffer for a huge size) instead of `InvalidDataException`. The same unchecked reads apply to the 4-byte type/size fields (a truncated field throws `ArgumentException`). Drafts rated this "high" twice; it is one bug, and the CLI reports bad input only for `InvalidDataException`. | Before line 35: `if (size > (uint)(b.Length - i)) throw new InvalidDataException("truncated PReg entry");` and the same for the 4-byte reads. Test: skipped `PregReaderTests.Read_WithTruncatedEntryData_ThrowsInvalidDataException`. |
| 2 | `Compare/ScoringEngine.cs:186-190` | low | In the lookup loop, `result.RegistryKey/RegistryValue` are reassigned on every iteration once *any* hit exists, so a row whose first lookup matched is labelled with the **last** lookup's key even if that lookup matched nothing. Catalog rows 16 and 20 have two lookups. Not reported by the P40. | Move the assignment inside the `hit ??=` branch: `if (hit is null) { hit = cand.FindReg(...); if (hit is not null) { result.RegistryKey = lu.Key; result.RegistryValue = lu.Value; } }`. Test: skipped `ReviewFindingsTests.ScoringEngine_FirstLookupMatches_ReportsFirstKeyNotTheLastLookup`. |
| 3 | `Parsing/GptTmplParser.cs:18-20,23` | low | UTF-16 LE BOM is left on the first line as U+FEFF, so if the first line is a section header (e.g. `[Registry Values]`) it is not recognised and that section is dropped. Harmless when the file starts with `[Unicode]`, which real Microsoft security templates do. | Strip a leading `'\uFEFF'` from `txt`. Test: skipped `GptTmplParserTests.Parse_Utf16LeFileWithBom_FirstLineSectionHeaderIsRecognised`. |
| 4 | `Parsing/AuditCsvParser.cs:12-14` | low | (a) The UTF-16 BOM is not stripped (only the UTF-8 path calls `TrimStart('\uFEFF')`), so a UTF-16 file whose first line is the header does not find `Subcategory GUID` and yields no rules. (b) A UTF-16 BE BOM (`FE FF`) is decoded as little-endian. Both confirmed by temporary probe tests (since deleted). Real Microsoft audit.csv files start with the CSV header row, so (a) applies to any UTF-16 LE file (and (b) to any UTF-16 BE file). | Detect LE vs BE from the BOM, decode with the matching encoding, and strip `'\uFEFF'`. |
| 5 | `Parsing/AuditCsvParser.cs:21-24` | low | If the `Subcategory GUID` column is missing the parser silently returns an empty list (indistinguishable from "no audit settings"). | Warn (e.g. return a diagnostic) when the required header is absent. |
| 6 | `Reports/HtmlReportWriter.cs:178`, `Reports/PdfReportWriter.cs:373` | low | Points are formatted with the current culture (`1,5` under de-DE); `CsvReportWriter` uses the invariant culture. Not reported by the P40. | Add `CultureInfo.InvariantCulture` to the `ToString("0.#")` calls. Test: skipped `ReviewFindingsTests.HtmlReport_PointsUseInvariantCulture`. |
| 7 | `Reports/HtmlReportWriter.cs:172-174`, `Reports/PdfReportWriter.cs:360-366` | low (cosmetic) | When `RegistryKey` is set and `RegistryValue` is empty the cell shows `Key\` with a trailing backslash. `ResultsPresentation.RegistryDisplay` already avoids this. | Use `RegistryDisplay`-style logic (append `\value` only when the value is non-empty). Test: skipped `ReviewFindingsTests.HtmlReport_RegistryColumnHasNoTrailingBackslashWhenValueMissing`. |
| 8 | `Compare/ScoringEngine.cs:153` | low | GPO-name needles `"Credential Guard"` (id 8) and `"Domain Security"` (id 21) are hard-coded; any other `gpo_presence` row gets an empty needle, and `GpoPresent("")` is true for any GPO name. | Move the needle into the catalog (`ms_expected`) or treat an empty needle as "not present". |
| 9 | `Compare/ScoringEngine.cs:203` | low | Magic id `"14"` (ASR presence rule). | Name it or read it from the catalog. |
| 10 | `Compare/RuleIndex.cs:35-38` | low | Empty `if` block with only a comment. | Delete the block (keep or drop the comment). |
| 11 | `Model/BaselineStore.cs:9-21` | low | `Opts` and `OptsSnake` are unused static fields (only `CreateOptions()` is used). | Delete both. |
| 12 | `Parsing/GpResultParser.cs:16` | low | `LooksLike` reads the whole file, then keeps the first 4000 characters. | Read only the first 4000 characters. |
| 13 | `Parsing/GpResultParser.cs:36-43` | low | A `<Policy>` element that has only a `<Name>` child and no `<Key>` is accepted with an empty registry key (the "value name" list includes `Name`). | Require a key for registry rows, or skip `<Name>`-only entries. |
| 14 | `Parsing/PregReader.cs:58` | low (perf) | `Encoding.Unicode.GetBytes(new[] { c })` allocates on every `ExpectChar` call. | Compare the two bytes directly. |
| 15 | `Reports/PdfReportWriter.cs:57-60` | low | Empty `catch` around embedded-font registration silently falls back to system fonts. | Acceptable fallback; at most log it. |
| 16 | `Cli/Program.cs` (`WriteReport`, `--out`) | low | `compare --out ""` throws `ArgumentException` (empty path) from `Path.GetFullPath`; not in the `UserInputErrors` set. | Validate that `--out` is non-empty and add `ArgumentException` only for the empty-path case, or pre-check. |

## Rejected / false-positive findings, per file

| File | Draft findings | Confirmed | Rejected | Why rejected (short) |
|---|---|---|---|---|
| AuditCsvParser | 3 | 2 (items 4, 5) | 1 | "Validate GUID format" - GUIDs are only used as string keys; no format is required. |
| BaselineStore | 3 | 0 | 3 | "Misleading error message" is fine (it lists available ids); "arbitrary file read" is a local CLI reading the user's own file; "duplicated options" - `Opts`/`OptsSnake` are unused, not duplicated logic (see item 11). |
| GpResultParser | 4 | 1 (item 12) | 3 | Generic `catch` in a sniffing helper is intentional; XXE: .NET Core `XDocument.Load` prohibits DTD processing by default (a test with an external entity shows the entity is not resolved); "first matching element" is a deliberate best-effort choice. |
| GpoBackupParser | 3 | 0 | 3 | `SettingName` fallback for a key with no backslash returns the whole key (harmless); fallback dedupe key uses the rule id, which is unique; regex on `bkupInfo.xml` is not an injection vector. |
| GptTmplParser | 4 | 0 | 4 | SHA-1 is only an id hash, not security; unknown INF type kept as raw text is intended; `Service General Setting` has no `=` data; `Split('\n')` + `TrimEnd('\r')` handles CRLF. (The real BOM bug, item 3, was not reported.) |
| HtmlReportWriter | 4 | 1 (item 7) | 3 | The `reg` construction is correct for all combinations except the trailing backslash; the "high" HTML-injection claim is false - every user/input string goes through `E()` (test `ReviewFindingsTests.HtmlReport_EncodesUntrustedLabelsAndSettingText`); the null-score note says "no change needed". |
| InputLoader | 3 | 0 | 3 | Path-traversal and symlink claims do not apply to a local tool that reads the path the user typed; the "nested loop" is a single pass over immediate subfolders. |
| PdfReportWriter | 5 | 2 (items 7, 15) | 3 | Null font stream is checked (`if (s is null) continue`); empty `reg` cell is not a bug; `StatusLabels.Actual` handles unknown statuses with a default. |
| PolicyRulesParser | 5 | 0 | 5 | File/XML exceptions are now turned into a clean CLI error (exit 2); `LastOrDefault()` on `Split` never returns null; missing child elements defaulting to empty is intended; `Split('=', 2)` handles extra `=` signs. |
| PregReader | 7 | 2 (items 1, 14) | 5 | Two drafts describe item 1 (merged); endianness of the version field is fixed by the format spec; the null-terminator loop bound is correct (a truncated string is caught by the next `ExpectChar`); missing doc comment; `ExpectChar` already checks bounds. |
| Program | 3 | 0 | 3 | `.json` directory-name claim is not a bug (`Directory.Exists` check is right); `--raw-dump` empty-string sentinel is documented by a comment; `WriteReport` path handling - only the empty `--out` case matters (item 16, not what the draft said). |
| ReportNarrative | 3 | 0 | 3 | Fallback to the raw label is fine; `TopRisks` filtering `Points < 2` is intended (risks are rows below a Microsoft match); the `strong == 0` fallback is intentional (Stronger only appears on high-impact rows). |
| RuleIndex | 2 | 1 (item 10) | 1 | Duplicate `Sec` keys: last-wins is the same rule used elsewhere in dedupe. |
| ScoringEngine | 6 | 2 (items 8, 9) | 4 | `x.Points!.Value` is guarded by `Where(r => r.Points.HasValue)`; `(result.Actual ?? "").Contains` and the asterisk counts are null-safe by design; fallback comparison is correct. |
| **Total** | **55** | 11 draft findings confirmed (the two PregReader size findings are one bug) | 44 rejected | Items 2 and 6 were found by me, not by the drafts. |

## Product change that was made (separate commit)

`compare` / `render-report` bad input: one-line `error: <message>` and exit code 2 (`Cli/Program.cs`, new `Parsing/UserInputErrors.cs`), and the process now returns `Environment.ExitCode` so the 2 set by `scan-local` on non-Windows is no longer lost (it exited 0 before). Tests: `UserInputErrorsTests`; verify checks: A0 in `scripts/verify/verify_gpo_benchmark.py`.

## Skipped tests that pin confirmed bugs

1. `PregReaderTests.Read_WithTruncatedEntryData_ThrowsInvalidDataException` (item 1)
2. `GptTmplParserTests.Parse_Utf16LeFileWithBom_FirstLineSectionHeaderIsRecognised` (item 3)
3. `ReviewFindingsTests.ScoringEngine_FirstLookupMatches_ReportsFirstKeyNotTheLastLookup` (item 2)
4. `ReviewFindingsTests.HtmlReport_PointsUseInvariantCulture` (item 6)
5. `ReviewFindingsTests.HtmlReport_RegistryColumnHasNoTrailingBackslashWhenValueMissing` (item 7)

Each was run un-skipped once and fails, as expected.
