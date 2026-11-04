# GPO Benchmark — Build Plan

Public, portable Windows app that scores a machine’s (or backup’s) Group Policy / security configuration against **public** baselines. Single EXE or folder deploy; no installer. Export comparison needs no elevation. Optional local read-only checks may note where elevation helps.

**Scope rule:** Ship only public baselines (Microsoft Security Compliance Toolkit). Do **not** bundle organization-specific or custom OnPrem AD baselines. Users load their own GPO backups / PolicyRules / gpresult exports at runtime as comparison inputs. Do not embed private org names, domains, paths, or branding in shipped content unless explicitly requested later.

---

## 1. Inventory (done on box)

### Bundled public baselines (Microsoft SCT, Download Center id 55319)

Official zips under `baselines-src/microsoft/` with `MANIFEST.json` (SHA256). Published 2026-10-08 on SCT details page.

| File | Size | SHA256 |
|------|------|--------|
| Windows 11 v26H2 Security Baseline v2.zip | 1328685 | 369f8dad02485b3fc20be089649a29eb6432a7d0f63cef75addace9685e45d18 |
| Windows 11 v25H2 Security Baseline.zip | 1247155 | 3517a53030a3e437c9fe00c04274d80965d3527a8eb0514520cba75023c376f7 |
| Windows 11 v24H2 Security Baseline.zip | 1359988 | b75439a231c64edaccaad16a16268d199f56ce78273104e117d893f82cf174a5 |
| Windows 10 version 22H2 Security Baseline.zip | 1299551 | cbda99d18339ed7445566447323bd1da40b3e31ab7a5fdba1dae024517a52e1a |
| Windows Server 2025 Security Baseline - 2602.zip | 1384114 | a66dffbe2622c3c4dd70e44a7f2080f362fb2d6f9208c50678671cbb046a286f |
| Windows Server 2022 Security Baseline.zip | 1312153 | 49590cc694626d171fc934fafea6494f13ecd3843086704b7a5b98355909b8e0 |
| Microsoft Edge v151 Security Baseline.zip | 466831 | c8d1be7073a17a96fd1a5140fc68770068cc15497a27036b16d783d1e5c7a6ab |
| Microsoft 365 Apps for Enterprise 2512.zip | 892785 | e61cab9dd1e499de7ed6fe268bb4df3743c3ede74fa8b1177e352b52593fa837 |
| PolicyAnalyzer.zip | 1592778 | f2830f79a8e10ca9af6030ef3c7fbdad970c125d2f6faf81649cae08238e4ffc |
| LGPO.zip | 531635 | cb7159d134a0a1e7b1ed2ada9a3ce8ce8f4de391d14403d55438af824247cc55 |

CDN roots: `download.microsoft.com/download/e99be2d2-…` (26H2/25H2/Server2025/Edge/M365) and `…/85c25433-…` (24H2/Win10/Server2022/PolicyAnalyzer/LGPO).

### Normalized rules (shipped)

Parsed from official GPO backups into `rules/*.json` (+ `rules/INDEX.json`):

| Baseline id | Rules | GPOs |
|-------------|------:|-----:|
| win11-26h2-v2 | 426 | 8 |
| win11-25h2 | 425 | 8 |
| win11-24h2 | 426 | 8 |
| win10-22h2 | 366 | 8 |
| server-2025-2602 | 390 | 7 |
| server-2022 | 338 | 7 |
| edge-v151 | 25 | 1 |
| m365-apps-2512 | 385 | 6 |

Each rule: `kind` (registry / secedit / secedit_registry / audit), scope, registry key/value/type/data, secedit section/item, audit GUID/name, source GPO. No invented settings — only what appears in SCT files.

### Tools (redistributable with SCT)

- **LGPO.exe** — apply/export local policy (user may run separately; app can shell out for export helpers).
- **PolicyAnalyzer** — reference UI; we reimplement comparison in-process (PReg + INF + audit.csv + PolicyRules).

### CIS / STIG

