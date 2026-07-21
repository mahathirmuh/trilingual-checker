# Trilingual Document Checker (.NET, SharePoint/OneDrive)

Detects Indonesian / English / 中文 presence in a corpus of documents, reconciles the masterlist
Excel's `INDONESIA` / `INGGRIS` / `CHINA` columns, recomputes `Trilingual`, and produces a
downloadable corrected workbook + change report — with a human-in-the-loop review step.

Built to **`SPEC-dotnet-web-v2.md`**. Source documents are read **directly from SharePoint/OneDrive
via Microsoft Graph (app-only)** — there is no file upload, and the source is never modified.

## Documentation

- `docs/PROJECT-ANALYSIS.md` — consolidated technical analysis of architecture, modules, runtime flow,
  coding conventions, configuration, risks, and recommendations.
- `docs/ARCHITECTURE-DIAGRAMS.md` — high-level architecture, layer breakdown, sequence flows, and
  data flow diagrams for onboarding and design discussions.
- `docs/IMPLEMENTATION-CHECKLIST.md` — prioritized implementation checklist for security, CI/CD,
  observability, deployment, and architecture hardening.
- `docs/TECHNICAL-BACKLOG.md` — structured technical backlog with epics, priorities, outcomes, and
  suggested execution order.
- `docs/DEPLOYMENT.md` — baseline deployment guide, release artifact usage, production config,
  verification, and rollback notes.
- `docs/OBSERVABILITY-STACK.md` — local Docker-based observability stack with OpenTelemetry
  Collector, Prometheus, Tempo, Grafana, and runbook steps.
- `src/TrilingualChecker.Web/appsettings.Production.example.json` — non-secret production
  configuration template.

## Solution layout

| Project | What |
|---|---|
| `src/TrilingualChecker.Core` | All logic: detection (§7), matching (§5), extraction (§6), masterlist loader, Graph source (§2b), orchestration (§11), export (§8), data-quality scan (§10). |
| `src/TrilingualChecker.Web` | Blazor Server UI + background `JobManager` + download endpoints. |
| `tests/TrilingualChecker.Tests` | 60 xUnit tests (detector, key/matcher, extraction, loader, Trilingual/Appendix-A, end-to-end). |

## Prerequisites

- .NET 10 SDK
- An Azure AD (Entra ID) **app registration** with **application** permission `Sites.Read.All`
  (admin-consented). App-only / daemon — no interactive user sign-in.

## Configure (do NOT commit secrets)

Use user-secrets for the Web project:

```bash
cd src/TrilingualChecker.Web
dotnet user-secrets init
dotnet user-secrets set "SharePoint:TenantId"            "<tenant-guid>"
dotnet user-secrets set "SharePoint:ClientId"            "<app-client-id>"
dotnet user-secrets set "SharePoint:ClientSecret"        "<client-secret>"
dotnet user-secrets set "SharePoint:DriveId"             "<drive-id>"
dotnet user-secrets set "SharePoint:MasterlistItemId"    "<driveItem-id-of-Masterlist.xlsx>"
dotnet user-secrets set "SharePoint:DocumentFolderItemId" "<driveItem-id-of-the-documents-folder>"
# optional: enables NTextCat refinement of short titles (SPEC §7.5)
dotnet user-secrets set "SharePoint:NTextCatProfilePath" "C:\path\to\Core14.profile.xml"
```

Drive/item IDs come from the SharePoint URL or Graph Explorer (`/drives/{id}/items/{id}`).
A sharing URL in the masterlist `Link` column is resolved automatically via `/shares/{id}/driveItem`.

## Run

```bash
dotnet build
dotnet run --project src/TrilingualChecker.Web
```

Open the URL printed by Kestrel. **Connect & Process** runs the batch on a background worker (survives
a page refresh; cancelable). **Review & Export** shows results, lets you resolve conflicts, and
downloads `Masterlist - Auto-filled.xlsx` + `changes-report.csv`.

Observability baseline:

- `GET /health/live` — liveness endpoint for host/process availability
- `GET /health/ready` — readiness endpoint that verifies required SharePoint configuration and a lightweight Microsoft Graph connectivity probe
- `GET /metrics` — JSON metrics snapshot for job totals, last job outcome, running jobs, and processed documents
- Serilog is configured as the primary logging pipeline; production can emit compact JSON logs to stdout
- OpenTelemetry metrics and traces are instrumented for ASP.NET Core, outgoing HTTP calls, runtime metrics, and internal job processing
- set `OpenTelemetry:OtlpEndpoint` to export telemetry to an OTLP collector such as Grafana Alloy or OpenTelemetry Collector
- for a local ready-made stack, run `docker compose -f docker-compose.observability.yml up -d`
- the local observability stack now includes `Prometheus`, `Tempo`, `Loki`, `Promtail`, and `Grafana`

## Test

```bash
dotnet test
```

## What is verified vs. needs your tenant

- **Verified by `dotnet test` (no external resources):** the detection algorithm, version-aware
  matching, extraction (real docx/xlsx round-trips), masterlist loading, the tri-valued column
  mapping, and the Appendix-A Trilingual recompute — plus a full end-to-end run against a fake source.
- **Compiles + boots, but needs real credentials to exercise live:** the Microsoft Graph calls
  (`GraphDocumentSource`). Provide the config above to run against your SharePoint.

## Notes / licensing (see SPEC v2 Lampiran B)

- **PdfPig** pinned to stable `0.1.15` (the `UglyToad.PdfPig` id only exposes an odd prerelease).
- **NPOI** pinned to `2.7.0` to stay pure Apache-2.0 — `2.8.0` requires accepting the "OSMF" EULA
  (a commercial maintenance-fee ask). NPOI is used only for legacy `.xls`; legacy `.doc` is flagged
  for the optional LibreOffice-headless fallback (no in-process HWPF in 2.7.0).
- **DocumentFormat.OpenXml** is the `.docx` extractor (captures body, headers/footers, nested tables).
- **NTextCat** code is MIT; bundled profiles are LGPL-2.1 / CC-BY-SA (commercial OK; CC-BY-SA needs
  attribution + share-alike if profile files are redistributed).
- **ClosedXML** does not round-trip PivotTables/charts — the `SUMMARY` sheet must be rebuilt
  separately (not done in-place); the original SharePoint file is never written.
- Transitive CVE advisories (`SixLabors.ImageSharp` via NPOI; `System.Security.Cryptography.Xml`)
  are bumped to patched builds in the Core `.csproj`.
