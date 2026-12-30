# ProteoSM Operator Manual

For the person who installs, updates, backs up and restores a ProteoSM host. The stack is one Docker Compose project on one host (ADR-0024); backups and restore follow ADR-0025. End-user help is in [`docs/user-guides/`](user-guides/README.md). A short Turkish walk-through of a first install is [`docs/installation-guide.md`](installation-guide.md).

Every command below runs from the repository root on the host. `tools/compose.sh` is `docker compose -f deploy/compose.yaml --env-file deploy/.env`; any `docker compose` subcommand works through it.

## Stack at a glance

| Service | Image | Role |
|---|---|---|
| `postgres` | `postgres:17` | Database `proteosm`, user `proteosm`, volume `pgdata`. Not published to the host. |
| `migrate` | `proteosm-api` | One-shot `migrate` command: EF Core migrations plus post-migration data steps. `api` and `worker` start only after it exits 0. |
| `api` | `proteosm-api` | API and the web app on HTTP `8080` inside the network. Health check `GET /api/v1/health`. |
| `worker` | `proteosm-worker` | Background jobs (outbox, email, SLA monitor, exports, licence expiry, cleanup). No network listener. |
| `nginx` | `nginx:stable` | TLS on `HTTPS_PORT` (default 443); `HTTP_PORT` (default 80) redirects to HTTPS; proxies to `api:8080`. |
| `backup` | `proteosm-backup` | Nightly backup at `BACKUP_TIME`, then the off-server copy when configured; reports both to `/admin/system`. |
| `restore` | `proteosm-backup` | Profile `restore` only; started by `tools/restore.sh`. |
| `clamav` | `clamav/clamav:stable` | Profile `clamav` only: virus scanner for uploads (ADR-0061), volume `clamav` for signatures. Internal network only. |

Volumes: `pgdata` (database), `files` (attachments, export files, pickup mail; `/data/files`), `keys` (Data Protection key ring; `/data/keys`), `backups` (archives, unless `BACKUP_HOST_DIR` is set), `clamav` (virus signatures, profile `clamav` only; not backed up, it downloads them again).

`proteosm-backup` is `postgres:17` plus `age` and `rclone` (ADR-0057). `proteosm-api` and `proteosm-worker` run as the non-root `app` user (uid 1654) and contain no secrets. All settings come from `deploy/.env` at run time.

## Host requirements

- Linux host (on-premises server or cloud VM) with Docker Engine and the Docker Compose v2 plugin (`docker compose`).
- `git` (images are tagged with the Git short hash of the checkout), `bash`, `curl`, `openssl` (only for a self-signed test certificate).
- Inbound TCP on `HTTP_PORT` and `HTTPS_PORT`. Outbound access to the SMTP relay (`SMTP_HOST:SMTP_PORT`).
- A DNS name for the host that matches the certificate and `PUBLIC_BASE_URL`.
- The subnet `PROTEOSM_SUBNET` (default `172.28.0.0/24`) must not overlap a network the host already uses.
- Running the quality gates on the host (`tools/deploy.sh` without `--skip-gates`) additionally needs the development toolchain: .NET 11 SDK, Node 26 and a PostgreSQL 17 for the tests. A production host normally deploys with `--skip-gates` a commit whose CI run (`.github/workflows/ci.yml`) is green.
- CPU, memory and disk sizing: TODO: decide after the pilot. Reference measurement: `docs/release/performance.md` (2,000 tickets, 500 assets).
- On macOS with Colima (development machines only), Docker shares only the home folder with containers: keep the repository and any archive you restore under your home folder.

## First install

