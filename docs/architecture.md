# Architecture

C4 model, levels 1 and 2. Decisions behind this structure: `docs/adr/`. Diagrams are Mermaid
`flowchart`s so they render on GitHub and in the editor without a plugin. Operator detail
(install, update, backup, restore): `docs/operations.md`.

## 1. System context

```mermaid
flowchart LR
  emp["[Person]<br/>Employee<br/>Reports faults and requests"]
  it["[Person]<br/>IT staff / admin<br/>Works tickets, tasks, changes, assets"]
  system["[Software System]<br/>ProteoSM<br/>IT service management for one company"]
  dir["[External System]<br/>Microsoft Entra ID, OpenID Connect or Active Directory<br/>Directory sign-in"]
  smtp["[External System]<br/>SMTP server<br/>Outgoing email"]
  imap["[External System]<br/>IMAP mailbox<br/>Replies to notification email"]
  mon["[External System]<br/>Monitoring tool<br/>Raises events"]
  offsite["[External System]<br/>Off-server storage<br/>S3-compatible or SFTP"]
  emp -->|"Uses (HTTPS)"| system
  it -->|"Uses (HTTPS)"| system
  system -->|"OpenID Connect / LDAPS or StartTLS"| dir
  system -->|"SMTP (MailKit)"| smtp
  system -->|"IMAP (MailKit)"| imap
  mon -->|"Signed webhook (HTTPS)"| system
  system -->|"Encrypted backup copies (S3 or SFTP)"| offsite
```

| Element | Type | Responsibility |
| --- | --- | --- |
| Employee | Person | Opens tickets, follows own tickets, reads published knowledge base articles |
| IT staff / admin | Person | Ticket, task, change, problem, asset, service, licence and release work; admins run `/admin` |
| Microsoft Entra ID / OpenID Connect provider / Active Directory | External system | Sign-in through the providers an admin enables; the email domain selects the provider (ADR-0063) |
| SMTP server | External system | Delivers notification and account email (ADR-0015, ADR-0045) |
| IMAP mailbox | External system | Shared mailbox the Worker reads for replies to notification email (ADR-0056) |
| Monitoring tool | External system | Posts signed events to `/monitoring/{sourceId}/events` (ADR-0041) |
| Off-server storage | External system | Receives the nightly age-encrypted backup copy (S3-compatible bucket or SFTP folder, ADR-0057) |

## 2. Containers

```mermaid
flowchart LR
  user["[Person]<br/>Employee / IT staff / admin"]
  mon["[External System]<br/>Monitoring tool"]
  dir["[External System]<br/>Entra ID / OIDC / AD"]
  smtp["[External System]<br/>SMTP server"]
  imap["[External System]<br/>IMAP mailbox"]
  offsite["[External System]<br/>Off-server storage"]
  subgraph system["ProteoSM (one Docker Compose project)"]
    nginx["[Container: nginx]<br/>Reverse proxy<br/>TLS, HTTP to HTTPS redirect"]
    api["[Container: .NET 11, ASP.NET Core Minimal API]<br/>API + web app<br/>/api/v1, serves the React SPA"]
    worker["[Container: .NET 11 Generic Host]<br/>Worker<br/>Outbox, email, SLA, exports, cleanup, inbound mail"]
    migrate["[Container: proteosm-api, one-shot]<br/>migrate<br/>EF Core migrations"]
    db[("[Container: PostgreSQL 17]<br/>Database proteosm")]
    files[("[Container: volume files]<br/>Attachments, export files")]
    keys[("[Container: volume keys]<br/>Data Protection key ring")]
    backup["[Container: proteosm-backup]<br/>backup / restore<br/>encrypted off-server copy"]
    clamav["[Container: clamav/clamav, profile clamav]<br/>clamd<br/>virus scan of uploads"]
  end
  user -->|"HTTPS :443"| nginx
  mon -->|"HTTPS :443"| nginx
  nginx -->|"HTTP :8080"| api
  api -->|"SQL (EF Core + Npgsql)"| db
  worker -->|"SQL, row leases FOR UPDATE SKIP LOCKED"| db
  migrate -->|"SQL"| db
  api --- files
  worker --- files
  api --- keys
  worker --- keys
  backup -->|"pg_dump / restore"| db
  backup -->|"age-encrypted copy (rclone: S3 or SFTP)"| offsite
  api -->|"clamd INSTREAM, TCP :3310"| clamav
  api -->|"OIDC / LDAP"| dir
  worker -->|"SMTP"| smtp
  worker -->|"IMAP"| imap
```

