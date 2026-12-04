# Plan: Off-server backup (backlog operations C)

Spec: `docs/superpowers/specs/2026-11-28-backlog-operations.md` section C (owner decisions 2026-12-04: S3 and SFTP, `age` with the private key off the server, RPO 24 h, drill before each release). ADR-0057.

## Rulings (small open points decided during design)

- One tool for both targets: `rclone` (S3 and SFTP backends), configured only through `RCLONE_CONFIG_OFFSITE_*` variables in a separate git-ignored `deploy/offsite.env` (template `deploy/offsite.env.example`). The backup container reads only that file, never the main `deploy/.env`, so SMTP and other secrets stay out of it.
- The `backup` and `restore` services move from the stock `postgres:17` image to a small image `proteosm-backup` (`postgres:17` plus `age` and `rclone` from Debian), built by `tools/docker-build.sh` with the others.
- Off-server copy is off while `BACKUP_OFFSITE_PATH` is empty. When it is set, `BACKUP_AGE_RECIPIENT` is required; a missing recipient is a failed copy, never a plain upload.
- Flow after a successful archive: `age -r` into `<archive>.age`, SHA-256 of it, upload `.age` then `.age.sha256`, read the uploaded `.age` back and compare its SHA-256 (works the same on S3 and SFTP). Then delete remote copies older than `BACKUP_OFFSITE_RETENTION_DAYS` (default 30). A failure leaves the local archive and every remote copy.
- Status: the backup container writes its result into `worker_heartbeats` (jobs `Backup` and `BackupOffsite`, instance `backup`), so `/admin/system` and the health endpoint show it with no new screen. Error text never holds a secret (rclone output is cut to its last line, and URLs carry no credentials because the credentials are variables).
- Stale rule: a job may set `StaleAfterSeconds`; `Backup` and `BackupOffsite` use 30 h (a nightly run plus slack) instead of 3 × interval.
- Mail: Worker job `BackupMonitor` (hourly) writes one `backup_failed` event per failed or stale backup job and run (`worker_heartbeats.alerted_run_at` keeps the run already announced). Recipients: active admins. Template seeded like the others; admins can edit it.
- Restore from off-server: `tools/restore-offsite.sh <archive name|latest> --identity <file>` downloads in the backup image, checks the `.sha256`, decrypts with the identity file (mounted read-only, never copied), then runs the normal `tools/restore.sh`.
- Key: `tools/backup-key.sh <file>` makes an `age` key pair, writes the private key to the given file (outside the repository) and prints the public key for `BACKUP_AGE_RECIPIENT`.
- Changes made while building (2026-12-04): the settings file is `deploy/.env.offsite` (the existing `.env.*` rule keeps it out of git; `PROTEOSM_OFFSITE_ENV_FILE` points elsewhere for the drill). SFTP needs `BACKUP_OFFSITE_KNOWN_HOSTS` (the server's host key line); without it the copy is refused, because rclone would accept any host key. `tools/backup.sh --nightly` runs the whole nightly sequence on demand. MinIO no longer publishes public images, so the drill's S3 target is `versity/versitygw`. The drill restores once, from the S3 copy, into its own stack (a marker row written before the backup is back after it); the SFTP copy is checked byte for byte after decryption instead of a second full restore.
- Drill: `tools/offsite-drill.sh` on throw-away stacks with a local MinIO and a local SFTP container: back up, copy to both, restore on a second stack from each, check counts, health and a sign-in, time it (RTO). Writes `docs/release/offsite-drill.md`.

| # | Step | Check | Status |
|---|------|-------|--------|
| 1 | `StaleAfterSeconds` in heartbeat health | unit/integration test red then green | pending |
| 2 | `alerted_run_at` column, `backup_failed` event, template, variables, recipients, `BackupMonitor` job | integration tests: failed run mails admins once, stale run mails, ok run does not; red-proof | pending |
| 3 | Turkish texts, admin template label, `tools/gen-api-types.sh` | `TranslationCoverageTests`; lint exit 0 | pending |
| 4 | `proteosm-backup` image, `offsite.sh`, heartbeat writes, scheduler, compose, `offsite.env.example` | shellcheck-free `bash -n`; drill | pending |
| 5 | `tools/backup-key.sh`, `tools/restore-offsite.sh` | drill | pending |
| 6 | `tools/offsite-drill.sh` + `docs/release/offsite-drill.md` | drill exit 0 (Docker) | pending |
| 7 | ADR-0057, `docs/operations.md` backup section | `tools/check-doc-paths.sh` exit 0 | pending |
| 8 | Phase end | full `tools/test.sh`; CI | pending |
