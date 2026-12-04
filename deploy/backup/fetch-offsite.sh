#!/usr/bin/env bash
# Fetches one off-server copy (ADR-0057): downloads <name>.age and its .sha256 from the remote "offsite", checks the
# SHA-256, and decrypts it with the age private key into <out dir>/<archive>.tar.gz. "latest" takes the newest copy;
# --list prints the copies on the target, newest last. Run by tools/restore-offsite.sh in a one-off backup container.
#
#   fetch-offsite.sh --list
#   fetch-offsite.sh <copy name | latest> <out dir> <age identity file>
set -euo pipefail
umask 077

readonly REMOTE="offsite:${BACKUP_OFFSITE_PATH:?BACKUP_OFFSITE_PATH is not set}"
readonly ENCRYPTED_SUFFIX=".age"
readonly CHECKSUM_SUFFIX=".sha256"
readonly COPY_PATTERN="proteosm-*.tar.gz$ENCRYPTED_SUFFIX"
readonly USAGE="usage: fetch-offsite.sh --list | <copy name | latest> <out dir> <age identity file>"

# SFTP: the server's host key must be known, as in offsite.sh; rclone would otherwise accept any key.
if [[ "${RCLONE_CONFIG_OFFSITE_TYPE:-}" == sftp ]]; then
  if [[ -z "${BACKUP_OFFSITE_KNOWN_HOSTS:-}" ]]; then
    echo "BACKUP_OFFSITE_KNOWN_HOSTS is not set: an SFTP target is used only with its host key." >&2
    exit 1
  fi
  known_hosts="$(mktemp)"
  # One line per host key; several keys are joined with a literal \n (an env file holds one line).
  printf '%b\n' "$BACKUP_OFFSITE_KNOWN_HOSTS" > "$known_hosts"
  export RCLONE_CONFIG_OFFSITE_KNOWN_HOSTS_FILE="$known_hosts"
fi

copies() { rclone lsf "$REMOTE" --files-only --include "$COPY_PATTERN" | sort; }

if [[ "${1:-}" == "--list" ]]; then copies; exit 0; fi
if (( $# != 3 )); then echo "$USAGE" >&2; exit 1; fi
name="$1" out="$2" identity="$3"
if [[ "$name" == latest ]]; then
  name="$(copies | tail -1)"
  if [[ -z "$name" ]]; then echo "No copies on the target ($REMOTE)." >&2; exit 1; fi
fi
if [[ "$name" != *"$ENCRYPTED_SUFFIX" ]]; then name="$name$ENCRYPTED_SUFFIX"; fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
rclone copyto "$REMOTE/$name" "$work/$name"
rclone copyto "$REMOTE/$name$CHECKSUM_SUFFIX" "$work/$name$CHECKSUM_SUFFIX"
(cd "$work" && sha256sum --quiet -c "$name$CHECKSUM_SUFFIX") || { echo "SHA-256 of $name does not match its .sha256 file." >&2; exit 1; }
age -d -i "$identity" -o "$out/${name%"$ENCRYPTED_SUFFIX"}" "$work/$name"
echo "Fetched: ${name%"$ENCRYPTED_SUFFIX"}"