| Source | Bundle in public app? | Notes |
|--------|----------------------|-------|
| **CIS Benchmarks** | **No** (without license) | Non-member PDFs are CC BY-NC-SA; commercial product integration requires CIS SecureSuite **Product Vendor** membership. Do not ship CIS content. Optional future: user-supplied CIS export if they hold a license. |
| **DISA STIGs** | **Maybe later** | Publicly available; attribution required. Not in v1. Can map STIG IDs as informational cross-refs without shipping full STIG XCCDF if desired. |

---

## 2. Scoring model (SoT)

Points (relative to Microsoft stock on each scored row):

| Pts | Meaning |
|----:|---------|
| 0 | Control removed or explicitly disabled |
| 1 | Weakened but partly mitigated |
| 1.5 | On, but without UEFI lock where MS ships with lock |
| 2 | Matches Microsoft baseline posture |
| 3 | Stronger than Microsoft |

Categories and weights (account policy excluded from overall; weights renormalized over 90):

| Category | Weight |
|----------|-------:|
| Credential protection | 20 |
| Authentication (NTLM/Kerberos/LDAP) | 15 |
| Network protocols / SMB | 15 |
| Exploit / attack surface (ASR, VBS) | 15 |
| User/admin control (UAC, SmartScreen) | 10 |
| Remote access / RDP | 10 |
| Data protection (BitLocker/USB) | 5 |
| Account policy | 10 (unscored in overall) |

- Category = `100 × Σ points(baseline) / Σ points(Microsoft)` → Microsoft = 100 per category.
- Overall = weighted average over scored categories (Σ weight = 90).
- High-impact catalog: `scoring/catalog-win11-26h2-v2.json` (26 settings). Full-baseline match % also reported for all rules in the selected MS pack.

**Comparer sanity (private test inputs only — not shipped):** against win11-26h2-v2, MS-self = **100.0** / 426/426 match; a weakened custom backup ≈ **30.6** high-impact / 88.7% full match; a hardened-toward-MS custom backup ≈ **75.4** / 92.0% full match. Ordering matches expectations (stock > hardened custom > weakened custom).

**Cause of ~75 on the hardened private backup (not a catalog bug):** genuine gaps vs 26H2-v2 — UAC Admin Approval Mode=1 (pts 1), HVCI/Credential Guard/RunAsPPL without UEFI lock (1.5×3), LSA Protection Guide absent (0), ASR / Network Protection / USB BitLocker write-deny absent (0×3), SmartScreen Warn (1), Domain Security GPO absent (unscored presence + contributes to 28 full-baseline missing). Kerberos etypes + LDAP signing are stronger (3). Full match 392/426 (92%). The 26-setting catalog is complete for these rows; the candidate is weaker than stock MS, not underspecified by the catalog.


---

## 3. App capabilities

### Inputs (runtime, user-provided)

1. **GPO backup folder** (GPMC-style `GPOs\{guid}\…` with registry.pol / GptTmpl.inf / audit.csv)
2. **PolicyRules** XML (PolicyAnalyzer export)
3. **gpresult / RSOP** XML (optional parser phase 2)
4. **Select bundled MS baseline** (OS + Edge / M365 Apps as add-ons)

### Outputs

- HTML report (primary): overall + category scores, per-setting table (MS vs candidate), full-baseline match stats, export timestamp
- PDF (QuestPDF): same content
- Optional JSON export of the score report

### Modes

| Mode | Elevation | Notes |
|------|-----------|-------|
| Compare exports | None | Default; works on any admin workstation with backups |
| Local read-only spot checks | Prefer elevated for full HKLM/policy view; degrade gracefully | See §5 |

---

## 4. Stack (chosen)

**Decision:** **.NET 8 WPF**, single-file self-contained **win-x64** (`PublishSingleFile` + `SelfContained`). Build on Linux with `EnableWindowsTargeting=true`.