1. Clone the repository and check out the release commit.
2. Create the settings file and fill it in:

   ```bash
   cp deploy/.env.example deploy/.env
   chmod 600 deploy/.env
   ```

   | Key | Meaning |
   |---|---|
   | `PROTEOSM_DEPLOYMENT` | Unset on a production host. `pilot` only on a pilot or test host: it allows `tools/seed-pilot.sh --compose` (see Pilot data). |
   | `POSTGRES_PASSWORD` | Password of the `proteosm` database user. Long random value. |
   | `DB_POOL_SIZE` | Optional, default 40. Most database connections each of `api` and `worker` opens; both together must stay under PostgreSQL's 100 (`max_connections`), so a load peak waits for a free connection instead of failing. |
   | `PUBLIC_BASE_URL` | Absolute `https://` address users open; used for links in email (`App:PublicBaseUrl`). |
   | `HTTP_PORT`, `HTTPS_PORT` | Host ports of nginx (80, 443). |
   | `TZ`, `APP_TIME_ZONE` | Container clock (backup schedule) and business time zone (`App:TimeZone`); default `Europe/Istanbul`. |
   | `PROTEOSM_SUBNET` | Internal Docker network; the API trusts `X-Forwarded-For` / `X-Forwarded-Proto` only from it (`Http:KnownProxyNetworks`). |
   | `EMAIL_MODE` | `Smtp` in production; `Pickup` writes `.eml` files to `/data/files/email-pickup` (test hosts). |
   | `EMAIL_FROM` | Sender, e.g. `ProteoSM <no-reply@example.com>`. |
   | `SMTP_HOST`, `SMTP_PORT`, `SMTP_USE_STARTTLS`, `SMTP_USERNAME`, `SMTP_PASSWORD` | SMTP relay (`Email:Smtp:*`). |
   | `EMAIL_BATCH_SIZE` | Optional, default 50. Mails per send batch; one run sends at most 10 batches every 30 s, so 50 gives about 1000 mails a minute. Raise it only when the SMTP relay accepts that rate and one batch still sends within the 60 s lease (`Worker:Jobs:EmailSender:LeaseSeconds`), else another run may take the same mails; a backlog after a burst drains at this rate (`docs/release/capacity.md`). The relay's own limit usually comes first: each mail opens its own SMTP session, and Microsoft 365 (SMTP AUTH) allows one mailbox 30 messages a minute and 10,000 recipients a day; a mail rejected at the daily limit is retried after 1, 5, 15 and 60 minutes, then shows as failed under **E-posta teslimatları**, where an admin can send it again. For more mail than that, use a relay without a per-mailbox limit. |
   | `FILE_SCAN_MODE` | Required. `ClamAv` scans every upload with the `clamav` service and refuses uploads (503) while it is down; `None` accepts type-checked files without a malware scan (ADR-0061). |
   | `COMPOSE_PROFILES` | `clamav` together with `FILE_SCAN_MODE=ClamAv`; otherwise unset. The template sets both (scan on by default); the drills switch them off for their throw-away stacks. |
   | `CLAMAV_HOST` | Optional `clamd` host for `ClamAv` mode; default `clamav` (the Compose service). |
   | `BACKUP_TIME`, `BACKUP_RETENTION_DAYS` | Nightly backup time (`HH:MM` in `TZ`, default `02:30`) and retention in days (default 14). |
   | `BACKUP_HOST_DIR` | Optional absolute host folder for archives; empty means the `backups` volume. |

   `deploy/.env` is git-ignored. It holds the database and SMTP passwords: keep it readable by the operator account only.

   Virus scanning (ADR-0061): with `FILE_SCAN_MODE=ClamAv`, also set `COMPOSE_PROFILES=clamav` in `deploy/.env`,
   so `tools/deploy.sh`, `tools/restore.sh` and every `tools/compose.sh` call run the `clamav` service. It needs about 1.5 GB of memory and outbound HTTPS to the ClamAV
   signature mirrors; its first start downloads the signatures and takes a few minutes (health check
   `clamdcheck.sh`). Until it answers, uploads get 503 and `/api/v1/health` reports `degraded`.

   `Files:RootPath=/data/files` and `DataProtection:KeysPath=/data/keys` are set in the images and need no entry.
3. Put the certificate in place. nginx reads exactly `deploy/certs/proteosm.crt` (certificate with its chain) and `deploy/certs/proteosm.key` (private key), mounted read-only. Both are git-ignored.

   ```bash
   chmod 600 deploy/certs/proteosm.key
   ```

   For a test host without a company certificate: `tools/gen-self-signed-cert.sh <host-name>` (default `localhost`; valid 365 days). Browsers warn about a self-signed certificate.
