#!/usr/bin/env bash
# Copies one archive off the server (ADR-0057): encrypts it with age for BACKUP_AGE_RECIPIENT (only the public key is on
# the server), uploads <archive>.age and <archive>.age.sha256 with rclone to the remote "offsite" (S3 or SFTP, set by
# RCLONE_CONFIG_OFFSITE_* in deploy/offsite.env), reads the uploaded copy back and compares its SHA-256, then deletes
# remote copies older than BACKUP_OFFSITE_RETENTION_DAYS (0: never; the target's own lifecycle rule ages them out, for
# credentials that may not delete). Any failure exits non-zero and deletes nothing; the last
# line on stderr says why.
#
#   offsite.sh <archive.tar.gz>
set -euo pipefail
umask 077

readonly ARCHIVE="${1:?usage: offsite.sh <archive.tar.gz>}"
readonly REMOTE="offsite:${BACKUP_OFFSITE_PATH:?BACKUP_OFFSITE_PATH is not set}"
readonly RETENTION_DAYS="${BACKUP_OFFSITE_RETENTION_DAYS:-30}"
readonly ENCRYPTED_SUFFIX=".age"
readonly CHECKSUM_SUFFIX=".sha256"
readonly ARCHIVE_PATTERN="proteosm-*.tar.gz"
readonly KEEP_FOREVER=0

if [[ -z "${BACKUP_AGE_RECIPIENT:-}" ]]; then
  echo "BACKUP_AGE_RECIPIENT is not set: an archive never leaves the server unencrypted." >&2
  exit 1
fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# SFTP: the server's host key must be known; rclone would otherwise accept any key.
if [[ "${RCLONE_CONFIG_OFFSITE_TYPE:-}" == sftp ]]; then
  if [[ -z "${BACKUP_OFFSITE_KNOWN_HOSTS:-}" ]]; then
    echo "BACKUP_OFFSITE_KNOWN_HOSTS is not set: an SFTP target is used only with its host key." >&2
    exit 1
  fi
  # One line per host key; several keys are joined with a literal \n (an env file holds one line).
  printf '%b\n' "$BACKUP_OFFSITE_KNOWN_HOSTS" > "$work/known_hosts"
  export RCLONE_CONFIG_OFFSITE_KNOWN_HOSTS_FILE="$work/known_hosts"
fi
name="$(basename "$ARCHIVE")$ENCRYPTED_SUFFIX"

age -r "$BACKUP_AGE_RECIPIENT" -o "$work/$name" "$ARCHIVE"
checksum="$(sha256sum "$work/$name" | cut -d ' ' -f 1)"
echo "$checksum  $name" > "$work/$name$CHECKSUM_SUFFIX"

# rclone prints its own errors; the last stderr line becomes the heartbeat error, so each step ends with a plain one.
rclone copyto "$work/$name" "$REMOTE/$name" || { echo "Upload of $name failed (rclone)." >&2; exit 1; }
rclone copyto "$work/$name$CHECKSUM_SUFFIX" "$REMOTE/$name$CHECKSUM_SUFFIX" || { echo "Upload of $name$CHECKSUM_SUFFIX failed (rclone)." >&2; exit 1; }
arrived="$(rclone cat "$REMOTE/$name" | sha256sum | cut -d ' ' -f 1)" || { echo "Reading back $name failed (rclone)." >&2; exit 1; }
if [[ "$arrived" != "$checksum" ]]; then
  echo "The copy of $name on the target differs from the local file (SHA-256)." >&2
  exit 1
fi
echo "Off-server copy written: $REMOTE/$name (SHA-256 $checksum)"

if (( RETENTION_DAYS == KEEP_FOREVER )); then exit 0; fi
rclone delete "$REMOTE" --min-age "${RETENTION_DAYS}d" \
  --include "$ARCHIVE_PATTERN$ENCRYPTED_SUFFIX" --include "$ARCHIVE_PATTERN$ENCRYPTED_SUFFIX$CHECKSUM_SUFFIX" \
  || { echo "Deleting expired copies on the target failed (rclone); the new copy is in place." >&2; exit 1; }
