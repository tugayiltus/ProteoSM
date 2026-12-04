#!/usr/bin/env bash
# Restores this stack from an off-server copy (ADR-0057). Downloads the copy through the backup image and the settings
# in deploy/.env.offsite, checks its SHA-256, decrypts it with the age private key (kept off the server; see
# tools/backup-key.sh), then hands the archive to tools/restore.sh with the remaining options. The decrypted archive
# holds the database and the Data Protection keys: it lives in an owner-only folder under tmp/ and is deleted at the end.
#
#   tools/restore-offsite.sh --list
#   tools/restore-offsite.sh <copy name | latest> --identity <age key file> [--force] [--no-safety-backup]
set -euo pipefail
cd "$(dirname "$0")/.."

readonly USAGE="usage: tools/restore-offsite.sh --list | <copy name | latest> --identity <age key file> [--force] [--no-safety-backup]"
readonly FETCHED_PREFIX="Fetched: "

fetch() { tools/compose.sh run --rm --no-deps -T --entrypoint bash "$@"; }

if [[ "${1:-}" == "--list" ]]; then fetch backup /backup/fetch-offsite.sh --list; exit 0; fi

copy="" identity="" restore_options=()
while (( $# > 0 )); do
  case "$1" in
    --identity) identity="${2:-}"; shift ;;
    --force | --no-safety-backup) restore_options+=("$1") ;;
    -*) echo "$USAGE" >&2; exit 1 ;;
    *) if [[ -n "$copy" ]]; then echo "$USAGE" >&2; exit 1; fi; copy="$1" ;;
  esac
  shift
done
if [[ -z "$copy" || -z "$identity" ]]; then echo "$USAGE" >&2; exit 1; fi
if [[ ! -f "$identity" ]]; then echo "No age key file at $identity." >&2; exit 1; fi
identity="$(cd "$(dirname "$identity")" && pwd)/$(basename "$identity")"

# Under the repository (git-ignored tmp/): Docker on macOS (Colima) shares only the home folder with containers.
mkdir -p tmp
work="$(mktemp -d "$PWD/tmp/restore-offsite.XXXXXX")"
chmod 700 "$work"
trap 'rm -rf "$work"' EXIT

output="$(fetch -v "$work:/fetched" -v "$identity:/identity:ro" backup /backup/fetch-offsite.sh "$copy" /fetched /identity)"
echo "$output"
archive="$(sed -n "s/^$FETCHED_PREFIX//p" <<<"$output")"
if [[ -z "$archive" || ! -f "$work/$archive" ]]; then echo "The copy was not fetched; nothing was restored." >&2; exit 1; fi

tools/restore.sh "$work/$archive" ${restore_options[@]+"${restore_options[@]}"}
