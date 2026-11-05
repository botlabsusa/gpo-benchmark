# GPO Benchmark

Portable Windows tool that scores a machine’s (or backup’s) Group Policy / security configuration against **public Microsoft Security Compliance Toolkit (SCT)** baselines only.

**Publisher:** Botlabs USA  
**Support:** support@botlabsusa.com  
**License:** MIT (see [LICENSE](LICENSE))  
**Version:** see [VERSION](VERSION) (currently **0.9.0-beta**)

## What it does

- **Compare** a GPO backup folder, PolicyRules XML, gpresult XML, or rules JSON against a bundled Microsoft SCT baseline.
- **Scan this PC** (read-only): collects local effective policy / security settings and scores them. Never writes policy, registry, or audit configuration.
- **Generate Report**: presentation PDF (QuestPDF). HTML/JSON also available from the CLI.

Shipped baselines are Microsoft-derived rule sets only (Windows 11/10 and Server SCT packs). Organization-specific or custom AD baselines are **not** bundled; load your own exports at runtime if you need them.

## Builds / downloads (unsigned beta)

This beta ships as single-file, self-contained **win-x64** EXEs (GUI + CLI). Builds are **not code-signed**.

On Windows SmartScreen / “Windows protected your PC” you may see a warning for unsigned downloads. Choose **More info**, then **Run anyway**, if you trust the binary (verify against `SHA256SUMS.txt` when provided).

## Requirements

- Windows 10/11 or Windows Server (x64) for the GUI and local scan.
- GUI requests elevation (`requireAdministrator`) so a local scan can read protected settings; compare-from-export does not require elevation to score an existing backup.
- CLI local scan benefits from an elevated prompt; compare/render do not.

## GUI

1. Pick a bundled baseline (friendly display names).
2. **Scan this PC** or **Compare export** (browse a backup / PolicyRules / JSON).
3. Review Summary / Detail.
4. **Generate Report** to save the presentation PDF.

**Help → About** shows version, copyright, and support contact.

## CLI

```text
gpo-benchmark --version

gpo-benchmark compare --baseline win11-26h2-v2 --input PATH --out report.pdf [--label NAME]
gpo-benchmark scan    --baseline win11-26h2-v2 --out OUTDIR [--raw-dump [DIR]]
gpo-benchmark render  --from-json report.json --out OUTDIR
```

`--raw-dump` is optional. Bare `--raw-dump` writes under `<out>\raw`; `--raw-dump DIR` uses that folder. Omit the flag to skip raw collection dumps.

## Scoring (high level)

- High-impact weighted score plus full-baseline match counts (matched / missing / different).
- Categories follow the bundled scoring catalog for each Microsoft baseline.
- Read-only: the tool does not remediate or apply GPOs.

## Attribution

Microsoft SCT baselines are © Microsoft. This project redistributes **normalized rule JSON** derived from public SCT downloads, not the original zip packages. See [THIRD-PARTY-NOTICES](THIRD-PARTY-NOTICES.md).

## Changelog

See [CHANGELOG.md](CHANGELOG.md). Summary for **0.9.0-beta**:

- First public beta: WPF GUI + CLI, single-file win-x64.
- Embedded Lato fonts + QuestPDF Community PDF reports.
- Bundled Microsoft SCT–derived baselines (Win11 26H2/25H2/24H2, Win10 22H2, Server 2025).
- Optional CLI `--raw-dump`; unsigned SmartScreen note.

## Support

Email: **support@botlabsusa.com**
