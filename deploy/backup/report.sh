#!/usr/bin/env bash
# Writes one backup outcome into worker_heartbeats (ADR-0057), so /admin/system, the health endpoint and the Worker's
# BackupMonitor (backup_failed mail to the admins) see it. An empty error means success.
#
#   report.sh <Backup|BackupOffsite> [error text]
set -euo pipefail

readonly JOB="${1:?usage: report.sh <Backup|BackupOffsite> [error text]}"
readonly ERROR_TEXT="${2:-}"
readonly INSTANCE="backup"
# worker_heartbeats.last_error is varchar(2000).
readonly ERROR_MAX_LENGTH=2000

psql -Xq -v ON_ERROR_STOP=1 -v job="$JOB" -v instance="$INSTANCE" -v error="${ERROR_TEXT:0:$ERROR_MAX_LENGTH}" <<'SQL'
INSERT INTO worker_heartbeats (id, job, instance, last_run_at, last_error)
VALUES (gen_random_uuid(), :'job', :'instance', now(), NULLIF(:'error', ''))
ON CONFLICT (job, instance) DO UPDATE SET last_run_at = EXCLUDED.last_run_at, last_error = EXCLUDED.last_error;
SQL
