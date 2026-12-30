<p align="center">
  <img src="docs/brand/cover-en.png" alt="ProteoSM: every request seen, every job owned" width="100%">
</p>

<h1 align="center">ProteoSM</h1>

<p align="center">
  <strong>The service desk your IT team will actually use.</strong><br>
  Requests, assets, changes and SLA in one place, on your own server.
</p>

<p align="center"><strong>English</strong> · <a href="README.tr.md">Türkçe</a></p>

<p align="center">
  <a href="https://github.com/tugayiltus/ProteoSM/actions/workflows/ci.yml"><img src="https://github.com/tugayiltus/ProteoSM/actions/workflows/ci.yml/badge.svg?branch=master" alt="CI"></a>
  <img src="https://img.shields.io/badge/.NET-11-0F766E" alt=".NET 11">
  <img src="https://img.shields.io/badge/React-19-0F766E" alt="React 19">
  <img src="https://img.shields.io/badge/PostgreSQL-17-0F766E" alt="PostgreSQL 17">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-0F766E" alt="MIT license"></a>
</p>

<p align="center">
  <a href="#a-day-with-proteosm">Tour</a> ·
  <a href="#features">Features</a> ·
  <a href="#getting-started">Getting started</a> ·
  <a href="docs/user-guides/README.md">User guide</a> ·
  <a href="#documentation">Documentation</a> ·
  <a href="#support-and-security">Support</a>
</p>

## Why ProteoSM

Requests get lost in chat and email. Large service desk suites fix that, then ask for a training course and a workflow project. ProteoSM keeps the parts a small or medium IT team uses every day and leaves out the rest.

| For employees | For IT staff | For admins |
|---|---|---|
| Report a fault in plain words, follow it, answer by email, rate the result. | One work list: own work, unassigned work, SLA risk and team queues. | Users, teams, catalogs, SLA, email and sign-in in a separate `/admin` area. |

- **Your data stays with you.** One Linux host, Docker Compose, HTTPS and nightly backups.
- **No workflow engine to configure.** The usual steps are already there.
- **One product, no add-ons.** Tickets, assets, licences, changes, problems and reports work together.

The interface is in Turkish; code, API and URLs are in English.

## A day with ProteoSM

### 1. Start with what matters

<img src="docs/brand/screens/workspace-desktop.png" alt="Work list with live outages, SLA risk and team queues" width="880">

Open outages, tickets close to their SLA limit and the team queues are on the first screen.

### 2. Solve it with the full story

<img src="docs/brand/screens/ticket-detail-desktop.png" alt="Ticket detail with SLA status and rating" width="880">

People, SLA status, messages and the rating stay on one page.

### 3. Plan, track and prove

| | |
|---|---|
| <img src="docs/brand/screens/change-calendar-desktop.png" alt="Change calendar" width="430"><br>**Change calendar:** planned windows of approved changes | <img src="docs/brand/screens/asset-detail-desktop.png" alt="Asset detail" width="430"><br>**Inventory:** history, assignment and QR label of each device |
| <img src="docs/brand/screens/reports-incidents-desktop.png" alt="Incident report with filters and response times" width="430"><br>**Reports:** filters, SLA times and Excel export | <img src="docs/brand/screens/tickets-new-incident-desktop.png" alt="Form for a new incident" width="430"><br>**New incident:** a short form for employees |

More screens: the [user guide](docs/user-guides/README.md) (Turkish, also as PDF).

## Features

| Area | What it covers |
|---|---|
| **Support** | Incidents and requests, approvals, SLA with business calendars and escalation, email notifications and replies by email with a review queue, attachments, satisfaction ratings, knowledge base, central search |
| **Change and problem** | Tasks, changes with approval, templates, a closing review and a maintenance calendar; problems with known errors suggested on new incidents; bulk completion of linked incidents; critical outages per service; releases |
| **Assets and services** | IT inventory with assignments and QR labels, device catalog, service catalogue with a light CMDB and impact view, software and licences |
| **Insight** | Reports per area with drill-down, charts and Excel export |
| **Sign-in and integration** | Local accounts and any number of LDAP/Active Directory, Microsoft Entra ID and OpenID Connect providers side by side, managed in the admin panel; signed monitoring webhook that opens incidents |
| **Operations** | One-command deploy with health check, nightly backups with an encrypted off-server copy (S3 or SFTP), tested restore and rollback procedures, audit trail |

