# Diagnostic Clinic Manager (originally built for Nasim Diagnostic X-ray Clinic) — Architecture Plan

**Status:** Draft v5 (2026-11-01) — Phases 1–9 built and live-verified 2026-09-22 (see §14). A post-launch **workflow redesign** (steps A–D), per-exam **pricing snapshot and discounts**, **AFN currency**, **paging/search on every list**, reporting/**Excel export** and a new **"Clinical Teal" theme** were then built and user-tested on 2026-11-01 — see §15–§23. That later work is **not yet committed to git** (policy: commit only when the user asks, and only the parts they name). VPN setup, real-server certificate/installer/service setup, native Dari review and the app icon remain — see §24.

**Scope confirmed with user:**
- **Multi-modality clinic (added 2026-09-22, not scoped when the app was first named):** the clinic
  offers **X-ray, ultrasound, and echocardiography** — not X-ray alone. App keeps the "X-ray
  Clinic" brand name regardless (user's explicit call, like OPD Clinic being branded "Rx Writer"
  despite being a general clinic app), but the data model and workflow cover all three. See §6.2.
- LAN-only, 2–5 PCs, one dedicated server PC, client-server with REST API, records/reports only (no DICOM image storage — applies to all three modalities, not just X-ray)
- **Confirmed: at least one clinic PC runs Windows 7/8** → client target is **net6.0-windows** (locked in, not a placeholder). Directly reuse OPD Clinic's Win7-compatibility fixes: BMP-only ICO (no PNG-compressed frames), `Window.Icon` class handler in `App.xaml.cs`, Viewbox+Canvas+Path vector icons instead of Segoe MDL2 Assets glyphs, `<LangVersion>12</LangVersion>` + `Polyfills.cs` shims for the `required` keyword on net6.0 BCL
- Bilingual **English + Dari UI with Solar Hijri (Shamsi) dates** — same pattern as OPD Clinic
- **Basic billing/invoicing in scope from the start** (exam pricing, per-patient invoices, payment tracking)
- **Remote maintenance access to the server PC needed** (RDP or similar) — see §7 and §11
- **Currency is Afghani (AFN)** (added 2026-11-01): every amount is shown with "AFN" — see §17.
- **Discounts and free exams are allowed** (added 2026-11-01): reception may give them with a required reason, tracked per exam with who/when/why — see §17.
- **The app is generic — one installation per clinic** (added 2026-11-01, user decision): the clinic's name, contact details and logo are data (Clinic Settings), not code — see §25. Any similar clinic can install its own copy and enter its own name.
- **Clinic time zone is Asia/Kabul (UTC+4:30)** (added 2026-11-01): timestamps stay UTC in the database; "today" and date ranges are evaluated in clinic time — see §15.

---

## 1. Goals

- Multi-PC clinic app covering **X-ray, ultrasound, and echocardiography** services: reception, technician, and radiologist/doctor stations all see the **same live data**, on the clinic's local network.
- User-level authentication with role-based permissions (admin / radiologist / technician / receptionist, plus custom roles). One generic "Radiologist" role covers whoever reports on any imaging study, regardless of modality — confirmed, no separate Sonographer/Cardiologist role needed for now; the custom-role system already supports adding one later without a code change if that changes.
- Encrypted backup & restore of the full dataset, triggerable by an admin.
- Self-updating: new versions are published as GitHub Releases and the app fetches/installs them automatically, following the proven pattern from the OPD Clinic app.
- C# throughout (WPF desktop client + ASP.NET Core backend).

## 2. Why client-server instead of shared SQLite

The OPD Clinic app (single-PC) uses a local SQLite file per machine — that pattern breaks down the moment two PCs need to see the same patient list live. For this app:

- A **central Web API** owns the database and all business rules (permission checks happen once, server-side — not duplicated per client).
- Client PCs are thin: they authenticate, call the API, render data. No direct DB access from clients, no file-locking issues, no risk of two PCs corrupting a shared SQLite file over a network share.
- This also leaves a clean path to remote/multi-site access later (not needed now, but the architecture doesn't block it).

## 3. Tech Stack

| Layer | Choice | Notes |
|---|---|---|
| Client UI | WPF, **net6.0-windows**, C# 12 | Confirmed: at least one clinic PC runs Win7/8 — same target as OPD Clinic (Win7 SP1 → Win11); reuse its Win7 fixes directly (BMP-only ICO, Viewbox+Path icons, `Polyfills.cs`) |
| Client MVVM | CommunityToolkit.Mvvm | Same pattern as OPD Clinic (`[ObservableProperty]`, `[RelayCommand]`) |
| Client i18n | `LanguageService` ResourceDictionary toggle (EN/Dari) + `AfghanShamsiDatePicker` + `PersianCalendar` | Direct reuse of OPD Clinic's bilingual pattern — see that project's [[afghan-shamsi-datepicker]] skill and `AppSessionProxy` pattern |
| Backend API | ASP.NET Core Web API, **.NET 8** | Server-only component — no Win7 constraint applies here, so the API itself can target current .NET regardless of client OS; hosted as a Windows Service on the server PC |
| Database | **PostgreSQL** (free, no per-core licensing, solid Windows support) | Runs on the server PC as a Windows service |
| ORM | Entity Framework Core + Npgsql provider | Server-side only — clients never touch EF/DB directly |
| Auth | ASP.NET Core Identity *or* custom user table (mirroring OPD Clinic's `User`/`Permission` model) + **JWT bearer tokens** | BCrypt.Net-Next for password hashing (proven in OPD Clinic) |
| Reports/PDF | QuestPDF | Same as OPD Clinic — A4 portrait, RTL Dari support, Calibri font, B&W print optimization patterns all reusable |
| Logging | Serilog, file sink on both client and server | Matches OPD Clinic's `%LocalAppData%\...\Logs\` pattern |
| Client updater | GitHub Releases API + Inno Setup installer | Same mechanism as OPD Clinic's Phase 21 auto-update |
| Backup format | AES-256 encrypted archive (custom `.nxb` format, same scheme as OPD Clinic's `.rxb`) | Server-side `pg_dump` wrapped in encryption, not a raw SQLite file copy |
| Remote server access | Windows RDP over VPN (see §7) | For admin/maintenance of the server PC only — not part of the clinic app's own network surface |

## 4. High-Level Topology

```
                     Clinic LAN (private, no internet exposure required)
 ┌───────────────────────────────────────────────────────────────────────┐
 │                                                                       │
 │   ┌─────────────────────┐        ┌───────────────┐  ┌───────────────┐│
 │   │   SERVER PC          │        │ Reception PC  │  │ Radiologist PC││
 │   │ ──────────────────── │        │ (WPF Client)  │  │ (WPF Client)  ││
 │   │ PostgreSQL (service)  │◄──────►│               │  │               ││
 │   │ ASP.NET Core API      │  HTTP  └───────────────┘  └───────────────┘│
 │   │  (Kestrel, Windows    │  (JWT)          ▲                 ▲        │
 │   │   Service, port 5001) │                 │                 │        │
 │   │ Backup files on disk  │                 └────────┬────────┘        │
 │   └─────────────────────┘                          ... more PCs ...   │
 │                                                                       │
 └───────────────────────────────────────────────────────────────────────┘
```

- The **server PC** is also usable as a normal client (runs both the API/DB service and a WPF client instance).
- Clients find the server via a **one-time Settings screen** (enter server IP/hostname + port, "Test Connection" button) — no need for network auto-discovery at this scale.
- HTTPS with a self-signed certificate (or an internal CA) is still worth doing even on a LAN, since patient data + login credentials cross the wire — see §7.
- **Accepted tradeoff (confirmed): single point of failure, no offline mode.** If the server PC is down (power loss, crash, disk failure), every client PC loses access until it's back — there's no local caching or offline fallback. For a small clinic this is acceptable as-is; the nightly encrypted backups (§8) protect the data itself, and downtime is treated as tolerable rather than something to engineer around. No UPS/runbook was requested — revisit only if this becomes a real operational pain point after launch.

## 5. Backend (ASP.NET Core Web API)

### 5.1 Hosting
- Published as a self-contained Windows Service (`Microsoft.Extensions.Hosting.WindowsServices`), auto-starts on server boot — no need for IIS.
- Listens only on the LAN interface; Windows Firewall rule scoped to the local subnet.

### 5.2 API surface (initial cut — the endpoints as built are listed in §21)
- `POST /api/auth/login` → JWT + refresh token
- `GET/POST/PUT /api/patients`
- `GET/POST/PUT /api/exams` (exam orders / studies — type, requesting physician, status)
- `GET/POST /api/reports` (radiologist findings/impression, PDF generation)
- `GET/POST/PUT/DELETE /api/users` (admin only)
- `GET/POST /api/roles` (custom roles, same permission-enum pattern as OPD Clinic)
- `POST /api/backup/create`, `POST /api/backup/restore` (admin only)
- `GET /api/system/version` (used by client update checker, and to confirm client/server compatibility)

### 5.3 Authorization model
Reuse the OPD Clinic pattern almost directly:
- A `Permission` enum (granular: `ViewPatients`, `ManageUsers`, `CreateReport`, `FinalizeReport`, `AmendReport`, `ManageBilling`, `ManageBackup`, …). Full list to be finalized during Phase 1 scaffolding.
- Built-in roles (Admin, Radiologist, Technician, Receptionist) map to permission sets; **custom roles** supported the same way OPD Clinic does it.
- Every API endpoint is decorated with a permission-based `[Authorize(Policy = "...")]`, checked server-side — the WPF client also hides UI it can't use, but the server is the actual enforcement point (important now that it's not a single-user desktop app).

### 5.4 Concurrency & validation
- Server-side is now the single source of truth, so this removes an entire class of bugs OPD Clinic had to handle client-side (e.g., "existing patient edits silently discarded" — see that project's memory). Optimistic concurrency tokens (`xmin` in Postgres, or a `RowVersion`) on mutable entities to catch two staff editing the same record.

## 6. Database

- **PostgreSQL 16**, installed as a Windows service on the server PC.
- EF Core migrations, same workflow as OPD Clinic (`dotnet ef migrations add ...`), run against the server DB from a dev machine or via a startup migration step in the API.
- **Confirmed: clean start, no legacy data import.** No existing digital patient/exam records to migrate — the app launches empty and staff enter data going forward. No import wizard needed (unlike OPD Clinic's now-removed Access import tool); revisit only if that changes before launch.
- Core entities to start with (deliberately minimal — extend per phase, not up front):
  - `User`, `Role`/`CustomRole`, `AuditLog`
  - `Patient`
  - `ReferringPhysician`
  - `ExamType` (lookup: modality/body part/**price** — feeds billing directly; `Modality` is free text — e.g. `"X-Ray"`, `"Ultrasound"`, `"Echocardiography"` — not an enum, so adding a new modality or ultrasound sub-type is data entry, never a schema change)
  - `ExamOrder` (patient + exam type + requested-by + **`Status`** enum: `Pending` → `InProgress` → `Completed` → `Reported`, plus `Cancelled`) — confirmed: full status workflow, not just "has a report or not." Lets each role's worklist filter to what's relevant to them (reception sees Pending, technician sees Pending/InProgress, radiologist sees Completed-awaiting-report).
    - **As built since Phase 9 (2026-11-01):** `ExamOrder` also carries `ExamNumber` (`E-000123`, unique, assigned at creation), `Price` (the exam type's list price **snapshotted at booking**), `DiscountAmount` / `DiscountReason` / `DiscountedById` / `DiscountedAt`, `PerformedById` / `PerformedAt` (set when the exam is completed) and `CancelReason`. The charge is `Price − DiscountAmount`. See §16–§17.
  - `Report` (findings, impression, reported-by, links to `ExamOrder`, **`IsFinalized bool`, `FinalizedAt`, `FinalizedById`**) — confirmed: reports lock on finalize (see §6.1 below)
  - `ReportAmendment` (report id, changed fields/diff or full snapshot, amended-by, amended-at, reason) — audit trail for any post-finalization change
  - `MeasurementFieldDefinition` (exam-type id, field key, label, unit, data type, display order, is active) — admin-configurable structured fields per `ExamType`, added for echo/ultrasound (see §6.2)
  - `ReportMeasurement` (report id, field-definition id, value) — the actual measurement values entered on one report
  - `Invoice` (patient + one or more `ExamOrder`s + total + status [Unpaid/Paid/Partially Paid])
  - `Payment` (invoice + amount + method [Cash/Card/etc.] + received-by + timestamp)
- No DICOM/image BLOBs per your answer — if a report needs to reference an external image, store a path/ID pointing at wherever the X-ray, ultrasound, or echo machine's own software keeps it, not a copy of the file. Applies equally across all three modalities.
- **Currency and discounts (2026-11-01):** the currency is AFN (§17). An invoice's `Total` is the sum of each exam's charged amount (list price minus discount); a visit where everything is free produces a `Total` of 0 that is created already `Paid`. Discounts are only allowed before an exam is invoiced; to change one afterwards, void the invoice (refunds exist since 2026-12-01, §28) and re-invoice.
- **Confirmed: cash-only billing.** One invoice can cover multiple exam orders, payments are recorded against an invoice, balance is computed (not stored) as `Invoice.Total - Σ Payments`. No tax, no insurance/payer accounts, no multi-currency — keeps Phase 5 small. Revisit only if the clinic's needs change.

### 6.1 Report finalization & amendment (confirmed)

Once a radiologist marks a report **Final**, it becomes read-only in the normal edit flow — matches standard medical-record practice and protects against silent changes after a report has been printed or handed to a patient/referring doctor.

- A separate **"Amend Report"** action (permission-gated, e.g. `AmendReport`, likely Admin + the reporting radiologist only) is the only way to change a finalized report.
- Each amendment writes a `ReportAmendment` row (who, when, what changed, why) rather than overwriting history — the original finalized content stays visible/auditable.
- `ExamOrder.Status` moves to `Reported` when its `Report.IsFinalized` becomes true; an amendment does not revert the exam status.

### 6.2 Structured measurements for echo/ultrasound (confirmed, added 2026-09-22)

X-ray reports stay free-text (Findings/Impression). Echocardiography and ultrasound reports
additionally need **structured measurement fields** — echo's are fairly standardized (LVEF,
chamber dimensions, valve gradients), but ultrasound's vary a lot by sub-type (abdominal vs.
obstetric vs. thyroid vs. renal, etc., each with different fields). Confirmed approach:
**generic, admin-configurable, template-driven fields** rather than hardcoding columns or
entities per exam sub-type — hardcoding would mean a code change + migration every time a new
ultrasound sub-type is added, which doesn't scale for a clinic that may add exam types over time.

**How it works:**
- Each `ExamType` (e.g. "Echocardiography", "Obstetric Ultrasound", "Abdominal Ultrasound") owns
  a list of `MeasurementFieldDefinition` rows — field key, display label, unit (e.g. `%`, `mm`,
  `cm`), data type (Number or Text for v1), and display order. An admin defines these once per
  exam type via an Options-style screen (same CRUD pattern as OPD Clinic's lookup-table options
  tabs) — no developer involvement needed to add a new field or a new ultrasound sub-type later.
- When a radiologist opens a report for an `ExamOrder`, the report form loads that order's
  `ExamType`'s `MeasurementFieldDefinition` list and renders a dynamic set of inputs alongside the
  usual Findings/Impression text — X-ray exam types simply have zero field definitions, so their
  report form looks exactly like it does today, no special-casing needed in the UI.
- Entered values save as `ReportMeasurement` rows (one per field per report), keeping `Value` as
  a string regardless of declared data type — validation/formatting (e.g. numeric-only input,
  unit display) happens in the UI layer based on the field definition, not the storage layer.
  This keeps the schema stable even if a future data type is added.
- This is purely additive to the schema already built in Phase 1 — no rework needed there.
  `MeasurementFieldDefinition`/`ReportMeasurement` land as part of Phase 3 (core clinic workflow),
  alongside the Patient/ExamOrder/Report screens and controllers that don't exist yet.

## 7. Security

- **JWT bearer auth**, short-lived access token + refresh token; token carries user id + role/permission claims.
- **HTTPS even on LAN** — a private/internal cert (self-signed, or issued once via a tiny internal CA) avoids sending passwords and patient data in plaintext over the clinic Wi-Fi/switch. This is a change from OPD Clinic (which had no network boundary at all) and shouldn't be skipped just because it's "just a LAN."
- Passwords: BCrypt (cost 12), same as OPD Clinic.
- Same lockout policy as OPD Clinic (5 failed attempts → `IsLocked`, admin unlock).
- Full audit log server-side (`AuditService` equivalent) — who viewed/edited/deleted what, when.
- API itself still only binds to the LAN interface — the clinic app's own traffic never needs to leave the local network.
- **Remote maintenance access (confirmed needed):** kept fully separate from the app's own API. **Confirmed approach: router-based VPN** — enable the clinic's router/firewall's built-in VPN server (WireGuard or OpenVPN, whichever it supports) so no extra software runs on the server PC itself; connect via VPN, then RDP normally to the server PC once inside the tunnel. Do **not** port-forward RDP (3389) or the API port directly to the internet — that's a common ransomware entry point for exactly this kind of small-business server. Needs confirming the actual router model supports VPN server mode before Phase 9; if it doesn't, fall back to the Windows VPN server role or a remote-support tool as documented alternatives.

## 8. Backup & Restore

Different from OPD Clinic's "zip up the SQLite file" approach, since data now lives in Postgres:

- **Create Backup** (admin-only, from the WPF client or a scheduled server task): server runs `pg_dump`, then encrypts the dump with AES-256 (same `Rfc2898DeriveBytes.Pbkdf2` + AES-CBC scheme proven in OPD Clinic's `.rxb` format) into a `.nxb` file, written to a configurable backup folder (ideally on a second drive or network share, not just the server's C: drive).
- **Restore** (admin-only): decrypts, then `pg_restore` into a fresh/target database, inside a maintenance window (API should refuse normal traffic or run in a "restore in progress" mode while this happens).
- **Scheduled automatic backups**: a background hosted service on the API (e.g., nightly) — recommended in addition to the manual admin button, since a multi-PC clinic app is a bigger loss if data is lost than a single desktop.
- Keep the last N backups; surface "Last Backup" date/size on the client dashboard (same UX as OPD Clinic's Dashboard cards).

## 9. Auto-Update System

Two independent pieces, both using GitHub Releases (public repo, same as OPD Clinic — private repos return 404 to unauthenticated API calls):

1. **Client updater** (each WPF PC): near-identical to OPD Clinic's Phase 21 — checks `GET /repos/{owner}/{repo}/releases/latest` on startup (with a cooldown file), compares `<Version>`, prompts, downloads the installer, runs it, relaunches. All the pitfalls already documented in OPD Clinic's memory (7-digit hex colors, file-stream-locked-at-Process.Start, `skipifsilent` blocking relaunch, three csproj version fields) apply directly here — reuse that checklist.
2. **Server updater**: since there's only one server instance, this can be simpler — either (a) the same GitHub-release-based checker running as part of the API, which downloads a new self-contained build and stages it for the admin to apply during a maintenance window (auto-swapping a running Windows Service binary is messy), or (b) just a documented manual update procedure for now. Recommend starting with (b) and automating later if it proves annoying.

## 10. Client (WPF)

- Reuses proven OPD Clinic patterns: MVVM, `CommunityToolkit.Mvvm`, DialogHelper, idle-lock, keyboard shortcuts, Serilog + global exception handler, QuestPDF reports.
- New concern versus OPD Clinic: **network resilience**. The client now depends on the server being reachable. Needs:
  - Clear "Server unavailable" state instead of silent failure/crash.
  - Retry/backoff on transient network errors.
  - Explicit login-session expiry handling (refresh token flow).
- `HttpClient`-based `ApiService` layer replacing OPD Clinic's direct `AppDbContext` factory usage — this is the main structural difference in the client codebase.

### 10.1 UI Design System — Ocean Breeze (confirmed 2026-09-22) → superseded by "Clinical Teal" (2026-11-01)

> **Update 2026-11-01:** the user found the Ocean Breeze look "off" (white-on-white, royal blue, every item an outlined button) and chose **Clinical Teal** from a visual comparison. The palette and control styles below are **superseded** — see §20 for the current theme. What still applies from this section: Segoe UI, the control inventory, and the **Win7 rule that every icon must be a Viewbox+Canvas+Path vector, never a Segoe MDL2 glyph**.

**Confirmed: use the Ocean Breeze design system** (the `ocean-breeze-wpf-ui` skill — production-proven in PharmaCare Pro), rather than reinventing OPD Clinic's ad-hoc Styles.xaml or starting from scratch.

- **Palette:** light theme, `#F8FAFC` page bg / white cards, `#1D4ED8` accent blue (primary buttons, focus rings, title bars), `#0F172A`/`#334155`/`#64748B` text hierarchy, semantic Danger `#DC2626` / Success `#16A34A` / Warning `#D97706`.
- **Controls covered:** `ModernTextBox`, `ModernComboBox`, Primary/Secondary/Danger/Success buttons, `CardBorder`, `ModernDataGrid`, frameless dialog windows (colored title bar + drop shadow), page header bars, filter/toolbar bars, status badges, KPI/stat cards, a currency-column pattern.
- **Font:** Segoe UI (not OPD Clinic's Calibri) — fine on Win7 (ships since Vista); this app will look visually distinct from OPD Clinic/PharmaCare Pro's exact shade only in the accent hex (`#1D4ED8` vs OPD Clinic's `#1565C0`), not a technical concern, just noting it won't be pixel-identical to either sibling app.

**⚠️ Critical adaptation required — Win7 icon compatibility:** Ocean Breeze's documented icon usage is plain `Segoe MDL2 Assets` glyphs (`&#xE721;` etc.) rendered as `TextBlock` text. OPD Clinic already hit this exact failure mode — those glyphs silently fail to render on Windows 7 — and fixed it by replacing all 35 glyphs with `Viewbox+Canvas+Path` vector icons (Material Design paths). Since this client also targets net6.0-windows for a Win7/8 PC:
- Every Ocean Breeze icon (search, calendar, chevron, add, delete, edit, refresh, print, save, etc.) must be built as a `Viewbox+Canvas+Path` vector icon from the start, not as an MDL2 glyph — bake this into the Phase 2 (bilingual shell) or an early "icon set" task, not retrofitted after most views are built.
- Apply this to every place Ocean Breeze's reference XAML shows a glyph: ComboBox chevron, DatePicker calendar toggle, dialog close button, nav icons, toolbar buttons.
- Everything else in Ocean Breeze (color brushes, control templates, dialogs, cards, DataGrid) is pure vector/XAML and Win7-safe as documented — no changes needed there.
- Same title-bar-icon caveat as OPD Clinic applies separately (BMP-only `.ico`, `Window.Icon` class handler) — unrelated to Ocean Breeze itself, still needed for the app's own window/taskbar icon.

## 11. Deployment

- **Server PC**: one installer sets up PostgreSQL (or a documented prerequisite install) + the API Windows Service + firewall rule. Inno Setup, same tool as OPD Clinic.
- **Client PCs**: a separate, lighter installer (just the WPF app), same GitHub-release auto-update flow as OPD Clinic.
- **Confirmed: single public repo, two release tag prefixes** — `HamedRawand/Xray-Clinic` (repo name finalized 2026-09-22) with tags like `client-vX.Y.Z` and `server-vX.Y.Z`. The client updater's `GET /repos/{owner}/{repo}/releases/latest` call needs to filter by tag prefix (or use a dedicated "latest client release" query) rather than trusting GitHub's single `/latest` endpoint, since that endpoint only ever returns the most recently published release regardless of which component it's for — worth flagging as an implementation detail, not just picking the naming convention.

## 12. Suggested Build Phases

1. **Foundation** — Postgres schema, EF Core migrations, API skeleton, JWT auth, user/role/permission model, seed admin account.
2. **Bilingual shell** — `LanguageService` toggle, EN/Dari resource dictionaries, RTL FlowDirection plumbing, `AfghanShamsiDatePicker` wired into the client shell early (retrofitting bilingual support later touches every view, as it did in OPD Clinic — cheaper to build it into the shell from phase 2 than bolt on afterward).
3. **Core clinic workflow** — patients, exam orders, reports (incl. §6.2's template-driven measurement fields for echo/ultrasound), referring physicians; WPF client screens calling the API.
4. **PDF reports** — QuestPDF report generation (reuse OPD Clinic's PdfService patterns, incl. Shamsi date formatting).
5. **Billing** — `ExamType` pricing, `Invoice`/`Payment` entities and API endpoints, invoice screen + payment recording, receipt PDF.
6. **User management & audit** — admin CRUD, custom roles, audit log viewer.
7. **Backup/restore** — pg_dump-based encrypted backup, manual + scheduled, restore flow.
8. **Auto-update** — client updater first (higher value, more PCs), then server update process.
9. **Hardening** — network resilience, HTTPS/cert setup, idle lock, lockout policy, router-based VPN + RDP remote-access setup for the server PC, load-test with all clinic PCs open at once.
10. **Workflow redesign (2026-11-01)** — A: exams register; B: status workflow, queues, permission-aware UI; C: reception check-in; D: dashboard, statistics, Excel export. See §15.
11. **Refinements (2026-11-01)** — pricing snapshot, discounts/free exams, AFN currency, paging and search on every list, patient exam count / last visit, invoice totals + export, Clinical Teal theme. See §16–§20.

## 13. Open Questions

None outstanding for the built system. Deliberately **deferred** ideas (raised during the 2026-11-01 work, not needed yet):

- Discounts **after** payment (needs a refund/credit-note flow) and discount **limits / admin approval thresholds** (e.g. reception up to 20 %, larger needs admin) — the user chose "reception too, with a required reason".
- Editing an exam's **list price** per exam (only discount/free exists).
- Making the **currency configurable** (it is a single constant, `Currency.Code = "AFN"`).
- A **server-side installer / Windows Service package**, an **app icon**, an **x86 build** for the Win7/8 PC, and a native-speaker **Dari review** — see §24.

---

## 14. Phase 9 Hardening — what shipped (2026-09-22)

- **Silent token refresh**: expired access tokens are now transparently refreshed and the
  original request retried — previously every action just failed with no recovery once the
  30-minute access token expired. Live-verified with a temporarily-shortened 1-minute token.
- **JWT clock skew tightened** from the 5-minute library default to 30 seconds — `Jwt:AccessTokenMinutes`
  now actually reflects the token's real accepted lifetime.
- **Idle lock**: the whole app (every open window, not just the main one) locks after 10 minutes
  of no mouse/keyboard input; unlocking requires the current user's password via a dedicated
  `POST /api/auth/verify-password` endpoint that doesn't touch session tokens or lockout state.
  Live-verified with a temporarily-shortened 20-second threshold.
- **HTTPS with trust-on-first-use certificate pinning**: a self-signed cert (5-year validity,
  bound to the server's actual hostname) can be enabled via `Https:Enabled`/`Https:PfxPath`
  config. The client never blindly trusts any self-signed cert — `ServerSettingsWindow` shows the
  presented certificate's fingerprint and requires an explicit "Trust This Certificate" click
  before pinning it; every connection after that is validated against that exact thumbprint, not
  just "any cert this server happens to present." HTTP stays available in parallel (no forced
  redirect) so clients can opt into HTTPS one at a time rather than an all-or-nothing cutover
  breaking anyone who hasn't gone through the trust step yet. Live-verified end-to-end.
- **Load test**: 20 concurrent simulated clinic PCs (well beyond the real 2–5 PC scale) each
  logging in and doing 8 rounds of list+create against the real API and Postgres — 340/340 calls
  succeeded, 0 errors, all 235 resulting records had unique auto-generated codes (confirmed no ID
  collisions or lost writes under concurrent load), completed in ~3 seconds.
- **Lockout policy**: already built and verified in Phase 1/6 — no new work needed here.

### 14.0 Server package (built 2026-11-02 — see `DEPLOYMENT.md` for the runbook)

`deploy\server.iss` builds `DiagnosticClinicManager_Server_Setup_v<ver>.exe` (self-contained API, no .NET needed on the server). It runs `deploy\Install-Server.ps1`, which:
installs PostgreSQL 17 silently if absent (EnterpriseDB installer, signature checked) → creates the `clinic` database + its own login → generates the JWT secret, the backup encryption password and a random initial `admin` password
→ issues a 5-year self-signed certificate (SANs: host name, FQDN, localhost, all LAN IPs) → writes `%ProgramData%\DiagnosticClinicManager\server.settings.json` (admins + service only) →
registers the `DiagnosticClinicManagerServer` service (delayed auto-start, depends on PostgreSQL, auto-restart on crash, **Local Service** account) → firewall rule for TCP 5443 from the local subnet only → starts it and
health-checks it over HTTPS. Re-running a newer installer is the **upgrade** path (keeps DB/secrets/certificate, takes a `pre-upgrade-*.dump` first).
API changes that made this possible: `UseWindowsService`, optional external `server.settings.json` (env var `DCM_SERVER_SETTINGS` overrides its path), `Seed:InitialAdminPassword` (the published default `Admin@1234` is used only on dev machines), API logs moved to `%ProgramData%`, API assembly renamed `DiagnosticClinicManager.Server`, version 1.1.0.
**Verified 2026-11-02:** published server run against the dev DB with generated cert + settings file (HTTP + HTTPS, thumbprint matches); elevated dry-run on the dev PC (temporary service `DcmTestServer`, ports 6080/6443): fresh install, restart, upgrade pass with safety dump — 25/25 checks (service account, auto-start, PostgreSQL dependency, failure actions, firewall scope, folder ACLs, settings/secrets/cert files, seed password removed, clean uninstall).
**Server 1.1.1 (2026-11-02, readiness pass):** production now REFUSES to seed the administrator without `Seed:InitialAdminPassword` (the published default `Admin@1234` works only in the Development environment); backup/restore failures are logged server-side.
Verified on a throw-away PostgreSQL cluster (no admin needed): empty DB → all 7 migrations apply, generated admin password signs in / default rejected, encrypted backup via the API, restore rehearsal (wrong password refused, data returns), guard test (Production refuses, Development still seeds, Production + seed works).
Verified in an elevated run: the service as **Local Service** creates and restores backups itself, survives a restart and reports 1.1.1 (19/19).
One unexplained HTTP 400 on the very first service restore attempt did not reproduce (the rerun and 24 non-elevated backup/restore rounds all passed) — restore failures are now logged so a recurrence is diagnosable. The first start of a freshly installed service can take minutes (antivirus scan); the setup script now says so.
Known minor: two backups made in the same second share one file name (the second overwrites the first).
**Server 1.1.2 (2026-11-02, first real-PC test):** on the user's own Windows 11 PC (build 26300) the service crashed on start as **Local Service** with `CryptographicException: Access denied` while importing the HTTPS .pfx (its key-store write was refused); run by hand as admin the same server was fine. 1.1.2: (1) `ServerCertificate.Load` tries the account's key store, then the machine key store, then memory-only; (2) setup retries with the **System account** when the service cannot start and later runs keep that account; (3) the passwords/superuser password are written to `INSTALL-SECRETS.txt` as soon as they exist, and a later run recovers them from a still-present `Seed` section (a failed first run no longer loses them); (4) unhandled startup exceptions are written to the server log. Verified by an elevated test that denies Local Service the .pfx (16/16: normal install, recovery to LocalSystem, later upgrade keeps it, passwords recovered). Not reproducible here: the exact key-store failure itself, so whether the new loader alone would have fixed the user's PC is unproven — the System-account fallback is the guaranteed part.
**NOT verified (needs a clean PC):** the silent PostgreSQL install itself (the `--superpassword … --unattendedmodeui none` flag set is the documented BitRock/EDB one but could not be exercised here), the Inno wizard end to end, and reboot auto-start.

### 14.1 Still manual (not automatable from a dev session) — checklist for the real deployment

- Status 2026-11-02: the server package (§14.0) replaces the manual steps below (certificate, service, firewall are automated by `Install-Server.ps1`); the runbook is `DEPLOYMENT.md` and the PDF manual. Items still genuinely manual: the VPN/router item, "Trust This Certificate" on every PC, the first backup + an off-PC copy, and the reboot check.
- [ ] Confirm the clinic's actual router supports VPN server mode (WireGuard/OpenVPN) — see §7.
      If not, fall back to the Windows VPN server role or a remote-support tool.
- [ ] Once the server PC is physically deployed, regenerate the self-signed HTTPS certificate
      bound to *that* machine's real hostname/IP (the one made this session is bound to the dev
      machine's hostname and isn't valid for the real server).
- [ ] Each clinic PC does its own one-time "Trust This Certificate" step in Server Settings after
      the real server is deployed — this is by design (TOFU), not a gap to close later.
- [ ] Decide whether to eventually re-enable `app.UseHttpsRedirection()` once every clinic PC has
      completed the trust step, to stop accepting plain HTTP entirely.
- [x] (done 2026-11-02, client-v1.1.0) Everything in §15–§23 was uncommitted — when releasing, the user names which parts to commit; then cut `client-v1.1.0` (three-field version bump + `installer.iss` + two-step `gh release create` / `upload`).
- [ ] (added 2026-11-01) After upgrading, **users must sign out and back in** to receive the new `ApplyDiscount` permission claim; custom roles need it ticked in Custom Roles.
- [ ] (added 2026-11-01) The database migrates itself on API start (`AddExamRegister`, `AddExamWorkflow`, `AddExamPrice`, `AddExamDiscount`) — take a backup first on the real server.

---

## 15. Workflow redesign — steps A–D (built and user-tested 2026-11-01)

**Why:** with ~30 patients/day (some with several exams) the app was patient-centric: an exam could only be reached by
opening its patient, lists were silently capped at 500 rows, nothing could count "Chest X-rays today", and a visit took
five separate screens. The redesign adds a searchable, all-history exams register and a reception-first flow.

| Step | What | Key pieces |
|---|---|---|
| **A** Exams register | Cross-patient list of every exam, searchable and filterable, paged, with counts | `GET /api/exam-orders/search`; filters: search (name / patient ID / phone / exam no.), period presets (Today … All time, Shamsi-aware), exam type, modality, status, referring physician, billing (not invoiced / unpaid / paid / discounted / free); per-exam-type count chips; `ExamNumber` (`E-000123`); `ClinicClock` (clinic-local days); indexes on date / type / status / patient |
| **B** Status & queues | Exam lifecycle buttons, role queues, permission-aware UI | §16 |
| **C** Check-in | One reception window: find or register the patient (duplicate warning), tick several exams, pick the doctor once, discounts, invoice, payment, receipt | `CheckInWindow`; one transactional `POST /api/check-in` (patient + exams + invoice + payment all-or-nothing); `GET /api/patients/possible-duplicates` (same phone, or the name — a single word must match exactly, several words must all appear in any order) |
| **D** Reporting | Dashboard, statistics, Excel export | §19 |

**Clinic time:** `ClinicClock` (`Clinic:TimeZoneId`, default `Asia/Kabul`, fixed UTC+4:30 fallback because Afghanistan has no DST)
converts the clinic-local calendar dates the client sends into UTC bounds; the client converts UTC timestamps to the PC's local
clock for display (`CalendarFormat`). Before this fix every date-time column was ~4.5 h behind.

## 16. Exam lifecycle, queues and permission-aware UI

- **Transitions (enforced server-side, `PUT /api/exam-orders/{id}/status`):** Pending → InProgress | Cancelled;
  InProgress → Completed | Pending | Cancelled; Completed → InProgress (reopen). **Reported** (set by finalizing the report) and
  **Cancelled** are terminal; a finalized report only changes through the audited Amend flow.
- **Completing** an exam records `PerformedById/At` (cleared on reopen). **Cancelling** needs a reason (kept in the audit log) and is refused
  if the exam is already invoiced (void the invoice first, optionally cancelling its exams in the same step — §28); cancelled exams are excluded from invoicing, reports and statistics counts.
- **Queues** (one-click filters on the Exams screen, all-time, with live counts from `GET /api/exam-orders/queue-counts`, refreshed every 30 s):
  Waiting for technician (Pending), In progress, Waiting for report (Completed), Needs billing (not invoiced, not cancelled), Unpaid.
  Radiologists land on *Waiting for report*, technicians on *Waiting for technician*, admins on the Dashboard, reception on Patients.
- **Permission-aware UI:** sidebar items and buttons the user can't use are hidden (the server remains the enforcement point); the report
  window is read-only for users without `CreateReport` / `FinalizeReport` / `AmendReport`.
- **Exams grid (default window ≈ 920 px of grid):** one primary workflow button per row (Start / Complete / Reopen) plus a **⋯** menu
  (Open report, Open patient, Discount, Cancel exam — built per row from status and permissions). *Performed by* is a tooltip on the status badge;
  the referring physician is a tooltip on the exam type (both are in the Excel export).

## 17. Pricing, discounts and currency

- **Price snapshot:** `ExamOrder.Price` copies the exam type's price when the exam is booked; invoices, statistics and receipts use it, so later
  list-price changes never rewrite history. Migration `AddExamPrice` backfilled existing exams (exam type price, or the invoice total for an exam alone on an invoice).
- **Discounts / free exams (user decision: reception may give them, with a required reason):** new permission **`ApplyDiscount`**
  (Admin + Receptionist by default; appended last in the enum so stored custom-role lists stay valid). Per exam: `DiscountAmount`, `DiscountReason`,
  `DiscountedById`, `DiscountedAt`; charged amount = `Price − DiscountAmount`; free = discount equals price. Set at check-in (per-exam *Charge* box,
  *Free* button, reason) or before invoicing via `PUT /api/exam-orders/{id}/discount` (`ExamDiscountDialog`). Rules: reason required, charge between 0 and list price,
  refused once invoiced or cancelled, stale `RowVersion` → 409, audit entries `ExamDiscountApplied` / `ExamDiscountRemoved`.
  Accountability: statistics/dashboard show discounts given, discounted and free exam counts and a **discounts-by-staff-member** table;
  the register can filter Discounted / Free.
- **Invoices:** `Total` = Σ charged amounts; lines carry `ListPrice`, `DiscountAmount`, `DiscountReason`; the receipt PDF and invoice detail show the discount and reason;
  an all-free visit gets a 0 total invoice already `Paid`.
- **Currency:** `NasimXray.Shared.Currency` (`Code = "AFN"`, `Format(decimal)` → `1,500.00 AFN`, invariant culture) is the only formatter — used by all views,
  `MoneyConverter` in XAML, the PDF receipt, server messages and audit details; Excel money cells stay numeric with number format `#,##0.00 "AFN"`; amount input labels say "(AFN)".

## 18. Lists, paging and search

The old silent `Take(500)` cap is gone. `PagedResult<T>` (+ `Paging.Normalize`: page clamped to 1..last, page size ≤ 200, default 50) and a shared
`PagerControl` ("Page x of y · N records", hidden when everything fits on one page) serve:

| List | Search / filters |
|---|---|
| Exams register (§15) | see above |
| Patients | name / patient ID / phone; shows **Exams** (non-cancelled count) and **Last visit** columns |
| Invoices | patient name / patient ID / invoice no. (`12` or `#12`), status; **footer totals** (Total, Paid, Balance) over *all* matching invoices (`InvoiceListResult` sums), **Export to Excel** (sheet "Invoices" with totals row + sheet "Payments") |
| Audit log | text (user / action / details), action drop-down (`GET /api/audit-logs/actions`), clinic-local date range |

## 19. Reporting and Excel export

- **Dashboard** (`GET /api/stats/dashboard`): today's exams / patients / new patients, the five queue sizes (cards open that queue), exams by type and status, and — only for users with
  `ViewBilling` — money collected today (cash / card / other), invoiced today, outstanding balance, discounts and free exams.
- **Statistics** (`GET /api/stats/report?dateFrom&dateTo`, ≤ 1100 days): totals, breakdowns by exam type / modality / referring physician / day, cash by staff member, discounts by staff member;
  period presets follow the active calendar (this month / this year in Shamsi when selected). Aggregation is done in memory because grouping by clinic-local day can't be expressed in SQL.
  Money fields are `null` without `ViewBilling`.
- **Excel** (ClosedXML 0.102.3, `ExcelExportService`): register export (all filtered rows, cap 50 000), statistics workbook (summary + one sheet per breakdown), invoices export (cap 20 000).
  Sheets are right-to-left in Dari; dates are text in the active calendar; money/count cells are real numbers.

## 20. UI theme — "Clinical Teal" (replaces Ocean Breeze)

Single palette file `Resources/Colors.xaml`; every style uses `DynamicResource` brushes (retune the whole app there).

- Dark teal sidebar `#0E3B43` (active item `#16626E` with a `#5EEAD4` bar; flat `NavButton` style, `Tag="Active"` set by `MainWindow.ShowContent` according to the view shown;
  the bright `NavPrimaryButton` is *+ New Check-in*), cool grey-blue page `#EEF3F5`, white cards, accent **cyan `#0E7490`** (deliberately not green, so it can't be confused with the green of "paid"/"reported"),
  thin 1 px `#CBD5E1` inputs that turn accent on focus, text `#0F172A` / `#475569` / `#64748B`.
- **Status badges** (`StatusBadge` control + `StatusToBadgeKindConverter`): Pending amber, In progress cyan, Completed blue, Reported / Paid green, Cancelled grey, Unpaid red, Partly paid amber.
- Themed `CheckBox`, `ComboBoxItem`, `ListBoxItem`, `ContextMenu` / `MenuItem`; one shared `ModernDataGridCell` (text vertically centred, accent tint when selected); a `DangerButton` with its own hover;
  the Windows system highlight brushes are overridden so Windows-blue selection never appears.
- Fixes found while building it: text inside inputs was indented twice (template margin + automatic padding); resource strings with trailing spaces need `xml:space="preserve"`;
  fixed-width columns made star columns collapse below ~1400 px, so grids are sized for the default window (≈ 920 px of grid).
- PDF accent colour and Excel header fill follow the palette.

## 21. API surface as built

`auth` (login, refresh, change-password, verify-password) · `patients` (paged list with exam count / last visit, get, create, update, **possible-duplicates**) ·
`exam-orders` (legacy list by patient/status/uninvoiced, **search**, **export**, **queue-counts**, get, create, **PUT {id}/status**, **PUT {id}/discount**, and `{id}/report` get / save draft / finalize / amend) ·
**`check-in`** (POST) · **clinic profile** (public `GET system/clinic`, `GET system/clinic/logo`; `PUT clinic`, `PUT/DELETE clinic/logo`) · `invoices` (paged list with sums, **export**, get, create, `{id}/payments`) · **`stats`** (dashboard, report) · `audit-logs` (paged, **actions**) ·
`users`, `roles`, `exam-types` (+ `measurement-fields`), `referring-physicians`, `backup` (list / create / restore), `system/version`.

**Permissions** (`Permission` enum): ViewPatients, ManagePatients, ViewExamOrders, ManageExamOrders, ViewReports, CreateReport, FinalizeReport, AmendReport, ViewBilling, ManageBilling,
ProcessPayment, ManageUsers, ManageRoles, ManageExamTypes, ManageReferringPhysicians, ManageBackup, ViewAuditLog, **ApplyDiscount**, **ManageClinicSettings**.

## 22. Data-model changes since Phase 9 (EF migrations, all applied automatically at API start)

`InitialCreate`, `AddClinicalWorkflow` (Phase 3) → `AddExamRegister` (`ExamNumber` + indexes) → `AddExamWorkflow` (`PerformedById/At`, `CancelReason`) → `AddExamPrice` (`Price`, backfilled) → `AddExamDiscount` (discount columns) → `AddClinicProfile` (single-row `ClinicProfiles` table; **no data inserted by the migration** — the seeder creates a neutral "My Clinic" row).
→ *(2026-12-01, unreleased)* `AddInvoiceVoid` (`Invoices.VoidedAt/VoidedById/VoidReason/VoidedLinesJson`, `Payments.IsRefund` — §28)
→ *(2026-11-25, unreleased)* `AddReportEditor` (`Reports.ContentXaml/LayoutJson`, `ReportAmendments.PreviousContentXaml`, new `ReportTemplates` table) → `AddBuiltInTemplateOverrides` (`ReportTemplates.BuiltInKey` with a unique filtered index, `IsHidden`) — see §27.
`ExamOrder.RowVersion` (Postgres `xmin`) keeps protecting concurrent edits. The app's database role cannot create databases (least privilege) — keep it that way.

## 23. Verification approach and known limitations

- Server logic was verified with throwaway harness programs that call the real controllers: **read-only** checks against the dev database (paging, sums, counts, filters), rolled-back transactions
  (pricing/stat checks), and — for check-in, which opens its own transaction — a **throw-away schema** (`scratch_discount_test`) that was dropped afterwards. A clean `dotnet build` does not catch missing DI registrations or view-load errors.
- UI verification without logging in: a harness references the Client project, merges the real resource dictionaries, instantiates **every** view/dialog (null API client) to catch XAML/resource errors, renders views to PNG
  (`RenderTargetBitmap`) and generates sample Excel/PDF files for inspection.
- **Known limitations:** Dari text is machine-assisted; the Exams/Dashboard/Statistics screens were verified by rendering with sample data and by the user, not with a stub server; discounts after payment and discount limits are not built;
  `Currency` is a constant; the stray `ARCHITECTURE_PLAN.html` next to this file is an old auto-generated preview (git-ignored) and is **out of date** — this markdown file is the source of truth.

## 24. What remains (updated 2026-12-01 — releases 1.2.0 and 1.2.1 are published, see §29 and §30)

Current releases: **client 1.1.3**, **server 1.1.2** (committed and pushed as of 2026-11-02; see §14.0, §25, §26).
**Since then (2026-11-25) §27 was built and is UNCOMMITTED and UNRELEASED** — thermal receipt printing, the Word-like report editor, pre-printed paper mode and customizable built-in templates. Shipping it needs a client version bump (and a server bump, because of the API changes and two new migrations), the usual "shall I publish?" confirmation (the repo is public), a refreshed PDF manual, and real-hardware checks (see §27 "Not verified").

0. ~~Product naming~~ — done 2026-11-02 (§25): "Diagnostic Clinic Manager"; only the GitHub repo name (`Xray-Clinic`) was left as is (GitHub redirects the old name; renaming is optional).
1. **Real-server deployment — in progress.** The server installer, service, certificate, firewall rule, secrets and upgrade path are built and were exercised on the user's two spare PCs (a server and a client; first-run problems found and fixed in client 1.1.1–1.1.3 / server 1.1.1–1.1.2). **Still to check on real PCs:** service auto-start after a reboot, the full scenario run (check-in → workflow → report → invoice/discount → backup + restore), the client auto-update, and the router VPN / remote-access arrangement.
2. **Native-speaker review of the Dari text** (all new screens included) and a **Dari version of the PDF manual** (the manual is English only).
3. ~~App icon~~ — done in 1.1.3 (BMP-format multi-size ICO, §26). **x86 / Windows 7 client** is still open, and only matters if the clinic's older PC needs it (the current client is 64-bit Windows 10/11).
4. ~~Commit and release~~ — done: client 1.1.0 → 1.1.3 and server 1.1.0 → 1.1.2 published as GitHub releases; the installer asset is verified against the local build each time.
5. Optional later: partial refunds / credit notes and a refund slip (voiding with a full refund is built, §28), discount limits/approval, per-exam list-price edits, configurable currency, rebuilding the server installer to refresh its bundled manual copy.

## 25. Clinic profile — one installation per clinic (built 2026-11-01)

**Decision (user):** each clinic has its own installation (own server PC, own database); a new clinic installs the app and enters its own name once.
Multi-tenant hosting of several clinics in one database was considered and **rejected as out of scope** (every table would need a clinic id).

- **Data:** one-row table `ClinicProfiles` — English name (required), Dari name, tagline (the line under the name on printouts, e.g. services offered), address, phone, email,
  optional logo (PNG/JPEG ≤ 300 KB, validated by file signature), `IsConfigured`, `UpdatedAt`, `xmin` row version. A fresh install is seeded with the neutral placeholder "My Clinic"
  (never a real clinic's name — the migration inserts nothing).
- **API:** reading is **public** (`GET /api/system/clinic`, `…/logo`) because the login screen shows the clinic name before anyone signs in (none of it is secret);
  changing it needs the new permission **`ManageClinicSettings`** (`PUT /api/clinic`, `PUT/DELETE /api/clinic/logo`), audited (`ClinicProfileUpdated`, `ClinicLogoUpdated/Removed`).
- **Client:** `ClinicInfoService` loads the profile (and caches it on disk so the right name shows even when the server is briefly unreachable), replaces the application-level
  `App.Title` resource — so the window titles, top bar, login screen and **every message-box title** change live — and follows the UI language (English UI → English name, Dari UI → Dari name,
  falling back to the other). The main window refreshes every 2 minutes, so other PCs pick up a change within a couple of minutes. `ClinicLogoImage` shows the logo in the top bar and on the login screen.
- **Clinic Settings screen** (sidebar, admins by default): the fields above, logo choose/remove, live preview. Until the profile has been saved once, admins see a yellow
  "set up your clinic" banner with an *Open Clinic Settings* button.
- **Printouts:** the letterhead of reports and receipts is built from the profile — optional logo, English and Dari names side by side, tagline, and an address · phone · email line;
  it degrades gracefully (English only, or the neutral name when nothing is configured). The old hard-coded "X-ray · Ultrasound · Echocardiography" line is now just the clinic's tagline.
- **Product name: "Diagnostic Clinic Manager"** (user decision, 2026-11-02). Renamed: the Inno Setup installer (`installer.iss` — app name, shortcuts, install folder `DiagnosticClinicManager`,
  output `DiagnosticClinicManager_Setup_v…`; the `AppId` GUID is **unchanged** so existing installs upgrade in place, and `[InstallDelete]` removes the old `NasimXray.Client.*` files), the client exe
  (`AssemblyName` → `DiagnosticClinicManager.exe`, plus product / title / description file properties), the neutral fallback title (`App.Title`, `ClinicInfoService`), the updater's user-agent and temp-file name,
  and the per-machine data folder (`%LocalAppData%\DiagnosticClinicManager` for client settings / logs / clinic cache and API logs, `%ProgramData%\DiagnosticClinicManager\Backups` for the default backup folder).
  `NasimXray.Shared.AppFolders.Resolve()` is the single place that builds those paths and **moves an existing `NasimXrayClinic` folder across once**, so no one loses the server URL, trusted-certificate pin or backups.
- **Deliberately NOT renamed:** the internal project / namespace names `NasimXray.*` (~500 occurrences, invisible to users, zero benefit); the JWT `Issuer` / `Audience` strings (renaming would sign everyone out and
  must stay in step with each server's config); the GitHub repo / update feed `HamedRawand/Xray-Clinic` (renaming a repo is outward-facing — GitHub redirects the old name, so installed clients keep updating either way;
  decide at release time); the solution folder name. Domain terms (X-ray / ultrasound / echo modalities, the Radiologist role) remain; they are data or generic enough for any diagnostic clinic.
- **Upgrade note:** after upgrading, the existing clinic shows "My Clinic" until an admin signs out and back in (to receive `ManageClinicSettings`) and enters the real name in Clinic Settings.

---

## 26. Client polish release 1.1.3 (2026-11-02, after the first real-PC tests)

- **Connection:** the "Clinic Server Address" box reduces anything pasted to `https://host:port/` (`Helpers/ServerAddress`) and repairs an already-saved bad address; the dialog sizes to its content (the Trust / Test / Save buttons were clipped while a certificate was being confirmed).
- **Updates:** besides the once-a-day start-up check there is a manual **Check for updates** (`UpdateService.CheckAsync`, `ManualUpdateCheck`) in the sidebar; the installed version is shown at the bottom of the sidebar.
- **Sidebar redesign (option A):** the header bar is gone. The sidebar holds the clinic logo/name, a user card (initials, name, role), the icon menu (Material Design paths in `Styles.xaml`, `NavIcon` follows the button's colour), a row of icon-only buttons (calendar, language, change password, manual, update check) with tooltips, Sign Out and the version. Mirrors correctly in Dari.
- **Dashboard:** icon cards (today, clickable work queues, money), payment-method bar, exams-by-type data bars, status colour bar, empty state, more columns on wide windows; plus an **administrator backup reminder card** (last backup date, "N days ago", green ≤ 1 day / amber ≤ 7 / red beyond or none, "Back up now" and "Open Backup & Restore").
- **App icon:** built from `Icon\clinic_symbol_icon_2.png` into `NasimXray.Client\Assets\AppIcon.ico` (10 BMP-format sizes with real alpha, so it also works on Windows 7) — used for both exes, the taskbar / shortcuts, every window's title bar and both installers.
- **PDF manual:** `NasimXray.Client\Manual\DiagnosticClinicManager_Manual_EN.pdf` (20 pages, English) ships with the client (Manual folder, opened from the sidebar book icon) and with the server installer (`docs`). It is generated: `tools\ManualScreens` renders the screenshots from the real windows with sample data, `tools\ManualBuilder` (QuestPDF) builds the PDF — re-run both after UI or procedure changes (`-p:SkipManualCopy=true` avoids copying the PDF when a viewer has it open). A Dari manual is not done.
- Small fixes: the Backup screen no longer labels a local time as "UTC".

---

## 27. Receipt printing and the report editor (built 2026-11-25..30 — UNCOMMITTED, UNRELEASED)

### 27.1 Thermal receipt printing (client only, per PC)
- **Settings** (`Services/Receipt/ReceiptPrintSettings`, stored per PC in `client_settings.json`): printer, paper width 58/80 mm, font size, line spacing, margin 0–2 mm, header/footer alignment, copies, auto-cut, show logo, footer message. Screen: `Views/ReceiptSettingsView` (sidebar, visible with `ViewBilling`) with a live preview and **Test print**.
- **Layout:** `ReceiptBuilder` builds WPF blocks (clinic name/logo, receipt no./date/time, patient, exam lines, totals, highlighted grand total, payment method/amount paid, footer); monochrome; RTL-aware (WPF mirrors Left/Right in RTL paragraphs, so alignment is swapped). `ReceiptPrinter` measures the blocks to the **exact paper length** (no A4/PDF), uses a `System.Printing` custom `PageMediaSize` (validated against the driver, driver-size fallback), splits long receipts between whole blocks, and sends a raw ESC/POS cut (`GS V 66 0`) as a separate RAW job through winspool. Callers: check-in and invoice detail (`ReceiptPrintService`). The old A5 receipt PDF methods were removed from `PdfService`.

### 27.2 Report editor (replaces the field-based report text)
- **Storage:** a report is now a sanitised **FlowDocument XAML** (`Report.ContentXaml`) plus `LayoutJson` (orientation/margins). The letterhead and patient block are **generated, not stored**. Amendments keep `PreviousContentXaml`. `NasimXray.Shared/Reports/ReportDocumentGuard` is a whitelist (server: strict `IsSafe`, rejects anything else with 400; client: lenient `Scrub`). Draft / Finalized / Amend, `RowVersion` concurrency and audit are unchanged; **auto-save every 30 s** (flagged `AutoSave`, no audit entry). Measurements/side panel and history stay.
- **Editor** (`Reporting/ReportEditorControl*`, window `Views/ReportEditWindow`): `RichTextBox` on a white A4 sheet (continuous scroll, dashed page-break guides, zoom); fonts, size, B/I/U/S, colour, highlight, alignment, lists, spacing, undo/redo, clipboard, find/replace, margins, orientation; tables via `TableOps` (insert, add/delete rows & columns, merge/split, shading, borders; star widths so tables fit the page); page break; Dari/RTL.
- **Templates:** built-ins (`ReportTemplates`: radiology, xray, ultrasound, echo, blank — English and Dari) with tokens `[[ExamType]] [[ExamDate]] [[PatientName]] [[Referring]] [[Radiologist]]` filled on insert and reversed on save. Own templates (`ReportTemplate` table, `ReportTemplatesController`, private or shared). **Built-ins are customizable by any radiologist (user decision, 2026-11-25):** an override is a shared `ReportTemplate` row with a `BuiltInKey` (unique filtered index → one per built-in) — `PUT built-in/{key}`, `DELETE built-in/{key}` (restore original), `PUT built-in/{key}/hidden`. Menu shows ★ for customized ones; "Customize built-in templates…" dialog. A customized template is one text for both languages.
- **Printing:** `ReportPaginator` (running header, "Page X of Y" footer), preview window (XPS `DocumentViewer`), print, **PDF export = page images via QuestPDF** (text not selectable), black-and-white option (default on).
- **Pre-printed paper mode:** `ReportPaperSettings` (per PC): *System template* vs *Pre-printed letterhead*; top/bottom/left/right margins (defaults 58/65/15/15 mm, estimated from the clinic's real letterhead), optional letterhead picture shown on screen/preview/PDF only — **never printed**; portrait forced; Paper setup dialog with a test print.

### 27.3 Verification (harness, not by clicking through the live app)
Receipt layout 58/80 mm EN/Dari and printer-ticket plumbing (no thermal printer available); 60-run table-operation fuzz; XAML save/reload with tables, merged cells, RTL; the guard refusing 10 hostile samples; pagination/header/footer; PDF export; find/replace; pre-printed rendering on the real letterhead image; server override logic (18 checks on a throw-away PostgreSQL cluster); token round trip.
**Not verified:** a real thermal printer (paper width, cut), the live editor against the running server (admin password unknown), printing on the real pre-printed paper (margins are estimates), Dari wording (needs a native speaker), the PDF manual (not yet updated).

### 27.4 Known limits
Editing is a continuous sheet (not paged) with approximate guides; PDF text is not selectable; row height only via cell padding; no drag-resize of columns; no vertical cell alignment; a manual page break shows only in preview/print; picture resizing/rotation/flip is not undoable (see 27.6); after an Undo/Redo that touches a picture Ctrl+Y is not available (27.7); wrapping is unavailable inside table cells; crop is permanent and not undoable (27.8); arrow keys move a selected picture structurally, not pixel-free (27.9); max 30 pictures per report.

### 27.5 Pictures in reports (added 2026-11-26 — UNCOMMITTED, UNRELEASED)
- **Why:** user pasted/inserted a picture and nothing happened; pictures are now supported (insert button, paste, drag-drop of image files).
- **Storage:** WPF's `XamlWriter` writes an unreadable `<Image.Source><BitmapImage/>`, so the bytes travel in `Image.Tag` as `data:image/png|jpeg;base64,…`. `ReportDocumentIO.Serialize` strips `Image.Source`; `TryLoad` → `ReportPictures.Rehydrate` rebuilds Source from Tag (also after copy/paste inside the editor).
- **Guard (`ReportDocumentGuard`):** element `Image` allowed; attributes `Height`, `Stretch`, `Tag` (Tag only on `Image` and only if `IsPictureData`: data-URI prefix, base64 charset/padding, ≤2,000,000 chars, PNG/JPEG magic bytes); `Image.Source`/`Source` refused; max 30 pictures; `MaxLength` 2 MB → 10 MB. Client `Scrub` drops pictures without a valid Tag and extras beyond 30.
- **Preparation (`Reporting/ReportPictures.cs`):** decode, EXIF orientation, flatten on white, shrink to ≤1600×2400 px, PNG (small non-photos ≤900 KB) else JPEG (quality 88→60, scale ×0.8, ≤7 attempts); errors `Rte.PictureUnreadable` / `Rte.PictureTooLarge`. Default width = min(px·96/150, 60 % of available), clamped to the text column (or column share inside a table).
- **Editor (`ReportEditorControl.Pictures.cs`):** Insert-tab "Pictures" group (Picture…, −/+, 25/50/75/100 %, Remove) and a Home-tab button; click selects a picture; `OnPasting` pastes image-only clipboards as pictures (files, "PNG", bitmap), otherwise normal paste + rehydrate, other embedded objects are removed with a message.
- **Drag-resize (`Reporting/PictureResizeAdorner.cs`):** frame + 4 corner handles on the selected picture (hidden when read-only/no picture selected); proportions kept, clamp [24, text width]; zoom/RTL aware; the `AdornerDecorator` sits inside the sheet border so handles zoom/scroll with the page. Resizing raises ContentChanged but is **not undoable**.
- **Print/PDF alignment fix:** a free-standing FlowDocument justifies unaligned paragraphs (the editor shows Left), so `ReportPaginator` sets `body.TextAlignment = Left`.
- **Verified by harness (~55 checks):** prepare/shrink/encode, hostile Tag/Source/mime/size/count refused, XAML round trip identical, editor insert/paste via real clipboard/copy-paste/remove/clamp/read-only, drag-resize math and handle lifecycle, pagination and PDF with pictures. **NOT verified:** a real mouse drag in the live window, saving/reopening a picture report through the running server, pictures in table cells at scale, Dari wording, real printer.
- **Shipping implication:** the server guard changed too, so the next release needs BOTH client and server version bumps (plus the two 2026-11-25 migrations).

### 27.6 Picture format options (added 2026-11-30 — UNCOMMITTED, UNRELEASED)
User confirmed pictures work and asked for positioning + other options. Decision (one question asked): **own line + alignment + spacing now, text wrapping (floating Floater/Figure) later as a separate step** — wrapping needs a different WPF element, with less reliable editing/selection/resize handles and a bigger guard change.
- **UI:** Insert tab → new "Picture format" group (`PictureFormatPanel`, enabled only while a picture is selected and the editor is not read-only): align left/centre/right (the ordinary `AlignLeft/Center/Right_Click` handlers, which already act on the picture's paragraph and handle RTL mirroring), **Own line**, **Caption**, rotate ↺/↻, flip ⇆, **Reset size**. New `Rte.*` strings (en + Dari, Dari unreviewed).
- **Own line** (`MakeOwnLine`/`HasContentNextTo` in `ReportEditorControl.Pictures.cs`): `InsertParagraphBreak()` before/after the picture when there is text next to it; idempotent. Undoable.
- **Caption:** own line first, then a new italic paragraph (0.9× size, same alignment/direction as the picture's paragraph, margin 0,2,0,8) inserted after it and its text selected; picture paragraph gets `KeepWithNext`. Undoable.
- **Rotate/flip** (`ReportPictures.Transform` + `Apply`): decodes the stored bytes, applies `TransformedBitmap`, re-encodes in the same format (PNG lossless, JPEG q90, cap 1.4 MB), then updates the **same `Image` element in place** (Source/Tag/Width; a quarter turn sets the width to the old displayed height, clamped to the column). Raises ContentChanged. **Not undoable** (like resize) — turn it back with the opposite button.
- **Reset size:** width = max(40, pixelWidth·96/150), clamped to the column.
- **Undo gotcha found (repaired later — see 27.7):** deleting a picture and pressing Ctrl+Z restores an empty `InlineUIContainer` with a `Grid` placeholder (WPF recreates the container through XAML and cannot restore the embedded element). Replacing a container's `Child`/the container itself is therefore NOT undo-safe — that is why rotate/flip edit the Image in place. Tried and abandoned: remembering the picture in `container.Tag` and repairing after Undo (the big Tag breaks copy/paste, toggling `IsUndoEnabled` wipes both stacks, `DeclareChangeBlock(bool)` is not public in net6). **Mitigation shipped:** `ReportDocumentIO.Serialize` now drops placeholder `InlineUIContainer`s (and unwraps ones holding a picture) so a blank spot can never make the server's strict guard refuse a save. Known limit: the picture itself is not recovered by Undo.
- **Verified by harness (~65 checks, ALL PASSED twice):** own line (before/after text split, idempotent, undo/redo keeps the picture), alignment, caption (+ guard), rotate right/left (pixel swap, same element, handles, guard), flip pixels mirrored, JPEG stays JPEG, non-report image refused, reset size, final text reopens, undo-after-delete save still passes the guard, panel disabled when read-only, Insert-tab rendering. The copy/paste-inside-editor check is occasionally flaky (real clipboard contention on the dev PC) — rerun. **NOT verified:** real mouse clicks on the new buttons, Dari wording, RTL pictures, captions inside table cells, real printing.
- **Still not built (offered):** border, brightness/invert (text wrapping: 27.7, crop: 27.8).


### 27.7 Text wrapping around pictures (added 2026-11-30 — UNCOMMITTED, UNRELEASED)
User asked how to add wrapping, then "go ahead and build the Floater version". Built exactly as proposed.
- **Model:** a wrapped picture is `Paragraph > Floater(HorizontalAlignment, Width, Margin) > Paragraph > InlineUIContainer > Image`. WPF's `XamlWriter` serialises it cleanly (`<Floater HorizontalAlignment="Left" Width=".." Margin="..">`). Floater width = picture width + 12 (`ReportPictures.SyncFloaterWidth`, called from `PictureResized`, ClampWidths, side change); a wrapped picture is limited to **60 % of the column** (`WrapMaxShare`) so the text keeps ≥ 40 %.
- **Guard (`ReportDocumentGuard`, server + client — next release must bump BOTH):** element `Floater` allowed; attribute `HorizontalAlignment` only on a Floater and only `Left|Right|Center|Stretch` (IsSafe refuses otherwise; Scrub drops the attribute). `Figure` still refused. Tests: Floater OK, HorizontalAlignment on a Run/markup extension/odd word/Tag on Floater refused, Scrub keeps Floater minus bad alignment.
- **UI (Insert tab, group "Picture position"):** align L/C/R, **wrap left / wrap right / in line** (icon buttons `RbWrapLeft/Right/Inline`), Own line, Caption; "Adjust" is now its own group (rotate, flip, reset size). Code: `PictureWrap_Click`, `WrapPicture`, `UnwrapPicture` in `ReportEditorControl.Pictures.cs`. A picture alone in its paragraph is anchored to the start of the NEXT paragraph (an empty one is added if none) and its paragraph removed; a caption (KeepWithNext + italic next paragraph) moves into the Floater; unwrap puts the picture inline where the Floater was and moves other floater blocks (caption) below the host paragraph. Own line on a wrapped picture unwraps first. Remove deletes the whole Floater (picture + caption). Switching L↔R only changes properties. **Not available inside table cells** (message `Rte.WrapNotInTable`).
- **RTL:** a Floater's HorizontalAlignment is flow-relative (mirrored in right-to-left paragraphs), so `SetSide` stores the mirrored word and must run AFTER the Floater is in the document (needs its FlowDirection). Verified: "wrap left" lands on the physical left in a Dari paragraph.
- **Serialize** (`ReportDocumentIO`) now also drops a Floater that contains no picture and no text (picture deleted by hand).
- **Undo/redo of pictures — now repaired (supersedes the "known limit" in 27.6):** every picture container gets a short key in `InlineUIContainer.Tag` (`pic:<guid>`, assigned inside the editor's own edit, or at load via `Rehydrate(assignKeys:true)` on a not-yet-shown document) and a per-FlowDocument `ConditionalWeakTable` remembers key → (data URI, width) (`ReportPictures.Remember/Repair/FindContainers`). After Undo/Redo, `TrackPictureUndo` (called from `Editor_TextChanged` with `e.UndoAction`) repairs placeholders synchronously. **Repair is itself an undo step and clears the redo stack**, so `_repairOnTop` makes an Undo that pops the repair auto-undo one more step (deferred with `Dispatcher.BeginInvoke(Send)`), keeping "one Ctrl+Z = one real step". Consequences: after undoing a wrap/delete/insert, **Ctrl+Y is not available**; a wasted Ctrl+Z is possible in rare orders (undo → more typing → undo back). Verified: undo of delete, wrap, own-line, and redo of insert all give a real picture; undo-twice reaches the earlier step; guard passes throughout. Container wrapper tags never reach storage (Serialize unwraps containers).
- **Verified by harness (131 checks, ALL PASSED; table-editor fuzz 60 runs and XAML hostile tests still fine):** guard samples, wrap left/right/in-line, text starts right of the picture, round trip + identical second save, 100 % clamp to 60 %, drag-resize of a wrapped picture, caption in Floater, caption travelling on wrap, own line unwraps, undo/redo cases above, Remove, ghost Floater dropped, RTL, pagination/PDF (screenshots of print pages show text wrapped around the picture, also RTL), editor screenshot with handles. **NOT verified:** real mouse use, typing inside a Floater, copy/paste of a wrapped picture between reports, very long captions, page breaks through a tall Floater, Dari wording, real printer. One check (copy/paste inside editor) is occasionally flaky from real-clipboard contention — rerun.
- **Gotchas:** removing/replacing a container is lossy on Undo (see above); `TextBoxBase.IsUndoEnabled` toggling wipes both stacks and `DeclareChangeBlock(bool)` is not public in net6, so repairing without an undo step is impossible; a big Tag on the container breaks copy/paste (hence the short key). The API process must be rebuilt/restarted whenever `NasimXray.Shared` changes, otherwise the running server refuses the new elements.
- **Still not built (offered):** border, brightness/invert (crop was built, see 27.8).


### 27.8 Cropping pictures (added 2026-11-30 — UNCOMMITTED, UNRELEASED)
User confirmed wrapping works and asked for crop. Decision (my discretion, told to the user): **destructive crop, done in place like rotate/flip** — the pixels outside the frame are removed from the report. A non-destructive crop would need the original kept in every report (much larger reports, guard/XAML changes) and cannot be undone through WPF's undo anyway (see 27.6/27.7).
- **UI (Insert tab → "Adjust" group):** **Crop** button; while cropping it is replaced by **Apply crop** (Enter) and **Cancel** (Esc); rotate/flip/reset (`AdjustToolsPanel`), size and position panels are disabled during the crop. Strings `Rte.PictureCrop*` (en + Dari, Dari unreviewed).
- **`Reporting/PictureCropAdorner.cs`:** adorner on the selected `Image`; frame kept in the picture's own DIP units; starts 8 % inset; dims outside, white+dashed accent frame, rule-of-thirds guides, 8 square handles; drag a corner/edge (grab zone 9 DIP) or inside (move); clamps to the picture, minimum side 16; uses `e.GetPosition(this)` (image space — zoom/RTL safe); a transparent full-size rectangle makes every click reach the adorner (`e.Handled` so the text editor never sees it). Test hooks `BeginDrag/DragTo/EndDrag` (internal).
- **`Reporting/ReportEditorControl.Crop.cs`:** `PictureCrop_Click` (needs ≥ 40×40 DIP and a BitmapSource; hides the resize handles), `ApplyCrop` (frame DIP → source pixels via ActualWidth/Height, `ReportPictures.Crop`, then `ReportPictures.Apply` with width = frame width clamped to the column; `PictureResized()` syncs the Floater/memo/ContentChanged), `CancelCrop`, `EndCrop`. `UpdatePictureTools` ends cropping when another picture is selected or the editor becomes read-only; `Editor_PreviewKeyDown` handles Enter/Esc and swallows other keys while cropping (so nothing types over the selected picture).
- **`ReportPictures.Crop(Image, Int32Rect)`:** `CroppedBitmap` of the decoded Tag bytes, same format (PNG lossless, JPEG q90, 1.4 MB cap); null for an area outside the picture or a non-report image.
- **Crop is not undoable** (like resize/rotate/flip) but Ctrl+Z/Ctrl+Y afterwards never leave an empty placeholder (the §27.7 repair covers it).
- **Verified by harness (154 checks in total, ALL PASSED):** frame appears and tools disable; dragging edges/corner moves the frame; clamps (left edge, minimum, move limited to picture); apply gives the exact pixel size, first pixel = the frame's top-left pixel, same Image element, frame width kept, handles/buttons restored, ContentChanged, guard OK, PNG stays PNG; Cancel leaves tag/pixels untouched; Esc via the key handler cancels and is swallowed; selecting another picture / read-only ends cropping; cropping a wrapped picture keeps `Floater.Width = picture + 12`; JPEG stays JPEG; bad areas refused; undo/redo afterwards leaves no placeholder; screenshot of the frame looks right. **NOT verified:** real mouse dragging, very small/very large pictures, Dari wording, Enter key via a real keyboard.
- **Harness note:** the "copy + paste inside editor" check can fail intermittently from real-clipboard contention on the dev PC (aborts the run with an index error) — just rerun.
- **Still not built (offered):** border, brightness/invert; optionally an undoable/non-destructive crop (would need originals stored in the report).


### 27.9 Moving a selected picture with the arrow keys (added 2026-11-30 — UNCOMMITTED, UNRELEASED)
User: "I'm unable to move the pictures left/right/up/down using the arrow key, add this". The document has no free-floating pictures (text flows), so "move" is defined structurally (my interpretation, told to the user; steps can be changed on request). Code: `Reporting/ReportEditorControl.PictureMove.cs`; hooked at the top of `Editor_PreviewKeyDown` (after the crop-mode handling and the read-only check) via `HandlePictureArrow`; only when a picture is selected, no modifier key is down, and the editor is not cropping/read-only. Click into the text to get the normal cursor keys back.
- **Wrapped picture (in a Floater):** Left/Right = side (`SetSide`); Up/Down = Floater anchored at the start of the previous/next paragraph (side re-applied there; a host paragraph that only held it is removed).
- **Picture alone on its line:** Left/Right = 10 DIP via paragraph **Margin** (physical sides; works for Left/Centre/Right alignment — centred uses 2×step per step; clamped so the picture stays in the column); Up/Down = the paragraph (plus an italic KeepWithNext caption) swaps with the block above/below (stops at the first/last block).
- **Picture inside a line of text:** Left/Right = the neighbouring character hops over the picture (`PositionAfterOneCharacter`, `OnlyTextBetween`; formatting of the hopped character follows the surrounding run); Up/Down = picture moves to the start of the nearest paragraph above/below.
- **Gotchas learned:** a Paragraph's default `Margin` can be `Auto` (NaN parts) and a margin with NaN parts is ignored — write plain numbers; a paragraph's Left/Right Margin are PHYSICAL sides even in a right-to-left paragraph (unlike TextAlignment and Floater alignment, which are flow-relative); `Block.SiblingBlocks` of a removed block is no longer its old collection → use the parent's own `Blocks` (`BlocksOf`); `container.ElementEnd.GetNextInsertionPosition` often lands on an equivalent position with nothing in between (step again until text lies between); the harness project copies the client DLL at ITS build time — rebuild the harness after every client build or it silently tests the old code.
- **Undo:** each move is one `Edit()` step; Undo/Redo keep the picture (the §27.7 repair covers moved containers). Sideways nudges change paragraph margins (a property edit).
- Tooltip `Rte.PictureHint` now mentions the arrow keys (Dari unreviewed).
- **Verified by harness (187 checks in the picture test, ALL PASSED; table fuzz 60 runs and XAML hostile tests still fine):** alone: Down/Up swap, far Up/Down stop at the ends, caption stays under the picture, sideways ±10 px with edge clamps (left, centred, right aligned, RTL physical), column limit; in text: "ab[P]cd" → "abc[P]d" → back → start-of-paragraph stop, Up/Down to neighbouring paragraphs; wrapped: sides, Up/Down anchors; guard + reopen OK; Ctrl+Z leaves no placeholder; the key handler takes the key only with a selected picture. **NOT verified:** a real keyboard (key repeat while holding an arrow), moves across tables/lists, very long documents, Dari wording.
- **Possible follow-ups (not requested):** Ctrl+arrow for 1 px fine moves, Shift+arrow for larger steps, border, brightness/invert, undoable crop.

---

## 28. Voiding invoices and refunds (built 2026-12-01 — UNCOMMITTED, UNRELEASED)
Trigger: "how to cancel an exam that has been invoiced?" — an invoiced exam could not be cancelled (server refuses: "already on an invoice") and there was no way to undo an invoice or a payment. The user chose: **voiding allowed on paid invoices with a recorded refund, and on unpaid ones**, "think before making any changes, then build".
- **Design decisions (made before coding):** (1) a void keeps the invoice as a **Voided** record (receipt numbers never disappear) — nothing is deleted; (2) a refund is a **negative `Payment`** (`IsRefund`), so every existing sum of payments (Collected, per-method, per-user, per-day) automatically nets refunds on the day the money went out; (3) exams **leave** the invoice (`InvoiceId = null`) so they are "not invoiced" again, and what the invoice contained is saved as JSON (`Invoice.VoidedLinesJson`, a list of `InvoiceLineDto`) so the voided invoice can still be shown; (4) optional **CancelExams** cancels only Pending / In-progress exams (completed/reported ones stay and are just released); (5) full refund only — no partial refunds; (6) a new permission **`VoidInvoice`** (Admin has it through "all permissions"; receptionist does not; custom roles tick it in the role editor, which lists enum names automatically).
- **Data model (migration `AddInvoiceVoid`, additive):** `Invoices.VoidedAt/VoidedById (FK Users, SetNull)/VoidReason(250)/VoidedLinesJson(text)`, `Payments.IsRefund (bool, default false)`; `InvoiceStatus.Voided` appended (value 3, stored as int — no column change); `Permission.VoidInvoice` appended.
- **API:** `POST /api/invoices/{id}/void` (`[Authorize(VoidInvoice)]`), body `InvoiceVoidRequest { Reason (required, ≤250), RowVersion, RefundMethod? (null = refund each payment method as received, otherwise one refund of the full net paid in that method), CancelExams }`. One DB transaction: refund rows → saved lines → release/cancel exams → status Voided; `DbUpdateConcurrencyException` → 409; already voided / no reason → 400; audit entries `InvoiceVoided` (reason, refunded total, counts), `PaymentRefunded` (per refund), `ExamOrderStatusChanged` (per cancelled exam). `RecordPayment` refuses a voided invoice. `InvoiceDto` gained `IsVoided` (computed), `VoidedAt/VoidedByName/VoidReason/Refunded`; `PaymentDto.IsRefund`; for a voided invoice `Lines` come from the saved JSON, `AmountPaid` is net (0), `Balance` 0, `Total` the original. The cancel-exam error now says: "Void the invoice first (Invoices → open it → Void invoice)".
- **Reports:** dashboard `Invoiced` and `Outstanding` exclude voided invoices; `Collected`/`Cash`/`Card`/`Other` are net of refunds (a method can be net negative on a day — the dashboard mix bar clamps at 0 and the legend lists only positives); new `Refunded` on `MoneyTodayDto` and `MoneySummaryDto` (cards "Refunded today"/"Refunded" shown only when > 0); `CashByUser.Payments` counts received payments, not refunds; invoice list footer sums skip voided invoices; Excel export keeps voided rows but leaves them out of the totals row (payments sheet shows refunds as negative amounts).
- **Client:** `InvoiceDetailWindow` — **Void invoice** button (red outline, only with `VoidInvoice`, hidden once voided), red banner on a voided invoice (when / who / reason / refunded), refund rows in red with the label "Refund", Record Payment / Print Receipt / "fully paid" hidden for a voided invoice; new `VoidInvoiceDialog` (reason, refund method combo "same way it was paid"/Cash/Card/Other shown only if money was paid, checkbox "Also cancel the exams on this invoice" with a note); Invoices screen status filter has "Voided"; `InvoiceStatus.Voided` badge neutral; strings `VoidInvoice.*`, `InvoiceDetail.Void*`, `InvoiceStatus.Voided`, `Dash.Refunded`, `Stats.Refunded` (en + Dari, Dari unreviewed).
- **Verified on a throw-away PostgreSQL cluster (port 5433, second API instance on 5099 using `DCM_SERVER_SETTINGS`; both deleted afterwards), 36/37 checks — the 1 miss was a wrong expectation in my script (3 payments, not 2):** unpaid void + cancel exams, stale RowVersion 409, no reason 400, re-void 400, payment on voided 400, paid void with cash+card → two refunds, partly paid with a chosen refund method, completed exam kept under CancelExams, free (0 total) invoice voided and its discount kept after release, released exams re-invoiced, list filter/footer, dashboard/statistics numbers (collected 0, refunded 3200, cash −700, card +700 in the scenario), audit entries, receptionist → 403. UI screens (voided invoice, paid invoice with the Void button, void dialog) rendered in English and Dari through a harness (`VoidUiTest`).
- **NOT verified:** clicking the dialog with a real mouse, Dari wording/bidi (the amount in "Refund {0} to the patient" sits oddly in RTL), a real printed/exported report with refunds, concurrent voiding by two users beyond the RowVersion check, backup/restore of a database with voided invoices.
- **Known limits / not built:** no partial refunds or credit notes, no refund slip/receipt, voided invoices cannot be un-voided (re-invoice the released exams instead), receipts for voided invoices are hidden, a per-method net negative (e.g. card paid, cash refunded) shows as negative cash by design.
- **Release implications:** client AND server bump (server code, Shared DTOs/enums, **3 migrations now pending** since 1.1.2: `AddReportEditor`, `AddBuiltInTemplateOverrides`, `AddInvoiceVoid`); manual should gain "Voiding an invoice".

---

## 29. Release 1.2.0 — prepared and PUBLISHED 2026-12-01
After the user tested the new features ("I tested it, now prepare the release") and a local commit (`c79b8fd`), the release was prepared; the user then said "yes, publish release 1.2.0" and it was published the same day (see "Published" below).
- **Versions:** client **1.2.0** and server **1.2.0** (minor bump: new features + schema). Set in both csproj files (`Version`/`AssemblyVersion`/`FileVersion`), `NasimXray.Client\installer.iss`, `deploy\server.iss`.
- **Manual:** `tools\ManualScreens` now also renders `08_report_editor.png` (Insert tab, picture with wrapped text, sample patient header, made-up grey "radiograph"), `09_receipt_settings.png`, `10_void_invoice.png`; `tools\ManualBuilder` gained 6.4 Writing a report, 6.5 Pictures, 6.6 Pre-printed letterhead paper, 6.7 Receipts on a thermal printer, 6.8 Correcting an invoice: void it (old 6.4 "Good to know" is now 6.9), a "Receipt Printing" row in the sidebar table, cross-references, and 8.3 "What is new in version 1.2.0"; 26 pages (was 20), English only. Regenerate with: `dotnet run --project tools\ManualScreens -p:SkipManualCopy=true -- tools\ManualBuilder\images` then `dotnet run --project tools\ManualBuilder -- NasimXray.Client\Manual\DiagnosticClinicManager_Manual_EN.pdf 1.2.0 tools\ManualBuilder\images <previewdir> 1.2.0` (stop the running client first; ManualScreens must run from its own bin folder).
- **Builds:** `dotnet publish -c Release -r win-x64 --self-contained` for `NasimXray.Client` → `NasimXray.Client\publish\NasimXray.Client-x64` (537 files, 186 MB, manual included) and `NasimXray.Api` → `NasimXray.Api\publish\server-x64` (364 files, 108 MB); Inno Setup (`%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe`): `DiagnosticClinicManager_Setup_v1.2.0.exe` (57 MB) and `DiagnosticClinicManager_Server_Setup_v1.2.0.exe` (36.5 MB). SHA-256 and the publishing recipe are in `deploy\RELEASE_NOTES_1.2.0.md`. Installers are git-ignored (`installer_output/`). The published client was started once as a smoke test (runs; nothing else of the installers was run on this PC).
- **Upgrade notes:** update the **server first** (the setup takes a safety backup, the three migrations `AddReportEditor`, `AddBuiltInTemplateOverrides`, `AddInvoiceVoid` apply at start), then the clients (the new client needs server 1.2.0). The new `VoidInvoice` permission is on Admin automatically; custom roles must tick it. Receipt printer and pre-printed paper settings are per PC.
- **Commit:** `67471ea` "Prepare release 1.2.0" (local, not pushed, not tagged). Tags `client-v1.2.0` / `server-v1.2.0` are created together with the GitHub releases.
- **Was still open at preparation time:** (push, tags, GitHub releases — done, see below). Real-PC checks still open: thermal printer, pre-printed paper margins, reboot auto-start, x86/Win7 client, Dari wording review.
- **Published (2026-12-01):** `git push origin master` (9c4da8b..d10b784); `server-v1.2.0` ("Server 1.2.0", asset `DiagnosticClinicManager_Server_Setup_v1.2.0.exe`, 38,273,300 bytes) then `client-v1.2.0` ("Client 1.2.0", asset `DiagnosticClinicManager_Setup_v1.2.0.exe`, 59,796,123 bytes), both created with `gh release create --target master` first and the installer attached with `gh release upload` second; both non-draft, non-prerelease; GitHub's asset digests equal the local SHA-256 values (706c6df1…cddc client, 401c2e65…5895 server). The client updater (filters releases by the `client-v` prefix and requires an `.exe` asset) will offer 1.2.0 to PCs running 1.1.3 or older. Release notes texts are the "Client 1.2.0" / "Server 1.2.0" sections of `deploy\RELEASE_NOTES_1.2.0.md`.
- **Still to do at the clinic:** install the server 1.2.0 setup on the server PC first, then let each client PC update (or run the client setup); give the VoidInvoice permission to custom roles that need it; configure the receipt printer (and the pre-printed paper settings if used) on each PC that prints.

---

## 30. Client 1.2.1 — lists refresh by themselves (published 2026-12-01)
**Finding (first real two-PC test of 1.2.0, reported by the user):** a new Exam Type added on one PC did not appear on the other PC (client or server PC) until the user clicked another tab and came back; the same in the other direction. **Cause:** every list screen loaded its data once, when the tab was opened (only the dashboard had a 60 s timer and the Exams screen refreshed its queue counts every 30 s). No server change was needed.
- **Design:** `NasimXray.Client\Helpers\LiveRefresh.cs` — `Attach(view, quietRefresh, seconds)` starts a `DispatcherTimer` on Loaded and stops it on Unloaded; a tick runs only if `CanRefreshNow` (screen loaded + visible, its window is the active one, `Mouse.Captured` is null — an open menu / combo drop-down / scroll-bar drag holds the mouse) and no refresh is already running; failures are swallowed (no error dialog). `SetItems(list, items, key, keepView)` leaves the grid untouched when the new items serialize identically (JSON compare), otherwise replaces `ItemsSource` and restores the selected row (by key) and the vertical scroll offset. `RequireActiveWindow` is a test-only switch.
- **Applied to:** Exam Types, Referring Physicians, Users, Custom Roles (10 s), Patients, Exams (15 s, also type chips), Invoices (15 s, incl. totals/pager), Audit Log (20 s), Backup (30 s); each `LoadAsync(bool quiet = false)` passes `keepView: quiet` and suppresses the error dialog when quiet. Dashboard timer 60 s → 30 s (it already ignored errors after the first load). NOT changed: Statistics (user-chosen period), windows opened on top (patient detail, invoice detail, report editor).
- **Verified (harness `LiveTest`, throw-away PG cluster + second API on 5099 + a second HttpClient making the changes):** an exam type added "from another PC" appears within ~13 s; with 41 rows, a selected row and a scrolled grid an unchanged refresh touches nothing and a real change keeps the selection and scroll offset; no refresh while the mouse is captured and it resumes after release; a hidden screen does not refresh (9/9). Only Exam Types was driven end to end; the other screens use the same helper. NOT verified: on the two real PCs, very large pages, many simultaneous clients.
- **Release:** version **1.2.1 for the client only** (server stays 1.2.0 — 1.2.1 client works with 1.2.0 server); manual regenerated (new bullet in 6.9, "8.3 What is new" now lists 1.2.1 and 1.2.0; cover shows client 1.2.1). Commit `31ef100`; installer `DiagnosticClinicManager_Setup_v1.2.1.exe` (57.1 MB, 59,824,244 bytes, sha256 `3ae36207…9118`); GitHub release `client-v1.2.1` (non-draft, asset attached in a second step, digest verified). The server installer 1.2.0 still bundles the 1.2.0 manual copy (not rebuilt). Notes + checksum: `deploy\RELEASE_NOTES_1.2.1.md`.

---

## 31. After 1.2.1: dialog fixes, physician address + printing, paper printing for invoices, logo-aware print design (built 2026-12-01 — UNCOMMITTED, UNRELEASED; planned as client + server 1.3.0)
Findings from the two real PCs plus follow-up requests, all built and rendered but NOT yet printed on real hardware.
- **Small fixes:** Server Settings "Trusted certificate" text wraps (`TextWrapping="Wrap"`); 11 fixed-height dialogs changed from `Height=N` to `SizeToContent="Height"` so buttons are never clipped at other DPI/fonts (convention for new dialogs).
- **Referring physicians:** new `Address` (max 300; model, DTOs, controller trims/blank→null/400 if too long, migration `AddPhysicianAddress`), address box in the edit dialog and an Address column in the list; a **Print** button (list: selected row; dialog: current form values).
- **Printer choice (shared menu):** `Services\PaperPrinter.cs` shows a small menu — *Normal printer (A5)*, *Normal printer (A6)*, *Thermal printer (receipt)*. Paper printing opens the Windows print window with ISOA5/ISOA6 portrait preset (falls back silently if the printer lacks it), lays the content out with **no frame**, scales to the sheet width and shrinks if it would run off the bottom. Thermal uses the existing receipt setup: `ReceiptPrinter.PrintBlocks` (generic), `PrintPhysician`, `ReceiptBuilder.BuildPhysician`, `ReceiptPrintService.PrintPhysician`.
- **Invoices:** `Services\InvoicePrinter.cs` — Print receipt buttons (invoice window, check-in) now open the same menu; the paper versions reuse `ReceiptBuilder.Build(..., colorLogo: true)` laid out at 440 DIP (receipt wording/footer/logo settings still apply). Physician: `PhysicianPrinter.BuildCard`.
- **Design (colours from the logo):** `Services\PrintPalette.cs` — navy `#13297F`, teal `#12A0A8`, soft teal grid `#8FCBCE`, tint `#E3F4F5`. Rule decided with the user: **only the header section is coloured** (logo in colour, clinic names/tagline navy, running-header clinic name navy, rule under the letterhead); all other text is black (titles, field labels, "Measurements", invoice title, physician name/labels, PDF box titles). Teal lines and tinted label backgrounds stay. Applied in `Reporting\ReportHeader.cs` (editor, preview and print), `PdfService`, `PhysicianPrinter`, paper invoice. The thermal roll stays black-and-white (grey logo). No orange (an orange accent bar was tried and removed on request).
- **Logo already contains the name:** new `ClinicProfile.LogoIncludesName` (migration `AddClinicLogoIncludesName`, default false; DTO + update request; tick box in Clinic Settings → Logo, saved with Save; `ClinicInfoService.LogoReplacesName` = logo present AND flag). When on, paper prints (report page header, PDF, A5/A6 invoice, physician card) show the logo larger and do not type the names again (report/PDF: logo left, tagline + contact right). Thermal receipts still print the typed name.
- **Verified:** builds clean; harness renders (A5/A6/thermal physician card, A5/A6 invoice, report header/footer, English + Dari, flag on/off); dev DB migrated and `GET /api/system/clinic` returns `logoIncludesName`; physician Address API tested on a throw-away DB (9/9). **NOT verified:** any real printing (normal or thermal, A5/A6 paper handling, ESC/POS cut), saving the tick box through the UI/PUT, the PDF layout with the logo-only header (compiled, not rendered), Dari wording of the new strings (all machine-written), Dari bidi on printed pages.
- **Heads-up for the clinic:** the logo upload limit is 300 KB; the bilingual logo as PNG is ≈450 KB and must be re-exported smaller (≈800 px wide).
- **Release implications:** 2 new migrations (`AddPhysicianAddress`, `AddClinicLogoIncludesName`) + Shared DTO changes ⇒ client AND server bump (planned 1.3.0), manual needs a note (printer choice, Clinic Settings tick box). Not committed.

---

## 32. Release 1.3.0 — prepared and PUBLISHED 2026-12-01
Everything in §31 as client **1.3.0** + server **1.3.0** (both csproj + `installer.iss` + `deploy\server.iss` bumped). Manual regenerated (27 pages: 4.3 tick box, 4.4 doctor address/print, 6.7 "Choosing the printer", 6.9, 8.3 "Version 1.3.0"). Published builds: client 537 files, server 364 files (file version 1.3.0.0); published client started once as a smoke test (runs). Installers: `DiagnosticClinicManager_Setup_v1.3.0.exe` 59,879,005 bytes sha256 `581CFA29…DB36`; `DiagnosticClinicManager_Server_Setup_v1.3.0.exe` 38,360,711 bytes sha256 `04F1121A…5579`. Notes + recipe: `deploy\RELEASE_NOTES_1.3.0.md`. Commits `75117fa` + `b63bf78`. After "yes, publish release 1.3.0": `git push` (a1b340b..b63bf78), `server-v1.3.0` ("Server 1.3.0", 38,360,711 bytes) then `client-v1.3.0` ("Client 1.3.0", 59,879,005 bytes, latest), both non-draft, installers uploaded as a separate step; GitHub digests equal the local sha256 values. The client updater will offer 1.3.0 to PCs on 1.2.x (the new client needs server 1.3.0 — update the server first).
- **Real-PC verification (user, 2026-12-01): "checked this all good".** 1.3.0 installed server-first; A5 and A6 invoices, the physician card and the thermal option printed on real printers; the bilingual logo (re-exported under 300 KB) uploaded with the "logo already includes the clinic name" tick box and checked on a report, the PDF and an invoice; the dialog buttons are fully visible on the second PC. No findings, so no 1.3.1 patch is planned. Still open: native-speaker Dari review; older real-PC checks (pre-printed paper margins, reboot auto-start, x86/Win7 client). Optional ideas not built: print list of all physicians, remembered default printer, a real A5 invoice layout with an items table, colour on/off for black-and-white printers. The installers themselves were not run (only the published client exe was started). Open before/after publishing: real printing on A5/A6 and thermal, Dari wording review, the user's bilingual logo must be ≤ 300 KB to upload.

---

## 33. A real A5/A6 invoice page (built 2026-12-01 after 1.3.0 — released in 1.3.1, see §35)
Chosen from a mockup ("a real A5 invoice layout with a proper items table"); the user asked to remove "Referred by" and the signature line, and to keep the old centred header when the logo does not include the clinic name.
- **Code:** new `Services\InvoicePage.cs` (`Build(invoice)`, `DesignWidth` 440, min height 560 so the thank-you line sits near the bottom); `InvoicePrinter` is now only the menu (`PaperPrinter.ShowMenu` → `InvoicePage.Build`; thermal still `ReceiptPrintService.PrintReceipt`). `ReceiptBuilder.TimeOf/MethodName` made `internal`; the thermal receipt and its `colorLogo` option are unchanged (the colour-logo path in `ReceiptBuilder.Build` is now unused by the invoice but kept).
- **Layout:** header (see below) + navy rule; "INVOICE" + No.; teal-outlined box (patient name and ID | date, time, "Received by" = the first non-refund payment's user, omitted when there are no payments); items table (# / Exam with the discount reason under it / Exam no. / Price / Disc. / Amount, teal-tint header row, thin teal row rules); payments left, totals right (Subtotal and Discount only when there is a discount, TOTAL between two teal lines, Amount paid, Balance due or PAID IN FULL); teal line + the receipt footer message (or the default thanks). Body text black, header names navy, no page border. Dari mirrors the body (numbers stay left-to-right); the header stays left-to-right.
- **Header:** logo NOT containing the name → logo centred, English name, Dari name, line under the name, contact lines, all centred (names navy); logo containing the name (`ClinicInfoService.LogoReplacesName`) → logo left, tagline + contact lines stacked right.
- **Not built:** a continuation page for long invoices (still shrunk to one page by `PaperPrinter`, floor scale 0.4); no "Referred by", no signature line (removed on request).
- **Verified:** builds; harness renders for A5/A6, English + Dari, with the bilingual logo (flag on) and the symbol logo (flag off). Dari strings on the page ("INVOICE" فاکتور, "Received by" دریافت‌کننده, table headings) are machine-written and unreviewed. **NOT verified:** real printing of the new page, an invoice with many exams, "Received by" drawn with a real payment (the test invoice had none).

---

## 34. Client/server version compatibility check (built 2026-12-01 after 1.3.0 — released in 1.3.1, see §35)
**Problem (user's general question):** the client updates itself from GitHub (offer once a day, user clicks "Update now") but the server is only updated by hand, so a client can get ahead of its server at ANY release. Before this, nothing compared the two: a newer client on an older server ran silently (1.3.0 example: a physician's Address and the "logo includes name" box were accepted but not stored by an old server).
- **Rules (`NasimXray.Shared\Compatibility.cs`):** `RequiredServerVersion` (1.2.0; older server ⇒ `ServerTooOld`, sign-in blocked), `RecommendedServerVersion` (1.3.0; older ⇒ `ServerOlder`, yellow warning, sign-in allowed), `MinClientVersion` (1.2.0; the server's limit ⇒ `ClientTooOld`, sign-in blocked); server unreachable ⇒ `Unknown` (nothing blocked). `Parse` normalises to three parts. Precedence: ServerTooOld, ClientTooOld, ServerOlder, Ok.
- **Server:** `GET /api/system/version` (anonymous) now returns `{ version, minClientVersion }` (`ServerVersionDto`). Old servers send only `version` ⇒ the client skips the client-too-old test.
- **Part 1 (client):** `ApiClient.GetServerVersionAsync`, `Services\CompatibilityService` (`CheckAsync`, `CheckConfiguredAsync`, `Describe`, `Blocks`, `LastServerVersion`). `LoginWindow`: banner (`CompatBanner`; red for blocking, yellow for warning; `Check for updates` button when the client is too old), checked when the window opens, after Server Settings is saved, and again on every Sign In press; the window is now `SizeToContent="Height"`. Strings `Compat.*`, `Update.NeedsServer` (EN + machine-written Dari).
- **Part 2 (client):** `UpdateInfo.RequiresServer` parsed from the GitHub release body (`Requires server: X.Y.Z`, `UpdateService.ParseRequiresServer`); `UpdateAvailableDialog` keeps **Update now** disabled and shows an amber note while the connected server is older than that (fresh check each time the window opens); no requirement or an unreachable server ⇒ allowed.
- **Process:** `deploy\RELEASE_CHECKLIST.md` — bump the three constants at every release; add the `Requires server:` line to the client release notes when needed; keep API/database changes additive. Manual 8.2 has a paragraph on this (regenerate at the next release; add a "What is new" bullet then).
- **Verified (harness `CompatTest`, 26 checks, EN + Dari; dev API serving `{"version":"1.3.0.0","minClientVersion":"1.2.0"}`):** all rule combinations, version/notes parsing, the live server (status Ok), sign-in screen states (block/allow, button visibility, banner clears), update window gated/not gated. **NOT verified:** against a genuinely older server on another PC, the banners with a real mouse, Dari rendering of the new dialog (the harness mirrors RTL windows), the Dari wording.
- **Limits:** only PCs that already have this code are protected, so the first update to it still follows "server first". The 1.3.0 clients cannot be changed. Not built: part 3 (an admin "Update server" button that lets the server download and install its own update) — offered as a later step.

---

## 35. Release 1.3.1 — prepared and PUBLISHED 2026-12-01
Contains §33 (A5/A6 invoice page) and §34 (version compatibility check) as client **1.3.1** + server **1.3.1** (both csproj, both `.iss`; `Compatibility.RecommendedServerVersion` set to 1.3.1, Required 1.2.0, MinClient 1.2.0; no `Requires server:` line because the 1.3.1 client works with a 1.3.0 server). No database change. Manual regenerated (27 pages: 8.2 paragraph on client-ahead-of-server, 8.3 "Version 1.3.1"). Published builds 537 / 364 files (file version 1.3.1.0); published client started once as a smoke test (runs; the published server and the installers were NOT run). Installers: client 59,905,509 bytes sha256 `A5F6D745…273D`; server 38,368,847 bytes sha256 `386497BC…33E9`. Notes + recipe: `deploy\RELEASE_NOTES_1.3.1.md`. Commits `5c142ac` + `2515ed7`. After "yes, publish release 1.3.1": `git push` (b63bf78..2515ed7), `server-v1.3.1` ("Server 1.3.1", 38,368,847 bytes) then `client-v1.3.1` ("Client 1.3.1", 59,905,509 bytes, latest), non-draft, installers uploaded as a separate step; GitHub digests equal the local sha256 values. The updater will offer 1.3.1 to PCs on 1.3.0/1.2.x. Expected at the clinic after the client update and before the server update: a yellow "server is on 1.3.0" note at sign-in (by design).

---

## 36. English user guide (built 2026-12-10 after 1.3.1 — committed; ships with the next client release, and already inside the server 1.3.2 installer's docs folder)
A second PDF for the people who use the program daily (the existing "Installation and Configuration Guide" is for the administrator): `NasimXray.Client\Manual\DiagnosticClinicManager_UserGuide_EN.pdf`, **English only**, 24 pages, version 1.3.1.
- **Content (`tools\ManualBuilder\UserGuide.cs`, class `UserSections`):** 1 Welcome (day of a patient, roles table); 2 Getting started (sign-in, the yellow/red version notes, sidebar and icons, password, 10-minute lock, updates incl. a disabled "Update Now", auto-refreshing lists); 3 Reception (patients, new patient, check-in, new exam/invoice, discounts, cancel exam, referring physicians + A5/A6/thermal print); 4 Invoices, payments and printing (list, record payment, print menu + A5 invoice page, void, end of day); 5 Technicians (Exams register, queues, Start/Complete/Reopen); 6 Radiologists (report editor, templates, pictures, Save Draft/Finalize/Amend/History, print/PDF, pre-printed paper); 7 Dashboard and statistics; 8 Good habits; 9 If something goes wrong (14-row table); 10 Quick reference. Wording was checked against `Strings.en.xaml` and the views/controllers (e.g. exam transitions, `P-00239` / `E-000041` codes, password ≥ 8, lock after 5 wrong passwords).
- **Builder:** `tools\ManualBuilder` has a `--user` flag (`dotnet run --project tools\ManualBuilder -- <out.pdf> 1.3.1 tools\ManualBuilder\images <previewdir> --user`); cover, header, contents and the "how to read" note switch by `userMode`; new helper `Doc.Pictures` (pictures side by side). The admin guide build is unchanged.
- **Screenshots:** `tools\ManualScreens` now also renders `11_patients`, `12_new_patient`, `13_record_payment`, `14_discount`, `15_cancel_exam`, `16_invoice_a5` (real `InvoicePage`), `17_physician_card` (real `PhysicianPrinter` card), `18_login_yellow`, `19_login_red` (via `LoginWindow.ApplyCompatibility`), `20_physicians` — all made-up sample data. Re-run ManualScreens first, then ManualBuilder (stop the client first).
- **Packaging:** `Manual\*.pdf` is already a wildcard Content item, so the next client installer includes the guide automatically. (Wired in §38: the book icon now opens this guide.) The sidebar book icon / `Help.Manual` ("User manual") used to open the ADMIN guide (`ManualService`); pointing it at the user guide is a small code change, not done.
- **Verified:** every page rendered and read (layout gaps fixed on page 4). **NOT verified:** with real staff; the Dari text is not part of this guide (English only by request); not committed.

---

## 37. Security audit and server patch 1.3.2 (2026-12-10 — prepared and PUBLISHED)
**Audit:** `SECURITY_AUDIT_2026-12-10.md` (full register SEC-01…SEC-20, tests, remediation plan) + repeatable scripts in `tools\SecurityTests\` (01 setup of a throw-away PostgreSQL cluster on 5433 + test server on 5099, 02/03 the audit tests, 04 proof of the fixes; README there). Verified secure: no raw SQL/injection, server-side RBAC on every endpoint, BCrypt 12, JWT validation, report-XAML whitelist, installer hardening, no secrets in git, empty 500 bodies in Production.
**Fixed by the user's choice (five findings, server-only, no migration, no client change):**
- SEC-01 sessions: `AuthService.RefreshAsync` refuses inactive/locked users; `RevokeRefreshTokensAsync` on deactivate / admin reset / password change (the changing session survives via the `rtid` claim = its refresh-token id); `UserStatusCache` (15 s, invalidated by the change) + JwtBearer `OnTokenValidated` make a deactivated/locked user's access token fail at once.
- SEC-02 `LoginThrottle` (singleton, in memory, `Security` settings: LoginMaxFailures 5, AddressMaxFailures 30, VerifyMaxFailures 10, WindowMinutes 15, BlockMinutes 15): counters per (user name + source address); wrong passwords no longer set `IsLocked`; throttled sign-in answers **403** with a message (old clients show their "locked" text); verify-password answers 429; Unlock clears the user's blocks. The legacy `IsLocked` flag still blocks until Unlock.
- SEC-03 `System.Text.Json 10.0.16` pinned in `NasimXray.Api.csproj` (CVE-2026-128145 via Serilog.AspNetCore 10.0.0).
- SEC-06 `PasswordPolicy` (≥ 8 chars, ≤ 72 bytes, not blank/one repeated character/user name/common list; change must differ from current) used by create, reset and change; middleware in `Program.cs` refuses everything except `/api/auth/*` and `/api/system/*` while `MustChangePassword` (read through `UserStatusCache`).
- SEC-07 `BackupService.ResolveBackupFile`: plain `*.nxb` name that exists inside the backup folder, one generic "Backup file not found." answer, 1.5 GB cap.
**Not fixed (still open):** SEC-04 runtimes (.NET 8 server / .NET 6 client out of support), SEC-05 ManageUsers = Admin, SEC-08 patient data and SQL in the log, SEC-09 sign-in events not audited, SEC-10 unsigned/unverified updates, SEC-11 timing/message enumeration, SEC-12 server-side validation, and the low items.
**Verified:** `04_tests_security_fixes.ps1` 69 checks / 0 failed on a throw-away server; scripts 02/03 re-run (fixed items flip to PASS, rest unchanged); published server exe smoke-tested (version 1.3.2.0, forced first-password change, weak password refused). **Not verified:** the installer/upgrade on a real server; the WPF screens against the 1.3.2 server.
**Release:** server **1.3.2** only (API csproj + `deploy\server.iss`; client stays 1.3.1; compatibility constants unchanged). Installer `DiagnosticClinicManager_Server_Setup_v1.3.2.exe`, 39,423,689 bytes, sha256 `01BCC779…6762`; notes `deploy\RELEASE_NOTES_1.3.2.md`. The admin guide (28 pages, cover "Client 1.3.1 and Server 1.3.2") and the English user guide were regenerated with the new lock-out/password text; the server installer copies `NasimXray.Client\Manual\*.pdf` into the server's `docs` folder. Commits `1db1843` + `650255b`. After "yes, publish server release 1.3.2": `git push` (2515ed7..650255b), `server-v1.3.2` ("Server 1.3.2", 39,423,689 bytes) created with `--latest=false` (client-v1.3.1 stays "Latest"), non-draft, installer uploaded as a separate step; GitHub digest equals the local sha256.

---

## 38. Second security patch — server 1.3.3 + client 1.3.2 (2026-12-10 — PUBLISHED)
Closes SEC-05, SEC-08, SEC-09, SEC-12 of `SECURITY_AUDIT_2026-12-10.md` and finishes the user-guide wiring (§36). No database change. Update the server first; the new client also works with server 1.3.2 (and older, minus the new messages).
**Server 1.3.3**
- SEC-05 `Services\PermissionGuard.cs` (effective permissions = custom role if set, else built-in role): a user manager may only grant permissions they hold; cannot change / reset / unlock / deactivate a user whose permissions they do not all hold; cannot edit a custom role that holds more than they do or add a permission they lack; cannot deactivate themself; at least one other active, unlocked user (or the target after the change) must still hold `ManageUsers`. User names and role names unique case-insensitively, trimmed; undefined role / unknown custom role id → 400. Refusals are 403 `{message}`.
- SEC-09 `AuthController` writes `SignInFailed` (user id when the name exists, also for unknown names), `SignInBlocked` (once, when `LoginThrottle.LoginFailed` reports that this failure started the block), `SignInSucceeded`, `PasswordChanged`, `PasswordChangeFailed` (details carry the typed name — length-limited via `InputRules.Safe` — and the source address); `UserUpdated` details say what changed.
- SEC-08 Serilog `MinimumLevel.Override` (Microsoft → Warning, Microsoft.Hosting.Lifetime → Information, System → Warning): no EF SQL / search text in the log; only the one-line request summary remains.
- SEC-12 `Services\InputRules.cs` (patient, exam type, money ≥ 0.01 ≤ 99,999,999.99 with ≤ 2 decimals, payment method, user name, log-safe text) used by Patients, CheckIn, Invoices (payment, void refund method), ExamTypes, Users, CustomRoles; `Services\ApiErrors.cs` + `UseExceptionHandler` in `Program.cs` map PostgreSQL SqlStates (23505/23503 → 409, 22001/22021/22P05/22003/22P02/22007/22008 → 400, 40001/40P01 → 409), `DbUpdateConcurrencyException` → 409, `BadHttpRequestException` → its code, cancellation → 499, else empty 500 — always `{message}` JSON (the client cannot read ProblemDetails).
- Also fixed (found by test 03, not in the plan): `RecordPayment` now always writes the invoice row (`Status` marked modified) so the `xmin` check makes two simultaneous payments conflict (409) instead of both passing the balance check (overpayment in ~1 of 6 rounds before).
**Client 1.3.2**
- `Services\ApiErrorText.For(owner, ex)` = generic translated text + the server's `Detail` for BadRequest / Forbidden / Conflict; used by 14 dialogs and `DialogHelper`. New `ApiErrorReason.SignInBlocked`: login 403 **with a `Retry-After` header** (throttle) → "Try again in N minute(s)" (`Api.SignInBlockedMinutes`), 403 without header stays `AccountLocked` (old servers too); `VerifyPasswordAsync` throws it on 429 (lock screen).
- Book icon (`MainWindow.Manual_Click`): opens `DiagnosticClinicManager_UserGuide_EN.pdf`; a user with `ManageUsers` gets a small menu (user guide / installation and administration guide). `ManualService.OpenUserGuide`. Strings `Help.Guides`, `Help.UserGuide`, `Help.AdminGuide`, `Api.SignInBlocked`, `Api.SignInBlockedMinutes` (EN + Dari, Dari machine-written).
- Administrator guide: note "Who may give which rights" in 4.5 and a "Server 1.3.3 and program 1.3.2" entry in 8.3; both PDFs regenerated (29 + 24 pages).
**Compatibility numbers:** Required server 1.2.0 · Recommended server **1.3.3** (was 1.3.1) · MinClient 1.2.0; no `Requires server:` line.
**Tests:** new `tools\SecurityTests\05_tests_patch2.ps1` = 64 checks / 0 failed; `04` 69/69 on a fresh database (it is not repeatable on a used one — user names already exist); `03` no overpayment; `02` escalation + user-name cases flip to PASS (remaining flags = login timing SEC-11 and wrong report URLs already corrected in 03). Published server exe smoke-tested (1.3.3.0, forced first-password change, weak password 400, audit rows). Throw-away PostgreSQL / settings deleted afterwards.
**Release:** installers `DiagnosticClinicManager_Server_Setup_v1.3.3.exe` (39,434,603 B, sha256 `7195ECF7…2001`) and `DiagnosticClinicManager_Setup_v1.3.2.exe` (60,946,558 B, sha256 `25BF300F…1E9B`); notes `deploy\RELEASE_NOTES_1.3.3.md`; local commits `389ffd0` (code + tests) and `f05c1ce` (prepare); **PUBLISHED on the user's "yes, publish" (after they tried the app): pushed 650255b..f05c1ce, `server-v1.3.3` (no `--latest`) then `client-v1.3.2` (`--latest`), non-draft, GitHub digests equal the local sha256.**
**Not verified:** installers / real-server upgrade; the new client messages and the book-icon menu on a real PC (admin vs receptionist); Dari wording. **Still open from the audit:** SEC-04 (.NET 8 / .NET 6 out of support — .NET 8 EOL 10 Nov 2026), SEC-10 (unsigned/unverified update downloads), SEC-11 (login timing/enumeration), low items.

---

*Phases 1–9 were built and live-verified on 2026-09-22; the workflow redesign, pricing/discounts, AFN, paging, reporting/export and the Clinical Teal theme were built and user-tested on 2026-11-01.
What remains is deployment-specific (§24).*