4. Deploy:

   ```bash
   tools/deploy.sh --skip-gates   # or tools/deploy.sh to run tools/lint.sh and tools/test.sh first
   ```

   It refuses when `deploy/certs/proteosm.crt`, `deploy/certs/proteosm.key` or `deploy/.env` is missing, or when the working tree has uncommitted changes (the image tag must name the code it holds). It builds both images on fresh base images (`tools/docker-build.sh`, tags `<git short hash>` and `latest`), pulls `postgres` and `nginx`, runs `tools/compose.sh up -d --remove-orphans` with the new tag and waits up to 180 s for `https://localhost:<HTTPS_PORT>/api/v1/health` through nginx. Only after that health check passes does it record the hash in `deploy/.version` (git-ignored). Exit 0 prints `ProteoSM is up on …`. When the health check fails, `deploy/.version` still names the previous known-good tag and the script prints the rollback command.

   Image tag: every `tools/compose.sh` call (and so `tools/backup.sh`, `tools/restore.sh`) uses the tag in `deploy/.version`; a `PROTEOSM_VERSION` set in the shell overrides it. Without the file the tag is `latest`. Container logs rotate (`json-file`, 5 files of 10 MB per container).
5. Create the first admin (works once; refused when any user exists, ADR-0007). The temporary password is printed once and must be changed at the first sign-in:

   ```bash
   tools/compose.sh run --rm api setup-admin --email <email> --first-name <name> --last-name <name>
   ```

6. Sign in at `PUBLIC_BASE_URL` and follow the first-setup guide page ([`docs/user-guides/first-setup.md`](user-guides/first-setup.md)): departments, locations, intake team, approvers, categories, request types, SLA calendar and policy, device catalog, CSV import, users.
7. Take a first backup (`tools/backup.sh`) and copy it off the host (see Backups).

A locked-out admin gets a new temporary password from the console:

```bash
tools/compose.sh run --rm api reset-password --email <email>
```

### Pilot data (pilot hosts only)

`tools/seed-pilot.sh --compose [--scale <factor>]` runs the `seed-pilot` command in a one-off `api` container with `ASPNETCORE_ENVIRONMENT=Pilot`. Because it sets that environment itself, the command's environment check does not protect a deployed host; the marker does: `--compose` refuses unless `deploy/.env` has `PROTEOSM_DEPLOYMENT=pilot`. Set it only on a pilot host. The command refuses once the database has a ticket, and writes about 50 employees, 8 IT staff, 500 assets and 2,000 tickets over the past 90 days through the application handlers (`--scale` multiplies the volumes, at most 10). Accounts use the domain `pilot.example.com`; the pilot password is printed once.

- The seed closes the notification outbox rows it wrote, so those are never sent. The Worker's SLA monitor still raises breach notifications later for the open seeded tickets and problems, addressed to `@pilot.example.com`. While only seed data exists, run the pilot host with `EMAIL_MODE=Pickup` or with a relay that drops that domain.
- A failed seed keeps what it wrote (its queued notifications are still closed). Take a backup before seeding; to start over, restore that backup (`tools/restore.sh <archive> --force`).
- A seeded host is never promoted to production: the seeded accounts share one printed password. To go live, reinstall with empty volumes (recommended), or at least create a real admin, deactivate every seeded `@pilot.example.com` account and remove `PROTEOSM_DEPLOYMENT` from `deploy/.env`.

## Updates

1. Back up first: `tools/backup.sh`. Copy the archive off the host. This archive is the way back if the update must be undone (below).
2. Note the running image tag: `cat deploy/.version` (all built tags: `docker image ls proteosm-api`).
3. Get the new release: `git pull` (or check out the release tag/commit).
4. `tools/deploy.sh --skip-gates`. The `migrate` service runs before `api` and `worker`; when a migration fails, `api` and `worker` do not start and `tools/compose.sh logs migrate` names the failing migration (`Migration failed: …`).
5. Check health (below) and `/admin/system`.

### Rollback

