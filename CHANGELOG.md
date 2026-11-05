# Changelog

All notable changes to GPO Benchmark are documented here. Versioning follows [SemVer](https://semver.org/); pre-releases use a `-beta` (or similar) suffix.

## [0.9.0-beta] — 2026-11-04

### Added

- Portable **.NET 8** WPF GUI (`GpoBenchmark.exe`) and CLI (`gpo-benchmark.exe`), single-file self-contained **win-x64**.
- Read-only **Compare export** and **Scan this PC** against bundled Microsoft Security Compliance Toolkit–derived baselines.
- Presentation **PDF** reports (QuestPDF Community) with embedded **Lato** fonts; HTML/JSON writers for CLI/render.
- In-app Summary / Detail presentation, dark theme, category charts, Generate Report.
- Optional CLI `--raw-dump` for collected registry/secedit/auditpol/WMI artifacts.
- App icon embedded in PE resources; About dialog with version and support contact.
- MIT license; publisher **Botlabs USA**; support **support@botlabsusa.com**.

### Notes

- Builds are **unsigned**. Windows SmartScreen may warn; More info → Run anyway after verifying hashes.
- No organization-specific baselines or private fixtures ship in the public tree.
