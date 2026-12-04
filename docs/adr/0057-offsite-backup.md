# ADR-0057: Encrypted Off-Server Backup Copies with Alerting

**Date**: 2026-12-04
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

The nightly backup (ADR-0025) writes archives to a volume or host folder on the same server. A lost disk, a
ransomware attack or a lost host takes the archives with the data. Nobody was told when a night failed: the
outcome was only in the backup container's log. The owner chose (2026-12-04, spec
`docs/superpowers/specs/2026-11-28-backlog-operations.md`, part C): support both S3-compatible storage and SFTP,
encrypt with age with only the public key on the server, a recovery point of 24 hours (the nightly backup), and an
off-server drill before each release. Commits `1ef88035` (stale limit per job) and `6ce9c070` (alert mail); the
container side and the tools land on branch `feature/offsite-backup` after them.

## Decision

- **One copy tool for both targets: rclone.** The `backup` and `restore` services use a new image
  `proteosm-backup` (`postgres:17` plus Debian's `age` and `rclone`), built by `tools/docker-build.sh` and in CI.
  The target is the rclone remote `offsite`, configured only by `RCLONE_CONFIG_OFFSITE_*` variables in the
  git-ignored `deploy/.env.offsite` (template `deploy/offsite.env.example`). The main `deploy/.env` stays out of the
  backup container's off-server settings.
- **Encrypt before upload.** `deploy/backup/offsite.sh` encrypts the new archive with `age -r
  $BACKUP_AGE_RECIPIENT`, uploads `<archive>.age` and `<archive>.age.sha256`, reads the uploaded copy back and
  compares its SHA-256, then deletes copies older than `BACKUP_OFFSITE_RETENTION_DAYS` (default 30). No recipient:
  the copy fails, never a plain upload. The private key is made off the server by `tools/backup-key.sh` and kept by
  the operator. SFTP needs the server's host key in `BACKUP_OFFSITE_KNOWN_HOSTS`; without it the copy is refused.
- **Off by default.** While `BACKUP_OFFSITE_PATH` is empty, archives stay on the server only, as before.
- **Status through existing heartbeats.** `deploy/backup/report.sh` upserts the outcome of `Backup` and
  `BackupOffsite` (instance `backup`) into `worker_heartbeats`, so `/admin/system` and the health endpoint show them
  without a new screen. A job may set `StaleAfterSeconds`; both backup jobs use 30 h.
- **Mail once per bad run.** The Worker job `BackupMonitor` (hourly) writes one `backup_failed` outbox event for a
  backup job whose newest run failed or went stale; `worker_heartbeats.alerted_run_at` stores the run already
  announced. Recipients are the active admins; the template is seeded and editable like the others.
- **Restore and drill.** `tools/restore-offsite.sh <copy|latest> --identity <key>` downloads the copy in the backup
  image, checks the SHA-256, decrypts it and runs the normal `tools/restore.sh`. `tools/offsite-drill.sh` runs the
  whole path against local S3 (Versity S3 Gateway) and SFTP containers before a release and writes `docs/release/offsite-drill.md`.

## Alternatives Considered

### Alternative 1: Native clients per target (aws CLI for S3, OpenSSH sftp)
- **Pros**: Well-known tools; no extra configuration format.
- **Cons**: Two code paths for upload, read-back, listing and retention; the aws CLI is a large Python install.
- **Why not**: rclone covers both with the same commands and is one Debian package.

### Alternative 2: Server-side or rclone `crypt` encryption
- **Pros**: No separate encryption step; rclone `crypt` also hides file names.
- **Cons**: Server-side encryption trusts the storage provider; rclone `crypt` keeps a symmetric password on the
  server, so a stolen server can read every copy.
- **Why not**: With age only the public key is on the server; a compromised server cannot decrypt old copies.

### Alternative 3: A backup status screen and table of its own
- **Pros**: Room for history, sizes and durations per run.
- **Cons**: New table, endpoint, page and translations for one fact: did last night work.
- **Why not**: `worker_heartbeats` already drives `/admin/system` and health; two more rows fit there.

## Consequences

### Positive
- A lost server no longer means lost backups; the copy is useless without the private key.
- Admins get one mail per failed or missing night instead of finding out at restore time.
- Restore from a copy is one command and is drilled before each release.

### Negative
- One more image to build and keep patched.
- The operator must keep the age private key safe and findable; without it no copy can be restored.

### Risks
- Credentials for the target live on the server; a compromised server can delete remote copies. Mitigation: use
  storage credentials that cannot delete with `BACKUP_OFFSITE_RETENTION_DAYS=0` and a lifecycle rule on the target,
  or bucket versioning or object lock, where the provider offers it (`docs/operations.md`).
- A copy that keeps failing only mails once per run; repeated failures still need someone to act.
- age proves who can read a copy, not who wrote it: the public key is not secret, so someone with write access to
  the target could place a forged copy with a matching `.sha256`. Restore takes a copy the operator names or the
  newest one. Signing copies on the server (for example `ssh-keygen -Y sign`) would close this; not done yet.

## Amendment 2026-12-04

Signing copies stays out for now (owner decision). Keep write access to the target narrow (its own key or account,
versioning or object lock where offered) and restore a copy by name when in doubt. Revisit after the pilot.