| Container | Technology | Responsibility | Source |
| --- | --- | --- | --- |
| nginx | `nginx:stable` | TLS on `HTTPS_PORT` (443), redirect from `HTTP_PORT` (80), proxy to `api:8080` | `deploy/nginx/` |
| API + web app | .NET 11, ASP.NET Core Minimal API, EF Core 11; React 19 + Vite 8 + Astryx SPA in `wwwroot` | `/api/v1` endpoints, cookie auth, antiforgery, directory sign-in, serves the SPA (two entry pages, ADR-0038) | `backend/src/ProteoSM.Api/`, `frontend/` |
| Worker | .NET 11 Generic Host | `OutboxDispatcher`, `EmailSender`, `SlaMonitor`, `ExportRunner`, cleanup, `LicenceMonitor`, `InboundMailReader` (ADR-0056), `BackupMonitor` (ADR-0057) on timers; heartbeats in `worker_heartbeats` (ADR-0014) | `backend/src/ProteoSM.Worker/` |
| migrate | `proteosm-api` image, `migrate` command | Runs migrations and data steps; `api` and `worker` start after it exits 0 | `backend/src/ProteoSM.Api/` |
| Database | PostgreSQL 17 + `pg_trgm` | All records, outbox, job leases (ADR-0002) | `backend/src/ProteoSM.Infrastructure/` |
| File store | Docker volume `files` (`Files:RootPath`) | Attachments and export files; Worker writes exports the API serves (ADR-0012, ADR-0020) | `deploy/compose.yaml` |
| Key ring | Docker volume `keys` (`DataProtection:KeysPath`) | Data Protection keys shared by API and Worker (ADR-0024) | `deploy/compose.yaml` |
| backup / restore | `proteosm-backup` (`postgres:17` + `age`, `rclone`) | Nightly backup at `BACKUP_TIME`, then an age-encrypted copy to S3 or SFTP when `BACKUP_OFFSITE_PATH` is set; reports both into `worker_heartbeats`; `restore` profile used by `tools/restore.sh` (ADR-0025, ADR-0057) | `deploy/backup/` |
| clamav (optional) | `clamav/clamav:stable`, Compose profile `clamav` | `clamd` scans each upload before it is stored as `Clean`; uploads fail closed with 503 while it is down (ADR-0061) | `deploy/compose.yaml` |

Inside the backend the layers are Domain, Application, Infrastructure, with API and Worker as hosts
(modular monolith, ADR-0001). The README architecture table lists them.

## 3. Key flows

Notification email goes through the transactional outbox, so a saved change and its email never
disagree (ADR-0015):

```mermaid
sequenceDiagram
  actor U as User
  participant Api as API
  participant Db as PostgreSQL
  participant W as Worker
  participant S as SMTP server
  U->>Api: Change a ticket (HTTPS via nginx)
  Api->>Db: Save change + outbox row (one transaction)
  W->>Db: Claim outbox rows (FOR UPDATE SKIP LOCKED)
  W->>Db: Write email deliveries
  W->>S: Send (MailKit SMTP)
  W->>Db: Mark delivery sent or failed
```

Report export runs in the Worker and is downloaded from the API (ADR-0020):

```mermaid
sequenceDiagram
  actor U as IT staff
  participant Api as API
  participant Db as PostgreSQL
  participant W as Worker (ExportRunner)
  participant F as File store
  U->>Api: Request Excel export
  Api->>Db: Insert export job
  W->>Db: Claim job (row lease)
  W->>F: Write .xlsx (ClosedXML)
  W->>Db: Mark job done
  U->>Api: GET /reports/exports/{id}/download
  Api->>F: Read file (creator check in handler)
  Api-->>U: File
```

## 4. Deployment

One Linux host with Docker Engine and Compose v2 (ADR-0024). `tools/deploy.sh` runs the gates,
builds `proteosm-api` and `proteosm-worker` (tags: Git short hash, `latest`), runs `compose up` and
waits for health through nginx. Settings come from `deploy/.env` (template `deploy/.env.example`);
the images hold no secrets and run as non-root `app`. Postgres is not published to the host. Full
procedure, rollback and the move from the former product name: `docs/operations.md`.

Local development: `tools/run.sh` or `tools/dev-service.sh` (API `http://localhost:5311`, web
`http://proteosm.localhost:5310`, Worker writes `.eml` files to `tmp/email-pickup`).

## 5. Cross-cutting

- Authentication: session cookie `__Host-proteosm`, antiforgery on unsafe requests, local passwords
  and any number of Entra ID, OpenID Connect and LDAP providers (ADR-0004, ADR-0063). Roles and scope: ADR-0005, ADR-0013.
- Configuration and secrets: `deploy/.env` at run time; directory and mail secrets encrypted with
  Data Protection (ADR-0024, ADR-0045).
- Background work: Worker with row leases and heartbeats (ADR-0014).
- Error handling: ProblemDetails from the API (`capabilities.md`).
- Logging: TODO: log sink and retention not documented here; see `docs/operations.md`.
- Backups: nightly `backup` service, restore drill `tools/restore-drill.sh` (ADR-0025); encrypted off-server copy, `backup_failed` mail to active admins, drill `tools/offsite-drill.sh` (ADR-0057).