Images of earlier builds stay on the host under their Git short hash until removed.

- **No new migration in the update** (`tools/compose.sh logs migrate` shows `Database is up to date (…)`): pin the previous tag and start it. `tools/deploy.sh` printed it (`Deploying <new> (previous: <old>)`).

  ```bash
  echo <previous short hash> > deploy/.version
  tools/compose.sh up -d
  ```

- **The update applied migrations** (`Applied N migration(s); latest …`): migrations are never rolled back. When the rollback drill of this release (`docs/release/rollback-drill.md`, below) reports **expand-only**, the previous image works on the new schema: pin the previous tag as above and start it, no restore needed. Otherwise the older image may not work on the new schema: pin the previous tag in `deploy/.version` as above, then restore the archive taken in step 1:

  ```bash
  tools/restore.sh <path/to/pre-update-archive.tar.gz> --force
  ```

  Everything written after that backup is lost. `tools/restore.sh` asks the pinned image for its newest migration (`migrate --print-latest`), so pin the tag before restoring; an archive from a newer build is refused (exit 3).

The next `tools/deploy.sh` overwrites `deploy/.version` with its own hash, so `tools/compose.sh` and `tools/restore.sh` always use the images that run. Do not set `PROTEOSM_VERSION` in `deploy/.env`: `deploy/.version` overrides it.

## Backups

- **What:** one archive `proteosm-YYYYMMDD-HHMMSS.tar.gz` (UTC time) per run with `db.dump` (`pg_dump -Fc`), `files/` (file store), `keys/` (Data Protection key ring) and `manifest.json` (app version, newest migration, creation time, SHA-256 of `db.dump`, number of files in the archive, row count of every table). Dump, counts and migration id come from one database snapshot. A file that changes while the file store is archived is tolerated (GNU tar exit 1); `fileCount` is what the archive holds.
- **When:** every night at `BACKUP_TIME` in `TZ` (service `backup`, `deploy/backup/scheduler.sh`). On demand: `tools/backup.sh` prints `Backup written: /backups/<archive>`; `tools/backup.sh --nightly` runs the whole nightly sequence (archive, off-server copy, status report) and exits non-zero when a step failed.
- **Status and alerts:** each night writes its outcome to `worker_heartbeats` (jobs `Backup` and, with an off-server target, `BackupOffsite`; instance `backup`), shown on `/admin/system` with the last error. A run that failed, or no run for 30 hours, makes the Worker's hourly `BackupMonitor` mail every active admin once per run (template `backup_failed`, editable on `/admin/email-templates`). A report that cannot reach the database is logged; the missing run then turns stale and is mailed.
- **Where:** the `backups` volume, mounted at `/backups` in the `backup` service, or the host folder `BACKUP_HOST_DIR` when set. Archives are written with mode 600 under a temporary name and renamed when complete.
- **Retention:** archives older than `BACKUP_RETENTION_DAYS` (default 14), and `.partial-*` leftovers of interrupted runs older than a day, are deleted after a successful run only. The safety backup `tools/restore.sh --force` takes (`tools/backup.sh --safety`) sets `BACKUP_SKIP_RETENTION=true` and deletes no archive, so an expired archive that is being restored from the backup folder is never removed first. A failed run exits non-zero, logs `Backup FAILED …` in `tools/compose.sh logs backup` and leaves every earlier archive.
- **List:** `tools/compose.sh exec backup ls -l /backups`.
- **Copy off the host by hand:** without an off-server target (next section), copy archives regularly to access-restricted storage elsewhere. From the volume:

  ```bash
  tools/compose.sh cp backup:/backups/<archive> <destination-folder>/
  ```

  With `BACKUP_HOST_DIR` the archives are ordinary files in that folder. Archives contain the database and the Data Protection keys: whoever can read one can read all data and unprotect pending account-link tokens. Restrict every copy accordingly.

### Off-server copies

A backup on the same disk does not survive a lost host. With an off-server target, every successful nightly archive
is encrypted and copied to S3-compatible storage or an SFTP server (ADR-0057). Recovery point: the last successful
night (24 hours at most).