## Getting started

**Install on a server.** Prepare a Linux host with Docker, a DNS name and a TLS certificate, fill in `deploy/.env` from `deploy/.env.example`, then run `tools/deploy.sh` and create the first admin with `tools/setup-admin.sh`. Step by step, in Turkish: [`docs/installation-guide.md`](docs/installation-guide.md). Updates, backups, restore and rollback: [`docs/operations.md`](docs/operations.md).

**Run it locally (macOS).**

```bash
brew services start postgresql@17
tools/db-up.sh          # local role, database and connection string
tools/migrate.sh        # apply migrations
tools/setup-admin.sh --email admin@example.com --first-name Ada --last-name Admin
tools/run.sh            # API :5311, Worker, web http://proteosm.localhost:5310
```

`tools/setup-admin.sh` prints a temporary password once. Open `http://proteosm.localhost:5310`, sign in with it and set your own password.

Needs the .NET 11 SDK (`global.json`), Node 26 and PostgreSQL 17 from Homebrew. Pilot data for a realistic demo: `tools/seed-pilot.sh --fresh`.

## Built with

| Layer | Technology | Used for |
|---|---|---|
| API | .NET 11, ASP.NET Core Minimal APIs, FluentValidation | Business rules, sign-in, `/api/v1` |
| Worker | .NET 11 Generic Host, MailKit, ClosedXML | Email in and out, SLA checks, Excel exports, clean-up |
| Database | PostgreSQL 17, EF Core 11 | Data, search indexes, job queues |
| Web | React 19, TypeScript, Vite, TanStack Query | User application and `/admin` |
| Design system | Astryx, Figtree, Lucide icons, Chart.js | Screens, light and dark mode, report charts |
| Deployment | Docker Compose, nginx | One host behind HTTPS, nightly backups |
| Quality (development only) | xUnit, Vitest, Playwright, GitHub Actions | Unit, integration and end-to-end tests on every push |

The backend is a modular monolith. Decisions are recorded as [architecture decision records](docs/adr/README.md).

## Status

Feature-complete for a first pilot; tested with pilot-scale data. Requirements: [`proteosm.md`](proteosm.md). Current state: [`docs/status.md`](docs/status.md).

## Support and security

