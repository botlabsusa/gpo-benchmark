# Third-party notices

GPO Benchmark includes or depends on the following third-party components.

## Microsoft Security Compliance Toolkit (baselines)

Normalized rule JSON bundled with this app is **derived from** publicly published Microsoft Security Compliance Toolkit baselines (Download Center). Microsoft retains copyright in the original SCT materials. This project does **not** redistribute the original SCT zip packages or Microsoft trademarks/logos as product branding.

Obtain official SCT packages from Microsoft when you need the original GPOs, LGPO, or Policy Analyzer tools.

## QuestPDF

- Package: QuestPDF (NuGet)
- License: MIT for Community use (companies/individuals under $1M USD annual revenue, open-source, non-profit, education — see QuestPDF licensing docs). This project sets `LicenseType.Community` at runtime.
- https://www.questpdf.com/

QuestPDF may bring transitive native dependencies (Skia and related). See the QuestPDF package `ExternalDependencyLicenses` folder in the NuGet package for full texts.

## Lato font family

- Embedded TrueType faces used for PDF reports.
- License: SIL Open Font License 1.1 (OFL-1.1). Full text: [third-party/Lato-OFL.txt](third-party/Lato-OFL.txt).
- Copyright of the Lato fonts belongs to their respective authors (Łukasz Dziedzic et al.).

## .NET / other NuGet packages

Runtime and libraries from the .NET 8 stack and NuGet packages referenced in the `.csproj` files (including System.CommandLine, System.Text.Json, Microsoft.Win32.Registry, System.Security.Principal.Windows) are used under their respective Microsoft / OSS licenses as published on NuGet.
