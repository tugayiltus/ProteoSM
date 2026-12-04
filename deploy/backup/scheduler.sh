#!/usr/bin/env bash
# Runs backup.sh every night at BACKUP_TIME (HH:MM) in TZ (ADR-0025). When BACKUP_OFFSITE_PATH is set, the new archive
# then goes off the server through offsite.sh (ADR-0057). Each outcome is written to worker_heartbeats by report.sh, so
# a failed or missing night reaches /admin/system and the admins' mail. Sourcing this file only defines the functions.
set -euo pipefail

readonly DEFAULT_BACKUP_TIME="02:30"
readonly ARCHIVE_JOB="Backup"
readonly OFFSITE_JOB="BackupOffsite"
readonly WRITTEN_PREFIX="Backup written: "
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
readonly SCRIPT_DIR

# next_run_epoch <now-epoch> <HH:MM>: the first moment strictly after now at HH:MM local time (TZ).
next_run_epoch() {
  local now="$1" at="$2" today candidate
  today="$(date -d "@$now" +%F)"
  candidate="$(date -d "$today $at" +%s)"
  if (( candidate <= now )); then
    candidate="$(date -d "$(date -d "$today + 1 day" +%F) $at" +%s)"
  fi
  echo "$candidate"
}

main() {
  local at="${BACKUP_TIME:-$DEFAULT_BACKUP_TIME}" now next
  while true; do
    now="$(date +%s)"
    next="$(next_run_epoch "$now" "$at")"
    echo "Next backup at $(date -d "@$next" '+%F %H:%M %Z')"
    sleep "$((next - now))"
    run_night || true
  done
}

# report <job> [error]: a failed report must not stop the schedule; the missing heartbeat turns stale and is mailed.
report() {
  bash "$SCRIPT_DIR/report.sh" "$@" || echo "Reporting $1 to the database failed." >&2
}

# run_step <output file> <script> [args]: runs one script with its output in the file and in the container log.
run_step() {
  local output="$1" status=0
  shift
  bash "$@" >"$output" 2>&1 || status=$?
  cat "$output"
  return "$status"
}

# run_night: one nightly run (tools/backup.sh --nightly runs it on demand). Exits non-zero when a step failed.
run_night() {
  local output archive status=0
  output="$(mktemp)"
  if ! run_step "$output" "$SCRIPT_DIR/backup.sh"; then
    echo "Backup FAILED at $(date '+%F %H:%M %Z'); earlier archives are untouched." >&2
    report "$ARCHIVE_JOB" "$(tail -1 "$output")"
    rm -f "$output"
    return 1
  fi
  report "$ARCHIVE_JOB"
  archive="$(sed -n "s/^$WRITTEN_PREFIX//p" "$output")"
  if [[ -n "${BACKUP_OFFSITE_PATH:-}" ]]; then
    if run_step "$output" "$SCRIPT_DIR/offsite.sh" "$archive"; then
      report "$OFFSITE_JOB"
    else
      echo "Off-server copy FAILED at $(date '+%F %H:%M %Z'); the local archive is in place." >&2
      report "$OFFSITE_JOB" "$(tail -1 "$output")"
      status=1
    fi
  fi
  rm -f "$output"
  return "$status"
}

if [[ "${BASH_SOURCE[0]}" == "$0" ]]; then
  main
fi
