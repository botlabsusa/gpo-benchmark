---
name: verify-gpo-benchmark
description: Verify GPO Benchmark (botlabsusa/gpo-benchmark, the .NET 8 portable Windows scorer, CLI + Core). Run after any change to scoring, parsing, baselines or report writers, or before a release, to prove that the Microsoft stock baseline scores 100, a weakened copy scores lower, and the HTML/JSON/PDF reports leak no personal paths or names. Use it whenever you are told to check, prove or self-verify GPO Benchmark.
---

# verify-gpo-benchmark

**Surface:** the `compare` CLI command, the same Core scoring and report code the GUI and EXE use. It runs on the Linux box with the .NET 8 SDK. No Windows, GUI, elevation, screenshots, network, cloud agents, GPU or janeslab are used. Inputs come only from official Microsoft SCT baseline data, and no setting names or values are invented.

Not covered: the WPF GUI, `scan-local` (Windows only) and the PDF's visual layout.

## Launch
Run from the repo root, `/workspace/gpo-benchmark`:

```bash
scripts/verify/verify-gpo-benchmark.sh
```

An optional argument sets the evidence dir. The default is `/tmp/verify-gpo-benchmark/<timestamp>/`.

The script:
1. Runs `dotnet build src/GpoBenchmark.Cli -c Release -r linux-x64 --self-contained false -p:EnableWindowsTargeting=true`. It needs `~/.dotnet/dotnet` or `dotnet` 8.0.x on PATH. NuGet comes from cache, or from the network the first time.
2. Runs `scripts/verify/verify_gpo_benchmark.py <cli.dll> <evidence>/work`. This needs python3. `pdftotext` and `pdfinfo` are optional, and the PDF checks print SKIP without them.

Exit codes:
- 0 = PASS
- 1 = FAIL
- 2 = could not build or run (not a verdict)

No teardown is needed because no process is left running.

## Doctor
Nothing to start. Anything that breaks before the assertions is exit 2, with `build.log` in the evidence dir. Check these first:
- `dotnet --version` is 8.x.
- `git status` shows a checkout that builds.
- `dotnet <evidence>/cli/gpo-benchmark.dll list-baselines` prints `win11-26h2-v2`.

## What it drives and asserts
Each artifact is produced three ways with `gpo-benchmark compare --baseline win11-26h2-v2 --input X --out F.{json,html,pdf}`.

- **Pre.** The scoring catalog has the approved weights (cred 20, auth 15, net 15, exp 15, user 10, rdp 10, data 5, acct 10, Account unscored), and `list-baselines` works.
- **A. Stock vs itself.** Input is `src/GpoBenchmark.Core/Baselines/win11-26h2-v2.json`. Expect overall exactly 100, all 26 high-impact rows in {Match, MatchUnconfigured, Unscored}, and the full baseline at 426/426 with 0 missing and 0 different.
- **B. Weakened copy.** The same JSON, with three existing Microsoft DWORDs changed to another legal value:
  - `TypeOfAdminApprovalMode` 2→1 (row 1)
  - `LmCompatibilityLevel` 5→3 (row N4)
  - `DisablePasswordSaving` 1→0 (row 17)

  Expect those 3 rows to be Weakened with 1 point each and no other row to change. Overall must be below 100 and equal the value recomputed independently from the approved weights (93.3 on the current catalog). The full baseline must show 3 different and 0 missing.
- **C. Privacy.** The JSON, HTML and PDF text (`pdftotext`) plus the PDF metadata (`pdfinfo`) are scanned. These must not appear:
  - `/home/`, `/workspace/`, `/mnt/`, `/tmp/`, `/root/`, `/Users/`
  - `C:\Users`
  - `AppData`, `OneDrive`, `baselines-src`
  - `brent`, `sanders`, `janeslab`, tailnet host names, field-test and private-test names
  - the OS username and hostname
  
  A self-test first proves the scanner flags planted paths and names.