1. **Key pair, on an administrator's machine (not the server):** `tools/backup-key.sh <key file>`. It writes the
   age private key (mode 600; refuses an existing file) and prints `BACKUP_AGE_RECIPIENT=age1…`. Store the private
   key off the server, in two places (password manager and a printed copy in a safe). Without it no copy can be
   restored; the server never holds it.
2. **Settings on the server:** copy `deploy/offsite.env.example` to `deploy/.env.offsite` (git-ignored; `chmod 600`),
   set `BACKUP_AGE_RECIPIENT`, `BACKUP_OFFSITE_PATH` (bucket/folder or SFTP path) and one target block:
   - S3: `RCLONE_CONFIG_OFFSITE_TYPE=s3`, provider, endpoint, region, access key id and secret.
   - SFTP: host, port, user, the private key in `RCLONE_CONFIG_OFFSITE_KEY_PEM` (one line, `\n` for line breaks)
     and every host key of the server in `BACKUP_OFFSITE_KNOWN_HOSTS` (`ssh-keyscan -p <port> <host>` lines,
     joined with `\n`, checked against the server's own fingerprints; the server may offer any key type). Without
     it the copy is refused.
3. **Apply:** `tools/compose.sh up -d backup`, then `tools/backup.sh --nightly`. `/admin/system` shows `Backup` and
   `BackupOffsite` without an error.

Each night `deploy/backup/offsite.sh` encrypts the archive with `age -r`, uploads `<archive>.age` and
`<archive>.age.sha256`, reads the copy back and compares its SHA-256, then deletes copies on the target older than
`BACKUP_OFFSITE_RETENTION_DAYS` (default 30). A failure keeps the local archive and every remote copy and is
reported (rclone's last line as the error). Without a recipient nothing is uploaded: an archive never leaves the
server unencrypted.

Credentials for the target sit on the server, so an attacker on the server could delete remote copies. Where the
provider offers it, give the server credentials that cannot delete, set `BACKUP_OFFSITE_RETENTION_DAYS=0` (the
script then deletes nothing) and let a lifecycle rule, bucket versioning or object lock on the target age the
copies out.

To stop off-server copies, empty `BACKUP_OFFSITE_PATH` and run `tools/compose.sh up -d backup`. The
`BackupOffsite` row then stops being refreshed and turns stale after 30 hours: delete it once
(`tools/compose.sh exec postgres psql -U proteosm -d proteosm -c "DELETE FROM worker_heartbeats WHERE job = 'BackupOffsite'"`).

## Restore

`tools/restore.sh <archive.tar.gz> [--force] [--no-safety-backup]` restores into the stack of this checkout:

1. Asks the image for its newest migration, notes the running services, stops `api`, `worker`, `backup` and `nginx`, starts `postgres`.
2. With `--force` on a database that has tables: takes a safety backup of the current state first (`tools/backup.sh --safety`: `deploy/backup/backup.sh` in a one-off `backup` container, into the `backups` volume or `BACKUP_HOST_DIR`; `Backup written: …` names it). It skips retention, so the archive being restored survives even when it is older than `BACKUP_RETENTION_DAYS`. If it fails, nothing is restored and the services are started again. `--no-safety-backup` skips it (only when a current backup exists elsewhere).
3. Runs the `restore` service (`deploy/backup/restore.sh`). It prints the archive's `createdAt`, `appVersion`, `latestMigration` and file count, then, before writing anything, refuses:
   - exit 2: not a usable ProteoSM archive: unreadable, a part missing, `latestMigration` empty or malformed, no `dbSha256` (archives from before checksums: take a new backup), `db.dump` not matching its SHA-256, or a file count different from `fileCount`;
   - exit 3: the archive is from a newer build than the image;
   - exit 4: the database already has tables and `--force` was not given.

   After a refusal the services that were running before are started again, unchanged.
4. Writes the database (`pg_restore --single-transaction`, so a failed restore leaves no half-written schema; with `--force` the `public` schema is dropped first), replaces the `files` and `keys` volumes, then compares the row counts with the manifest (exit 5 on a difference).
5. Starts the stack (`migrate` brings an older archive up to the image's schema) and waits up to 180 s for a healthy `api`.

A failure while writing (any other non-zero exit) leaves the application stopped: fix the cause, then run again with `--force`. The safety backup from step 2 is the way back to the state before the restore.

The archive path is on the host. An archive inside the `backups` volume must first be copied out with `tools/compose.sh cp` (see Backups).

Sessions issued before the backup stay valid after a restore, because the key ring is restored with the data.

### Restore from an off-server copy

When the server or its archives are lost: set up the stack (First install, with the same `deploy/.env.offsite`
settings), copy the age private key file onto the host for the restore only, then:

```bash
tools/restore-offsite.sh --list                                    # copies on the target, newest last
tools/restore-offsite.sh latest --identity <key file> [--force]    # or a copy name from the list
```

It downloads the copy in the `proteosm-backup` image, refuses it when its SHA-256 differs from the `.sha256` file
or the key does not fit, decrypts it into an owner-only folder under `tmp/`, runs `tools/restore.sh` with the
other options and deletes the decrypted archive at the end. Delete the key file from the host afterwards.

### Off-server drill

`tools/offsite-drill.sh` proves the off-server path before a release, without touching the production stack or
`deploy/.env.offsite`. It needs the images (`tools/docker-build.sh`) and starts one throw-away compose project
(`proteosm-offsite-drill`, ports 9086/9449, subnet `172.29.7.0/24`) with an S3 server (`versity/versitygw`) and an SFTP
container beside it. For each target it runs `tools/backup.sh --nightly` and checks the status rows, that an expired copy is
deleted, that the copy is age-encrypted and that it decrypts to the archive's SHA-256. On S3 it also restores the
stack from the copy with `tools/restore-offsite.sh` (a row written before the backup must be back) and refuses
another key and a changed copy. Wrong S3 secret, wrong SFTP host key, no recipient and no host key must each fail
the night and show the error on `/admin/system`. Writes `docs/release/offsite-drill.md` with the restore time. Not
part of CI (third-party S3 and SFTP images).

### Restore drill

`tools/restore-drill.sh` proves backup and restore end to end without touching the production stack or its volumes. It needs the images (`tools/docker-build.sh`) and a certificate pair in `deploy/certs/`. It starts two throw-away compose projects (`proteosm-drill-source` on ports 9080/9443, `proteosm-drill-target` on 9081/9444, subnets `172.29.1.0/24` and `172.29.2.0/24`), creates data on the source (attachment, finished background export, deactivated user, a signed-in session), backs it up, checks the refusals (newer build, `db.dump` not matching its checksum, non-empty database without `--force`), restores into the empty target, restores again with `--force` (which must take a safety backup first), and checks health, row counts, the attachment and export downloads, the pre-backup session and the deactivated user's refused sign-in (`401 auth.invalid_credentials`). An unreachable target is a failed check: the drill also fails when the check script exits non-zero or reports fewer rows than it should. It tests the images tagged `latest`, not the tag in `deploy/.version`. It removes both projects and writes `docs/release/restore-drill.md` (pass/fail table). Last result: `docs/release/restore-drill.md`.

Run it after an update that changes the images or the backup scripts, and periodically to prove the archives restore.

### Rollback drill

`tools/rollback-drill.sh [git ref of N-1]` proves both rollback paths before a release, on one throw-away compose project (`proteosm-rollback-drill`, ports 9085/9448). The default N-1 is the parent of the newest migration commit; N is `HEAD` (clean working tree). It builds the missing images of both, seeds N-1 (`seed-pilot`, the restore-drill data), takes a backup with N-1, runs the N `migrate`, starts the N-1 images on the N schema, then restores the pre-update archive with the N-1 `tools/restore.sh --force`. The seeded-data checks run after each step. It also scans the `Up()` of every migration added since N-1: `DropColumn`, `DropTable`, `Rename*`, `AlterColumn`, `DropIndex`, `DropForeignKey` or raw SQL with `DROP`/`ALTER`/`RENAME`/`DELETE`/`TRUNCATE` mark the release **old image incompatible** (rollback is restore-only); otherwise it is **expand-only**. Migrations should be expand/contract: a destructive step ships one release after the code stops using the column (advisory). Writes `docs/release/rollback-drill.md`. Run it before a release with migrations; it is not part of CI (cost).

## Logs, health and status

- Service state: `tools/compose.sh ps`.
- Logs: `tools/compose.sh logs [-f] [service…]`, e.g. `tools/compose.sh logs -f api worker`, `tools/compose.sh logs migrate`, `tools/compose.sh logs backup`. The API and Worker log the resolved file store root at startup (`File store root: …`).
- Health: `curl -fsS https://<host>/api/v1/health` answers `{"status":"ok"}`, or `degraded` when a Worker job's last heartbeat is older than three times its interval, or, with `FILE_SCAN_MODE=ClamAv`, when `clamd` does not answer `PING`. It is anonymous and shows nothing else. Compose uses the same probe inside the network for `api`'s health status.
- `/admin/system` (admin sign-in; Yönetim > Sistem): every Worker job with instance, last run, last error, interval and a stale flag. A stale job or a `lastError` points to `tools/compose.sh logs worker`.
- Email: `/admin/email-deliveries` lists deliveries by status; a `failed` one can be retried there after the cause is fixed.

## Monitoring webhook

An admin creates a source in `/admin` → "İzleme kaynakları" and gives its address and secret to the monitoring tool (ADR-0041). Each request is signed: lower-case hex HMAC-SHA256 of `<timestamp>.<body>`, keyed with the secret text.

```bash
url="https://<host>/api/v1/monitoring/<source id>/events"
body='{"eventId":"4711","alertKey":"srv1-disk","state":"firing","title":"Disk full on srv1","description":"/var at 95%"}'
timestamp="$(date +%s)"
signature="$(printf '%s.%s' "$timestamp" "$body" | openssl dgst -sha256 -hmac "$MONITORING_SECRET" -r | cut -d ' ' -f 1)"
curl -fsS "$url" -H 'Content-Type: application/json' -H "X-ProteoSM-Timestamp: $timestamp" -H "X-ProteoSM-Signature: $signature" --data-binary "$body"
```

- `state` is `firing` or `resolved`; `eventId` must be new for each event (a repeat has no effect), `alertKey` names the alert. `description` is optional.
- 200: accepted. 400: content. 401: address, secret, or a clock more than 5 minutes off. 409: the requester or team of the source is not active. 413: more than 16 KB. 429: more than 60 requests a minute from one address, or 30 new incidents an hour from one source; retry with the same `eventId`.
- Keep the secret out of logs and process lists of the tool; `-hmac` puts it on the command line, so use a tool or script of its own on shared hosts. Replace it in `/admin` when in doubt.
- To keep the endpoint inside the network, restrict `/api/v1/monitoring/` in nginx.

## Configuration changes

Edit `deploy/.env`, then `tools/compose.sh up -d`. Compose recreates the services whose settings changed; `migrate` runs again first and finds nothing to do.

### Rotating the SMTP password

1. Change the password at the relay.
2. Set the new value in `deploy/.env` (`SMTP_PASSWORD=…`).
3. `tools/compose.sh up -d` (recreates `api`, `worker` and `migrate` with the new value).
4. Check `tools/compose.sh logs worker` and `/admin/email-deliveries`; retry deliveries that failed during the change.

The password lives only in `deploy/.env` and the container environment; it is never logged, audited or stored in the database.

### Renewing the certificate

Replace `deploy/certs/proteosm.crt` and `deploy/certs/proteosm.key`, then `tools/compose.sh restart nginx`.

### Internal certificate authority

Mail servers or domain controllers signed by the company's own CA need its root (and intermediates) as one PEM file `trusted-ca.pem` in `deploy/trusted-ca/` (ADR-0059). After adding, changing or removing it, run `tools/compose.sh up -d --force-recreate api worker`, then check `tools/compose.sh logs api worker` for `trust-ca: trusting N certificate(s)`. A file without a PEM certificate stops both containers with a message that names it. MailKit checks revocation, so the CRL address in the server certificate must be reachable from the host.

## Login providers

Admins manage login providers in `/admin/identity-providers`; no restart or redeploy is needed (ADR-0063).

- **Update from the single login method:** the migration turns the saved Entra and LDAP settings into providers. The one that was active stays enabled; the other one needs a new connection test. The redirect address registered in Entra (`/api/v1/auth/oidc/callback`) stays valid. A new OpenID Connect or Entra provider has its own redirect address, shown on its page; register it at the provider first.
- **Users with the old page open** must reload the browser once after the update.
- **After a rollback to the previous version** the login method settings from the update moment apply again; providers added later and new links are ignored.
- **Locked out:** an active admin with a local password can always sign in through "Yerel yönetici girişi". When the password is lost: `tools/reset-password.sh --email …`.
- **End the access of one person at once:** deactivate the user. Disabling a provider stops new sign-ins only; open sessions run to their end.
- **LDAP servers with a certificate of the company's own CA:** put the root into `deploy/trusted-ca/` (ADR-0059). No setting turns the certificate check off.

## Data Protection keys

- The key ring is the folder `/data/keys` in the `keys` volume, shared by `api` and `worker` (`DataProtection:KeysPath`), mode 0700, owned by the `app` user. Outside Development the hosts refuse to start when the setting is empty or the folder is not writable.
- The keys are stored unencrypted inside that volume (the framework logs a warning at startup); protection is the folder permission and restricted access to the host and the backups (ADR-0024). Encrypting the key ring with a certificate is not configured; it would add a secret to issue, rotate and back up (ADR-0024, Alternative 4).
- The keys protect the session cookie, the antiforgery tokens, and the account-link token of a not-yet-sent activation or reset email (`notification_outbox.protected_secret`).
- **Losing the keys** (deleted volume, restore without them, a new host without the archive): every user is signed out; account-link emails still waiting in the outbox can no longer be rendered, so those activation and reset emails are never delivered and the admin must issue a new link or a temporary password. Links already delivered keep working, because only a hash of their token is stored.
- Every backup archive contains the keys, and a restore puts them back. Never move a database to another host without its `keys/` folder.

## Commands reference

| Task | Command |
|---|---|
| Deploy or update | `tools/deploy.sh [--skip-gates]` |
| Build images only | `tools/docker-build.sh [--allow-dirty]` (refuses uncommitted changes; `--allow-dirty` tags only `<hash>-dirty`, never `latest`) |
| Any compose command | `tools/compose.sh <args>` |
| First admin | `tools/compose.sh run --rm api setup-admin --email … --first-name … --last-name …` |
| Temporary password | `tools/compose.sh run --rm api reset-password --email …` |
| Apply migrations by hand | `tools/compose.sh run --rm api migrate` |
| Backup now | `tools/backup.sh` (`--nightly`: with the off-server copy and status report) |
| Off-server key pair (administrator's machine) | `tools/backup-key.sh <key file>` |
| Restore from an off-server copy | `tools/restore-offsite.sh --list` / `tools/restore-offsite.sh <copy|latest> --identity <key file> [--force]` |
| Off-server drill (before a release) | `tools/offsite-drill.sh` |
| Restore | `tools/restore.sh <archive.tar.gz> [--force] [--no-safety-backup]` |
| Restore drill | `tools/restore-drill.sh` |
| Rollback drill (before a release) | `tools/rollback-drill.sh [git ref of N-1]` |
| Test certificate | `tools/gen-self-signed-cert.sh [host-name]` |
| Pilot seed | `tools/seed-pilot.sh --compose [--scale <factor>]` (needs `PROTEOSM_DEPLOYMENT=pilot`) |
| Performance run against a host | `PERF_BASE_URL=https://<host> PERF_PASSWORD=… tools/perf-measure.sh` (writes 5,000 assets into that database on every run; pilot hosts only) |

`tools/compose.sh`, `tools/backup.sh` and `tools/restore.sh` honor `PROTEOSM_ENV_FILE` (another env file) and `COMPOSE_PROJECT_NAME`.
