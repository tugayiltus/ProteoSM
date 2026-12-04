#!/usr/bin/env bash
# Makes the age key pair for off-server backup copies (ADR-0057). Run it on an administrator's machine, not on the
# server: the private key goes into <key file> (owner-only, refused if it exists) and must be stored off the server
# (password manager or a printed copy in a safe); the public key it prints goes into BACKUP_AGE_RECIPIENT in
# deploy/.env.offsite on the server. Uses age-keygen when installed, otherwise the proteosm-backup image.
#
#   tools/backup-key.sh <key file>
set -euo pipefail
cd "$(dirname "$0")/.."

readonly USAGE="usage: tools/backup-key.sh <key file>"
readonly PUBLIC_KEY_PREFIX="# public key: "

key_file="${1:-}"
if [[ -z "$key_file" || $# -ne 1 ]]; then echo "$USAGE" >&2; exit 1; fi
if [[ -e "$key_file" ]]; then echo "Refused: $key_file exists; a new pair would orphan the copies made for the old one." >&2; exit 1; fi

umask 077
if command -v age-keygen >/dev/null 2>&1; then
  age-keygen -o "$key_file" 2>/dev/null
else
  docker run --rm --entrypoint age-keygen proteosm-backup:latest > "$key_file"
fi
chmod 600 "$key_file"
public_key="$(sed -n "s/^$PUBLIC_KEY_PREFIX//p" "$key_file")"
if [[ -z "$public_key" ]]; then echo "No public key in $key_file." >&2; exit 1; fi

echo "Private key written to $key_file. Store it off the server; without it no off-server copy can be restored."
echo "On the server, in deploy/.env.offsite:"
echo "BACKUP_AGE_RECIPIENT=$public_key"
