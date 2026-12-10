# CLI usage

`gpo-benchmark` is the command-line build of GPO Benchmark (single-file, self-contained, win-x64 in releases). It scores a GPO export or the local PC against one of the bundled Microsoft Security Compliance Toolkit (SCT) baselines and writes HTML, PDF or JSON reports. It is built on `System.CommandLine`, so `--help` works on the root command and on every subcommand.

## Commands

| Command | What it does |
|---|---|
| `compare` | Score an input (GPO backup folder, PolicyRules XML, gpresult / Get-GPOReport XML, or rules JSON) against a bundled baseline. |
| `list-baselines` | Print the ids of the embedded baselines, one per line. |
| `scan-local` | Read-only scan of the local Windows PC against a bundled baseline. Windows only. |
| `render-report` | Re-render HTML, PDF and JSON from an existing `report.json` without re-scanning. |

### `compare`

```
gpo-benchmark compare --baseline <id> --input <path> --out <file> [--label <text>]
```

| Option | Required | Meaning |
|---|---|---|
| `--baseline` | yes | Bundled baseline id, for example `win11-26h2-v2`. Run `list-baselines` for the full list. |
| `--input` | yes | GPO backup folder, `.PolicyRules` / PolicyRules `.xml`, gpresult / Get-GPOReport `.xml`, or a rules `.json`. See [input-formats.md](input-formats.md). |
| `--out` | yes | Output file. The extension picks the format: `.html` / `.htm`, `.pdf` or `.json`. |
| `--label` | no | Candidate label shown in the report. If omitted, the name of the input file or folder is used (see [privacy.md](privacy.md)). |

Prints `Overall <score>  full <matched>/<total> (<percent>%)` and `Wrote <file>`.

### `list-baselines`

```
gpo-benchmark list-baselines
```

### `scan-local`

```
gpo-benchmark scan-local --out <dir> [--baseline <id>] [--raw-dump [<dir>]]
```

| Option | Required | Meaning |
|---|---|---|
| `--out` | yes | Output directory. |
| `--baseline` | no | Bundled baseline id. Default `win11-26h2-v2`. |
| `--raw-dump [dir]` | no | Also write the raw collected data. A bare `--raw-dump` writes to `<out>\raw`; with a value it writes to that directory; omitted, nothing is dumped. |

Writes `report.html`, `report.pdf`, `report.json` and `scan-summary.json` into `--out`. With `--raw-dump` it also writes `registry-reads.tsv`, `secedit-export.inf` (or `.error.txt`), `auditpol.csv` (or `.error.txt`), one `wmi-*.json` (or `.error.txt`) per supplemental check, and `scan-meta.json`. The scan does not change any policy, registry or audit setting; `secedit` is only ever run with `/export` to a temporary file.

### `render-report`

```
gpo-benchmark render-report --from-json <report.json> --out <dir>
```

Writes `report.html`, `report.pdf` and `report.json` into `--out`.

## Exit codes

| Code | Meaning |
|---|---|
| `0` | Success. |
| `1` | A command-line parsing error (for example a missing required option), or an unexpected exception. |
| `2` | `scan-local` was run on a non-Windows OS; or `compare` / `render-report` could not use the input or output: file or folder not found, unreadable, malformed JSON or XML, unrecognized input, unknown baseline id, or unsupported `--out` extension. One line, `error: <message>`, is printed to standard error. |

## Notes

- `scan-local` works best from an elevated prompt. Without elevation some checks (for example `auditpol`, BitLocker and some protected registry keys) cannot be read; those rows are reported as "needs elevation" and a note is printed.
- `compare` and `render-report` never need elevation.
- Releases are unsigned betas, so Windows SmartScreen may warn on first run; see the README for the verification note.
- A truncated `registry.pol` inside a GPO backup can still end `compare` with an unhandled exception (exit code 1). This is a known issue.

## Examples

```
gpo-benchmark list-baselines
gpo-benchmark compare --baseline win11-26h2-v2 --input .\gpo-backup --out report.pdf --label "Lab GPO"
gpo-benchmark scan-local --baseline win11-26h2-v2 --out .\scan-results --raw-dump .\raw-data
gpo-benchmark render-report --from-json .\scan-results\report.json --out .\final-reports
```