- **D. Real SCT GPO backup** (registry.pol + GptTmpl.inf + audit.csv). It uses `baselines-src/extracted/Windows 11 v26H2 Security Baseline v2/Windows 11 v26H2 Security Baseline v2` or the zip beside it, or `GPOB_SCT_ROOT`. A and B are repeated on it. The weakened copy patches the same three values in `GptTmpl.inf` (rows 1 and N4) and `registry.pol` (row 17, via `scripts/preg.py`). The input sits under a canary parent dir with no `--label`, so a leaked input path or folder would be caught. If `baselines-src/` is absent (it is git-ignored), D prints SKIP. Set `GPOB_REQUIRE_BACKUP=1` to turn that SKIP into a FAIL.

## Pass looks like
```
SUMMARY: 41 pass, 0 fail, 0 skip
RESULT: PASS
```
With D skipped it is 23 pass and 1 SKIP line. Evidence stays in the evidence dir: `run.log`, `build.log` and `work/` (`result.json`, every `*.json`, `*.html` and `*.pdf` report, and the weakened fixtures). Report VERIFIED only on exit 0 with no FAIL lines.

## Reading failures
Every line is `[PASS|FAIL|SKIP] <name> -- <numbers>`. Find the first FAIL, then:
- **A fails, or `overall != 100`.** The Microsoft baseline no longer matches itself. Suspect `ScoringEngine.cs` (`ScoreRow`, `FullBaseline`), `Core/Scoring/catalog-*.json`, `RuleIndex.cs` key normalisation, or a regenerated `Baselines/*.json`.
- **A "every row matches" FAIL listing ids.** Open `work/A-stock-json.json`, find that id in `highImpactRows`, and compare `expected` and `actual`.
- **B fails.**
  - A row is not Weakened/1 point: look at that row's branch in `ScoreRow`. Rows 1, 2, 3, 10 to 13, 20 and N2 have special handling.
  - "no other row changed": a mutation leaked into another row's lookups.
  - "equals approved-weights result" fails but the rows are right: the `Overall()` weights or renormalisation over 90 changed.
- **D fails but A and B pass.** The parsers are the suspect: `GptTmplParser`, `PregReader`, `GpoBackupParser`, `AuditCsvParser`, `InputLoader`.
- **C fails.** The hit shows the pattern and its context. Find the writer that emits it in `HtmlReportWriter`, `PdfReportWriter`, `JsonReportWriter` or `ReportNarrative`. Never "fix" it by loosening the patterns. If the hit is an innocent string, tighten the specific pattern and say why in the commit.
- **Fixture setup FAIL** ("mutation matched …"). The upstream Microsoft data changed shape, so update `MUT` in the Python file. Do not guess new values.

Fix the code (one function), rerun, and stop when the same failure appears twice. Record it as a dead end and report it. Changes to shared models, `scoring/` or `Core/Baselines` JSON need a second look first. Never edit a baseline to make a check pass.

## Cleanup
Nothing to kill. Delete old `/tmp/verify-gpo-benchmark/*` by hand when you like. Do not delete the latest evidence before the report goes out. The build writes only ignored `bin/` and `obj/`, plus the evidence dir.

## Known state and dead ends
- First full pass: Nov 27, 2026, evening CT. Result was 41 pass, 0 fail, 0 skip on branch `verify/gpo-benchmark-check`, with all of A to D run. The weakened overall was 93.3.
- **Fixed in the check, not the code:**
  - The first privacy run falsely flagged the OS username `box` inside the HTML's CSS `box-sizing`. Identifier matches now require non-alphanumeric, non-hyphen boundaries.
  - Rows 1 and N4 live in `GptTmpl.inf`, not `registry.pol`, and the JSON keys carry an `HKLM\` prefix. The mutation logic handles both.
- A Linux framework-dependent build is used because the csproj's `win-x64` self-contained single-file publish cannot run here. Scoring and reporting code is identical, but the packaged EXE (QuestPDF native libs, the single-file extract, the manifest and icon) is not exercised. Test that on Windows only with Brent's approval.
- Observation, not fixed: `compare` on a bad `--input` (for example a GPOs folder with no `GPOs/` child) throws an unhandled exception with a stack trace instead of a clean error message. The stack trace contains no personal paths.
- Never run the check against Brent's real machines or exports. No private GPOs go in `_private_test` or `field-tests`.