- **Questions and bugs:** open an [issue](https://github.com/tugayiltus/ProteoSM/issues).
- **Vulnerabilities:** report them privately, never in a public issue; see [`SECURITY.md`](SECURITY.md).

## Documentation

- [`capabilities.md`](capabilities.md) — features and tech stack
- [`SECURITY.md`](SECURITY.md) — security policy
- [`docs/architecture.md`](docs/architecture.md) — C4 context and container diagrams
- [`docs/adr/`](docs/adr/README.md) — architecture decisions
- [`docs/installation-guide.md`](docs/installation-guide.md) — installation guide in Turkish: what to prepare, which files and settings to fill in, first checks
- [`docs/operations.md`](docs/operations.md) — operator manual (install, update, rollback, backup, restore, keys)
- [`docs/release/`](docs/release/acceptance.md) — acceptance evidence, `performance.md`, `restore-drill.md`, `rollback-drill.md`, `directory-contract-test.md`
- [`docs/user-guides/`](docs/user-guides/README.md) — end-user guide (Turkish, `combined.pdf`)
- [`CLAUDE.md`](CLAUDE.md) — agent working notes
- [`proteosm.md`](proteosm.md) — product analysis and roadmap

## License

[MIT](LICENSE) © 2026 Tugay İLTUŞ. Dependencies keep their own licenses.

## Developer reference

Each part opens with a click.

### Architecture

<details>
<summary>Show architecture</summary>

| Layer | Project / folder | Responsibility |
|---|---|---|
| Domain | `backend/src/ProteoSM.Domain` | Entities, business rules, state transitions; no framework dependency |
| Application | `backend/src/ProteoSM.Application` | Use-case handlers, validation, ports, audit recording |
| Infrastructure | `backend/src/ProteoSM.Infrastructure` | EF Core + Npgsql, migrations, ticket number counter, password hashing, local file store (attachments and export files), outbox and export job claiming, email transports (MailKit SMTP, pickup folder), active panel SMTP sender with target policy and password protector (ADR-0045), account-link protector, Excel writer (ClosedXML), LDAP client with failover, OpenID Connect discovery check (ADR-0063) |
| Worker | `backend/src/ProteoSM.Worker` | Generic Host running `OutboxDispatcher`, `EmailSender`, `SlaMonitor`, `ExportRunner` (background Excel exports), `Cleanup`, `LicenceMonitor`, `InboundMailReader` (IMAP, ADR-0056) and `BackupMonitor` (`backup_failed` mail, ADR-0057) jobs on timers, row leases (`FOR UPDATE SKIP LOCKED`), heartbeats in `worker_heartbeats` (ADR-0014); references Application and Infrastructure, never Api |
| API | `backend/src/ProteoSM.Api` | Minimal API endpoints under `/api/v1`, cookie auth, OpenID Connect sign-in with schemes from the database (ADR-0063), antiforgery, ProblemDetails, serves the built SPA from `wwwroot`; CLI commands `setup-admin`, `reset-password`, `migrate` (migrations + post-migration data steps; `--print-latest`) and `seed-pilot` (`backend/src/ProteoSM.Api/Cli/`) |
| Web | `frontend/` | React application with two entry pages (users and `/admin`, ADR-0038) on the Astryx design system (left side navigation, breadcrumbs, light/dark/auto color modes; ADR-0027): tickets, tasks, changes, problems, IT workspace, inventory with QR labels, approvals, knowledge base, services with their impact view, reports and `/admin` (including the device catalog, the service catalogue and the identity providers) |
| Deployment | `Dockerfile`, `deploy/` | Images `proteosm-api`, `proteosm-worker` and `proteosm-backup` (`postgres:17` with `age` and `rclone`, ADR-0057); `deploy/compose.yaml` with `postgres`, one-shot `migrate`, `api`, `worker`, `nginx` (TLS), `backup` and the `restore` profile; `deploy/nginx/`, `deploy/backup/` (ADR-0024, ADR-0025, ADR-0057: nightly encrypted off-server copy to S3 or SFTP) |
| CI | `.github/` | GitHub Actions workflow `ci.yml` (lint, tests, E2E, both image builds on every push and pull request); Dependabot `dependabot.yml` |

Solution: `backend/ProteoSM.slnx`. Device catalog and generated asset tags: ADR-0023, ADR-0029. Login providers: ADR-0063. Tasks and the combined work list: ADR-0031. Change management and change approval: ADR-0031, ADR-0032. Ticket-change links and central search (`GET /api/v1/search`): ADR-0033. Problem management: ADR-0034; known-error suggestion ADR-0052, bulk complete ADR-0053. Critical outages: ADR-0054. Change templates and review: ADR-0055. Inbound mail: ADR-0056. Service catalogue and service-asset links: ADR-0036. Knowledge base: ADR-0019. Reports and exports: ADR-0020 — small exports stream from the API; larger ones become `export_jobs` rows that the Worker's `ExportRunner` builds into the file store and the API serves for download. Notification flow: handlers write `notification_outbox` events in the same transaction as the change; the Worker dispatches them into `email_deliveries` and sends them (ADR-0015, ADR-0016). Browser and API are same-origin; Vite proxies `/api` in development (ADR-0003). In production nginx terminates TLS and proxies to the API, which trusts forwarded headers only from `Http:KnownProxyNetworks` (ADR-0024).

</details>

### Stack

<details>
<summary>Show stack</summary>

- Backend: .NET 11 (SDK pinned in `global.json`, ADR-0035), ASP.NET Core Minimal APIs, EF Core 11 + Npgsql 11, FluentValidation 12; `TreatWarningsAsErrors=true`, `Nullable=enable`.
- Database: PostgreSQL 17 with `pg_trgm` (ADR-0002).
- Directory login: Microsoft Entra ID through ASP.NET Core OpenID Connect, Active Directory through `Novell.Directory.Ldap.NETStandard` (LDAPS or StartTLS, managed code, no native library in the Linux image); generic OpenID Connect providers use the same handler; settings and Data Protection–encrypted secrets per provider in `auth_providers` and its settings tables (ADR-0063).
- Email: MailKit 5.0 SMTP in production, pickup folder of `.eml` files in development and tests; selected by `Email:Mode`. Other keys: `App:PublicBaseUrl` (absolute URL for links in email), `App:TimeZone`, `Email:Smtp:TimeoutSeconds`, `Worker:Jobs:<Job>:*`. See `capabilities.md` (Configuration). The SMTP password comes from user-secrets or the environment only. An admin can instead set, test and activate an SMTP sender (Google or other SMTP) in `/admin/email-sending`; while it is active, `Smtp` mode sends with it and its password is stored with Data Protection (ADR-0045). Replies are read from one shared mailbox over IMAP (MailKit, SSL/TLS or STARTTLS) set in `/admin/inbound-mail` (ADR-0056).
- Frontend: React 19, TypeScript ~6.0 (strict), built on Node 26 LTS (ADR-0035), Vite 8, Astryx 0.7 (`@astryxdesign/core` with the app theme `proteosm` on top of the neutral theme `@astryxdesign/theme-neutral`, underlined links, ADR-0062; pre-built CSS, `AstryxProvider` in `src/shared/ui`; self-hosted Figtree font from `@fontsource/figtree`; Lucide icons through the `Icons` map; light/dark/auto color modes; ADR-0027; UI code follows `frontend/CLAUDE.md`), React Router, TanStack Query 5, react-hook-form + zod 4, i18next, `react-markdown` 10 for article bodies (ADR-0008, ADR-0019), Chart.js 4 through `react-chartjs-2` with Astryx data colors for report charts (ADR-0020, ADR-0022). Shared UI pieces: `src/shared/form` (react-hook-form bound fields), `src/shared/list` (`DataList`, `ListToolbar`, URL filter state), `src/shared/feedback` (dialogs, loading/empty/error states), `src/shared/page`, `src/shared/layout`, `src/shared/navigation`.
- Build chunks (`frontend/vite.config.ts`, Rolldown `codeSplitting`, warning limit 500 KB): `vendor-react`, `vendor-router`, `vendor-tanstack`, `vendor-astryx-theme`, `vendor-astryx-runtime`, `vendor-astryx-forms`, `vendor-astryx-data`, `vendor-astryx-overlays`, `vendor-astryx`, `vendor-icons`, `vendor-forms`, `vendor-i18n`, `vendor-markdown`, `vendor-charts`, `vendor-other`, `app-shared`, `feature-common`, `feature-admin`, `feature-assets`, `feature-kb`, `feature-reports`, `feature-tickets`, `feature-changes`, `feature-problems`, `feature-tasks`, `feature-search`, `feature-services`. The chart component loads lazily, so `vendor-charts` loads only with the first chart; admin pages and the home page are lazy routes.
- Excel export: ClosedXML 0.105 (ADR-0020).
- File store: `Files:RootPath` (API and Worker). Outside Development it is required (startup fails without it) and both hosts must point at the same absolute folder, because the Worker writes export files that the API serves; both log the resolved root at startup. Empty in Development means the user's local application data folder.
- Data Protection: key ring in `DataProtection:KeysPath`, shared by API and Worker; required outside Development (ADR-0024).
- Deployment: Docker Compose, `postgres:17`, `nginx:stable`, images on `mcr.microsoft.com/dotnet/aspnet:11.0` (frontend built on `node:26-bookworm-slim`) running as non-root `app`; settings from `deploy/.env` (template `deploy/.env.example`). Operator manual: `docs/operations.md`.
- Internal CA: a company root in `trusted-ca.pem` in the git-ignored `deploy/trusted-ca/` folder joins the system roots of the API and Worker for outbound TLS (ADR-0059; `deploy/trusted-ca/README.md`).
- CI: GitHub Actions (`.github/workflows/ci.yml`), Dependabot weekly for NuGet, npm, Docker and GitHub Actions (`.github/dependabot.yml`).
- Tests: xUnit v3 on Microsoft.Testing.Platform (`global.json`; run `dotnet test --solution backend/ProteoSM.slnx`), NetArchTest, coverlet.MTP, Vitest + React Testing Library (jsdom 31), Playwright; directory contract tests against OpenLDAP and `mock-oauth2-server` containers (`tools/directory-contract-test.sh`, ADR-0030).

</details>

### Commands

<details>
<summary>Show commands</summary>

| Task | Command |
|---|---|
| Prepare local database | `tools/db-up.sh` |
| Apply migrations | `tools/migrate.sh` |
| Create first admin | `tools/setup-admin.sh --email <email> --first-name <name> --last-name <name>` |
| Issue a temporary password | `tools/reset-password.sh --email <email>` |
| Add a migration | `tools/add-migration.sh <Name>` |
| Run API + Worker + web in this terminal | `tools/run.sh` (API `http://localhost:5311`, web `http://proteosm.localhost:5310`; Worker writes `.eml` files to `tmp/email-pickup`); refuses to start while the launchd dev services run |
| Keep API + Worker + web running in the background (macOS launchd user agents, start at login, restart on exit; logs in `tmp/logs/`) | `tools/dev-service.sh install\|uninstall\|start\|stop\|restart\|status\|logs` |
| Lint (`dotnet format`, ESLint, TypeScript, Astryx doctor, doc paths) | `tools/lint.sh` |
| Tests (+ coverage gates) | `tools/test.sh` |
| E2E (stop `tools/run.sh` or the dev services first; it uses the same ports; also starts the Worker, with `Email:Mode=Pickup` into a per-run temp folder and 2 s job intervals, E2E only) | `tools/e2e.sh` |
| Browser QA sweep: every screen in light/dark on phone and desktop, on a fresh E2E database; contact sheets and `problems.txt` (overflow, console errors) in `tmp/ui-qa/`; stops and restarts the dev services | `tools/ui-qa.sh` |
| Regenerate API types | `tools/gen-api-types.sh` |
| Build | `tools/build.sh` |
| Lint the GitHub Actions workflows (`actionlint`) | `tools/ci-lint.sh` |
| Check that every `tools/`… and `deploy/`… path named in the docs exists | `tools/check-doc-paths.sh [file ...]` |
| Pilot seed data into a local `proteosm_pilot` database (`--fresh` drops and recreates it, `--drop` removes it) | `tools/seed-pilot.sh [--fresh\|--drop] [--scale <factor>]` |
| Performance measurement at pilot volume (writes `docs/release/performance.md`) | `PERF_PASSWORD=<pilot password> tools/perf-measure.sh` |
| Pilot capacity run: 1x/2x/5x virtual users, burst, mail drain; pass criteria p95 ≤ 500 ms and no 5xx (writes `docs/release/capacity.md`) | `LOAD_PASSWORD=<pilot password> tools/load-pilot.sh` |
| User-guide screenshots from the pilot database | `GUIDE_PASSWORD=<pilot password> tools/guide-screenshots.sh [id ...]` |
| User guide `combined.md` + A4 `combined.pdf` | `tools/build-user-guide.sh` |
| Start local PostgreSQL for one command | `tools/with-db.sh <command>` |
| Plan task status from the SDD ledger, branch, recent commits, uncommitted changes | `tools/progress.sh [plan-file]` |
| Re-run `tools/progress.sh` on an interval (default 300 s) | `tools/progress-watch.sh [interval-seconds] [plan-file]` |
| Local dashboard in the browser: plan progress, running scripts, services, git state | `tools/dashboard.sh [--start\|--stop]` |
| Directory sign-in contract test: real LDAP client and OpenID Connect handler against local OpenLDAP and mock OIDC containers (`deploy/test-directory/compose.yaml`; starts and stops Colima as needed; needs Docker, not in CI; last results recorded in `docs/release/directory-contract-test.md`) | `tools/directory-contract-test.sh` |

The launchd services run `tools/dev-api.sh`, `tools/dev-worker.sh` and `tools/dev-web.sh`; API and Worker go through `tools/dev-dotnet-host.sh`, which builds into `tmp/dev-artifacts/` and starts the last good build when the current build fails. Stop the services (`tools/dev-service.sh stop`) before `tools/e2e.sh`, which needs the same ports, and restart them afterwards.

#### Deployment (Docker)

Full procedure, backups, restore, rollback and key handling: [`docs/operations.md`](docs/operations.md).

| Task | Command |
|---|---|
| Build images `proteosm-api`, `proteosm-worker` (tags: Git short hash, `latest`) | `tools/docker-build.sh` |
| Deploy: gates, images, `compose up`, wait for health through nginx | `tools/deploy.sh [--skip-gates]` |
| Any compose command on the stack (`deploy/compose.yaml` + `deploy/.env`) | `tools/compose.sh <args>` |
| Self-signed test certificate in `deploy/certs/` | `tools/gen-self-signed-cert.sh [host-name]` |
| Backup now (`--nightly`: plus the off-server copy and its status report) | `tools/backup.sh [--nightly]` |
| Off-server copies (ADR-0057): age key pair, restore from a copy, S3/SFTP drill before a release (writes `docs/release/offsite-drill.md`) | `tools/backup-key.sh <file>`, `tools/restore-offsite.sh --list\|<copy\|latest> --identity <file>`, `tools/offsite-drill.sh` |
| Restore an archive | `tools/restore.sh <archive.tar.gz> [--force]` |
| Restore drill on throw-away stacks (writes `docs/release/restore-drill.md`) | `tools/restore-drill.sh` |
| Rollback drill: N-1 images on the N schema, then restore of the pre-update archive (writes `docs/release/rollback-drill.md`) | `tools/rollback-drill.sh [git ref of N-1]` |

On macOS, Docker runs in Colima; Colima shares only the home folder with containers.

Requires a running local PostgreSQL 17 (`brew services start postgresql@17`). Local ports use the block 5310–5313 so they do not collide with other local projects: web 5310 (`http://proteosm.localhost:5310`; macOS resolves `*.localhost` to loopback, no hosts entry), API 5311, E2E and guide preview 5312, guide and performance API 5313. Development in Chrome or Firefox (Secure cookies on `*.localhost`).

</details>

### Quality gates

<details>
<summary>Show quality gates</summary>

- C#: zero warnings (`TreatWarningsAsErrors`), `dotnet format --verify-no-changes`.
- TypeScript/React: ESLint `--max-warnings=0`, no `eslint-disable`, `tsc -b` clean; `npx astryx doctor` has no failed check and at most 16 purity findings (the budget in `tools/lint.sh` covers known, reasoned exceptions).
- Tests green; Domain + Application and frontend line coverage ≥ 80%.
- `TranslationCoverageTests` green (every error code and audit action has Turkish text).
- CI (`.github/workflows/ci.yml`) runs `tools/lint.sh`, `tools/test.sh`, `tools/e2e.sh`, the API contract check (`tools/check-api-types.sh`) and both image builds on every push and pull request; a dependency bump merges only with a green run.

</details>