| Piece | Choice |
|-------|--------|
| UI | WPF (`GpoBenchmark.App`) |
| CLI | `System.CommandLine` (`GpoBenchmark.Cli` → `gpo-benchmark.exe`) |
| Core | Class library: PReg / GptTmpl.inf / audit.csv / PolicyRules / gpresult parsers, embedded MS rules JSON, scoring catalog, comparer, HTML + QuestPDF PDF writers, `ILocalScan` |
| Tests | xUnit (`GpoBenchmark.Tests`) |
| PDF | **QuestPDF** Community license (free under $1M USD annual revenue; see https://www.questpdf.com/license/community.html — Professional required above that). License set in code: `QuestPDF.Settings.License = LicenseType.Community`. |
| Box tooling | Python 3 remains **only** for optional SCT → rules JSON parsing scripts under `scripts/`; not shipped in the EXE. |

Alternatives considered (Python+PyInstaller, Tauri) were deferred once Brent chose .NET 8 WPF.

---

## 5. Optional local checks (elevation notes)

Read-only; never change policy. Mark each result `elevated_required` when the unprivileged read is incomplete.

| Check | Source | Elevation |
|-------|--------|-----------|
| Effective registry values for scored keys | HKLM\SOFTWARE\Policies, HKLM\SYSTEM\… | Often readable without admin; some SYSTEM keys need admin |
| Audit policy | `auditpol /get /category:*` | Usually needs admin |
| Credential Guard / VBS / HVCI status | `Win32_DeviceGuard` / msinfo32 fields | Admin recommended |
| SMB dialect / signing | `Get-SmbServerConfiguration` / registry | Admin for server side |
| LSA RunAsPPL | registry + `Get-Process lsass` protection | Admin |
| BitLocker status | `manage-bde -status` / WMI | Admin |
| Defender ASR effective | Defender preferences / event log | Admin |
| Secure boot / UEFI lock indicators | Confirm-SecureBootUEFI, DeviceGuard | Admin |

Export comparison remains the supported non-admin path.

---

## 6. Repo layout

```
gpo-benchmark/
  PLAN.md
  baselines-src/microsoft/     # official SCT zips (gitignored) + MANIFEST.json
  rules/                       # normalized public baseline JSON (source of truth for embeds)
  scoring/                     # catalogs + weights
  scripts/                     # Python box-side SCT → rules JSON only
  src/
    GpoBenchmark.sln
    GpoBenchmark.Core/         # parsers, scoring, reports, local-scan iface
    GpoBenchmark.Cli/          # gpo-benchmark compare | list-baselines
    GpoBenchmark.App/          # WPF UI
    GpoBenchmark.Tests/        # xUnit (+ fixtures; private JSON via gitignored path)
  _private_test/               # gitignored — comparer parity only
```

**Do not ship:** `_private_test/`, SCT zip binaries, OnPrem/custom baselines, org names/domains/paths/branding, or CIS content. Embedded resources are Microsoft-derived rules JSON with attribution only — never the original zips.

---

## 7. Build phases

1. **Done (discovery):** SCT download + SHA256; parse all public baselines; scoring catalog; Python comparer prototype; stack choice.
2. **MVP (.NET):** Core + CLI + WPF + xUnit; HTML/PDF/JSON reports; win-x64 single-file publish with `EnableWindowsTargeting`; MS-self = 100 / 426/426; private parity tests.
3. **Local checks:** `ILocalScan` + `WindowsLocalScan` (registry / secedit export / auditpol / WMI BitLocker·DeviceGuard·Defender); fixture-tested parsers; flags elevation; not runnable on the Linux build box.
4. **Hardening:** Code signing (when cert available), Defender exclusion docs, SCT update channel, optional STIG cross-ref; CIS only if licensed.

---

## 8. Licensing / redistribution notes

- **Microsoft SCT baselines & LGPO/PolicyAnalyzer:** Rules derived from SCT for security configuration guidance; attribution in reports; do **not** embed Microsoft zip binaries in the app; do not claim Microsoft endorsement.
- **QuestPDF Community:** Allowed for companies/individuals with under $1M USD annual revenue; otherwise purchase Professional. See https://www.questpdf.com/license/community.html.
- **CIS:** Not bundled (see §1).
- **App code:** Choose a permissive OSS license (MIT/Apache-2.0) when publishing.
- **User data:** Comparisons run locally; no telemetry required for MVP.

---

## 9. Out of scope for v1

- Applying or remediating GPOs (LGPO apply is user-driven outside the app)
- Bundling custom/org baselines
- CIS content
- Domain-controller-only audits as a primary mode
- macOS/Linux hosts (parsers may run for offline backup compare, but product target is Windows)
