# Privacy

GPO Benchmark is an assessment tool. It reads policy data and writes report files; it does not change policy, the registry or audit settings. This page lists, from the source, what it reads, what it writes, and where machine or user names can end up.

## No network

The source contains no HTTP client or other network code. Nothing is uploaded, and there is no telemetry. The baselines are embedded in the program.

## Read-only local scan

`scan-local` (and the GUI's "Scan this PC") collects the effective settings with read-only operations:

- registry: read-only `OpenSubKey` reads;
- security policy: `secedit /export` to a temporary file;
- audit policy: `auditpol /get /category:* /r`;
- supplemental, informational queries through PowerShell: Device Guard (VBS), BitLocker and Defender preferences.

The only temporary file is the `secedit /export` output in the system temp folder (`gpo-benchmark-secedit-<id>.inf`). It is deleted in a `finally` block after it is read.

## Elevation

- The GUI's manifest requests `requireAdministrator`, so the GUI always starts elevated.
- `compare` and `render-report` (CLI) never need elevation.
- `scan-local` (CLI) works without elevation, but some checks cannot be read then:
  - `auditpol` and the BitLocker query are flagged as needing elevation;
  - `secedit` and some protected registry keys are flagged as needing elevation only when the process is not elevated;
  - the Device Guard and Defender queries are not flagged.
- Rows that could not be read for this reason are shown as "needs elevation" / unknown, and the CLI prints a note.

## Where names and paths can appear

| Output | Contains | Notes |
|---|---|---|
| Report label (`candidateLabel`) for CLI `compare` | The `--label` you pass, or, if you do not, the name of the input file or folder. | A folder named after a person or organisation will show up in the report. Pass `--label` to control it. |
| Report label for CLI `.json` input | The `baseline_id` stored in that JSON file. | |
| Report label in the GUI's compare mode | The input's `baseline_id`: the fixed text `candidate` for GPO backup and PolicyRules inputs, `gpresult` for gpresult inputs, and the stored id for a rules JSON file. | The GUI has no label option. |
| Report label for a local scan (CLI and GUI) | `local-<machine name>`. | So local-scan reports carry the computer name. |
| `scan-summary.json` (written by `scan-local`) | `HostName` (machine name), `UserName`, elevation state, collection time and counters. | Not checked by the saved verification script. |
| Raw dump files (`--raw-dump`) | `registry-reads.tsv` and `scan-meta.json` include host name and user name; the other files are the raw registry, secedit, auditpol and WMI output. | Only written when `--raw-dump` is given. Treat the folder as containing machine details. |
| Default PDF file name suggested by the GUI's "Generate Report" | `<baseline>-<machine name>-<yyyyMMdd-HHmm>.pdf`. | Only a suggested name in the save dialog; rename it before sharing. |
| Rows in reports | Setting names, expected and actual values, GPO paths, registry keys and values, and the GPO display name of the source GPO (`sourceGpo`). | GPO display names come from the input's `bkupInfo.xml`. The file paths the parsers record internally (`SourceFile`) are not part of the report model. |

The report JSON is `ScoreReport` serialised with camelCase names, indented, with enum values as strings.

## What the saved verification checks

`scripts/verify/verify-gpo-benchmark.sh` runs `compare` on the bundled Microsoft baseline (as rules JSON and as a real GPO backup, copied under a canary folder name) and scans the JSON, HTML and PDF reports, plus the PDF metadata, for personal paths and identifiers: user-profile folders (`/home/`, `C:\Users\` and similar), `AppData`, `OneDrive`, the current user and host names, and a few project-specific strings. It does **not** run `scan-local` (that needs Windows) and does not check `scan-summary.json` or raw dumps, so the machine-name items in the table above are known and unchecked by it.

## Baselines

Only public Microsoft SCT baselines are bundled. No organisation-specific baselines are included.
