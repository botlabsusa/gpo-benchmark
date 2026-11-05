# GPO Benchmark 0.9.0-beta — release notes (draft)

**Status:** Prepared locally — **not published**. No GitHub release, upload, or announcement has been made.

**Publisher:** Botlabs USA  
**Support:** support@botlabsusa.com  
**License:** MIT  
**Date:** 2026-11-04 (America/Chicago)

## Artifacts (under `dist/`, gitignored)

| File | SHA256 |
|------|--------|
| `GpoBenchmark.exe` | `26fef076790b226c65a2d5f9f9d45a1718e01b91eeb0c3064bee13e1dfe16d42` |
| `gpo-benchmark.exe` | `c11280589792e681c1628ff08a393be6234f899ef41df2c7bfccd7b7e79407a1` |
| `GpoBenchmark-0.9.0-beta-win-x64.zip` | `f7a119c00209c2f747681e9d3a12f0d6ee68bb3bcfbd6e461542a04a475c2e22` |
| `gpo-benchmark-cli-0.9.0-beta-win-x64.zip` | `c3c3a641ea0818a42b5aa6726c16a72a07f632839dfd3e07f6b6fcf1230ec1bf` |

Also: `dist/SHA256SUMS.txt`. Zips include LICENSE, README, CHANGELOG, THIRD-PARTY-NOTICES, VERSION, and Lato OFL.

## Highlights

- First public beta: WPF GUI + CLI, single-file self-contained win-x64.
- Scores against bundled Microsoft SCT–derived baselines only (read-only).
- PDF reports via QuestPDF Community with embedded Lato fonts.
- App icon in PE; About dialog with version / Botlabs USA / support@botlabsusa.com.
- Builds are **unsigned**. SmartScreen may warn — More info → Run anyway after verifying hashes.

## Privacy / hygiene (prep checklist)

- Replaced real-machine demo fixture with synthetic `sample-unconfigured.json` + `sample-25h2-vs-26h2-v2.json`.
- `Directory.Build.props`: version `0.9.0-beta`, Company/Copyright Botlabs USA, PathMap + ContinuousIntegrationBuild.
- `.gitignore` covers dist, field-tests, reports, _private_test, baselines-src zips, etc.
- `gitleaks detect --no-git`: no leaks.
- EXE ASCII+UTF-16 string audit: no personal names, private hostnames, user profile roots, or box paths; PathMap shows `GpoBenchmark/…` only.
- Git author configured locally as `Botlabs USA <351175924+botlabsusa@users.noreply.github.com>` (no push).

## Not done (intentionally)

- No `git push`, no GitHub release, no upload, no external contact.
- No code signing / notarization.
