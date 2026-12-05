#!/usr/bin/env bash
# Pilot capacity run (backlog spec D): virtual users at 1x/2x/5x of an assumed pilot headcount, an Excel export
# during each level, a burst of simultaneous incidents, then the Worker's mail backlog drain. Writes
# docs/release/capacity.md (machine, data volume, per-level p50/p95/errors, checks, memory and DB connections).
#
#   LOAD_PASSWORD=<pilot password> tools/load-pilot.sh
#
# Runs against the seeded local pilot database (tools/seed-pilot.sh --fresh prints the pilot password once). It starts
# its own Release API and Worker (mail into a temp pickup folder, production job intervals) and stops them at the end.
# Every run adds tickets and comments to the pilot database; re-seed with tools/seed-pilot.sh --fresh to reset.
#
# Environment: LOAD_PASSWORD (required; never stored), LOAD_PILOT_USERS (default 100), LOAD_LEVELS (default 1,2,5),
# LOAD_LEVEL_SECONDS (default 60), LOAD_BURST (default 50), LOAD_DRAIN_TIMEOUT_SECONDS (default 600),
# PROTEOSM_DB_HOST / PROTEOSM_DB_NAME / PROTEOSM_DB_USER, LOAD_DB_POOL_SIZE (default 40, as DB_POOL_SIZE in deploy/compose.yaml).
set -euo pipefail
cd "$(dirname "$0")/.."

readonly DB_HOST="${PROTEOSM_DB_HOST:-localhost}"
readonly DB_NAME="${PROTEOSM_DB_NAME:-proteosm_pilot}"
readonly DB_USER="${PROTEOSM_DB_USER:-proteosm}"
readonly PILOT_DB_PREFIX="proteosm_pilot"
readonly API_PORT=5314
readonly API_URL="http://localhost:$API_PORT"
readonly READY_PATH="/api/v1/auth/csrf"
readonly READY_TIMEOUT_SECONDS=60
readonly API_BIN_DIR="backend/src/ProteoSM.Api/bin/Release/net11.0"
readonly WORKER_BIN_DIR="backend/src/ProteoSM.Worker/bin/Release/net11.0"
readonly WORKER_SETTINGS="backend/src/ProteoSM.Worker/appsettings.json"
readonly LOG_DIR="frontend/e2e-logs"
readonly OUTPUT_FILE="docs/release/capacity.md"
readonly SAMPLE_SECONDS=2
readonly DRAIN_POLL_SECONDS=5
# Enough sign-ins for every virtual user of the largest level within one minute.
readonly LOGIN_PERMIT_LIMIT_PER_MINUTE=10000
readonly KIB_PER_MIB=1024
# Pass criteria (owner decision 2026-12-04): every operation keeps p95 at or under this, and no level has a 5xx.
readonly P95_LIMIT_MS=500

if [[ -z "${LOAD_PASSWORD:-}" ]]; then
  echo "LOAD_PASSWORD is not set (the pilot password printed by tools/seed-pilot.sh)." >&2
  exit 1
fi
if [[ "$DB_NAME" != "$PILOT_DB_PREFIX"* ]]; then
  echo "Refusing to load $DB_NAME: only databases named $PILOT_DB_PREFIX* are used." >&2
  exit 1
fi
if lsof -nP -iTCP:"$API_PORT" -sTCP:LISTEN >/dev/null 2>&1; then
  echo "Port $API_PORT is already in use; stop the process on it first." >&2
  exit 1
fi

export LOAD_PILOT_USERS="${LOAD_PILOT_USERS:-100}"
export LOAD_LEVELS="${LOAD_LEVELS:-1,2,5}"
export LOAD_LEVEL_SECONDS="${LOAD_LEVEL_SECONDS:-60}"
export LOAD_BURST="${LOAD_BURST:-50}"
readonly DRAIN_TIMEOUT_SECONDS="${LOAD_DRAIN_TIMEOUT_SECONDS:-600}"
# Same as BatchDrain.MaxBatchesPerRun: the mail jobs send at most this many batches per run.
readonly MAX_BATCHES_PER_RUN=10
LOAD_TAG="LOAD-$(date +%Y%m%d%H%M%S)"
export LOAD_TAG
export LOAD_BASE_URL="$API_URL"

api_pid=""
worker_pid=""
sampler_pid=""
temp_dir="$(mktemp -d "${TMPDIR:-/tmp}/proteosm-load.XXXXXX")"
cleanup() {
  for pid in "$sampler_pid" "$api_pid" "$worker_pid"; do
    if [[ -n "$pid" ]]; then kill "$pid" 2>/dev/null || true; fi
  done
  wait 2>/dev/null || true
  rm -rf "$temp_dir"
}
trap cleanup EXIT

wait_for() {
  local url="$1"
  for ((second = 0; second < READY_TIMEOUT_SECONDS; second++)); do
    if curl -sf -o /dev/null -H "X-Forwarded-Proto: https" "$url"; then return 0; fi
    sleep 1
  done
  echo "Timed out waiting for $url" >&2
  return 1
}

sql() { psql -h "$DB_HOST" -U "$DB_USER" -d "$DB_NAME" -tAc "$1"; }
worker_setting() { node -e "console.log(require('./$WORKER_SETTINGS').Worker.Jobs['$1'].IntervalSeconds)"; }
pending_mail() { sql "select (select count(*) from notification_outbox where status = 'pending') + (select count(*) from email_deliveries where status = 'pending')"; }
# One outbox event becomes one mail per recipient, so events and mails are reported apart.
pending_events() { sql "select count(*) from notification_outbox where status = 'pending'"; }
pending_deliveries() { sql "select count(*) from email_deliveries where status = 'pending'"; }
pickup_count() { find "$Email__PickupFolder" -type f | wc -l | tr -d ' '; }

mkdir -p "$LOG_DIR"
dotnet build backend/src/ProteoSM.Api -c Release --nologo -v quiet
dotnet build backend/src/ProteoSM.Worker -c Release --nologo -v quiet

# Same pool limit per process as deploy/compose.yaml, so the run measures the production connection behaviour.
export ConnectionStrings__Default="Host=$DB_HOST;Database=$DB_NAME;Username=$DB_USER;Maximum Pool Size=${LOAD_DB_POOL_SIZE:-40}"
export ASPNETCORE_ENVIRONMENT="Development"
export DOTNET_ENVIRONMENT="Development"
export Files__RootPath="$temp_dir/files"
export Email__Mode="Pickup"
export Email__PickupFolder="$temp_dir/pickup"
export Security__LoginPermitLimitPerMinute="$LOGIN_PERMIT_LIMIT_PER_MINUTE"
# Development settings shorten some job intervals; the capacity run uses the production values.
for job in OutboxDispatcher EmailSender SlaMonitor ExportRunner; do
  export "Worker__Jobs__${job}__IntervalSeconds=$(worker_setting "$job")"
done
mkdir -p "$Files__RootPath" "$Email__PickupFolder"

tickets_before="$(sql "select count(*) from tickets")"
assets_before="$(sql "select count(*) from assets")"
mail_before="$(pending_mail)"

# exec keeps $! pointing at the real server process, so kill stops it.
(cd "$API_BIN_DIR" && exec dotnet ProteoSM.Api.dll --urls "$API_URL") >"$LOG_DIR/api-load.log" 2>&1 &
api_pid=$!
(cd "$WORKER_BIN_DIR" && exec dotnet ProteoSM.Worker.dll) >"$LOG_DIR/worker-load.log" 2>&1 &
worker_pid=$!
wait_for "$API_URL$READY_PATH"

samples="$temp_dir/samples.txt"
(
  while true; do
    echo "$(date +%s)000 $(ps -o rss= -p "$api_pid" | tr -d ' ') $(ps -o rss= -p "$worker_pid" | tr -d ' ') $(sql "select count(*) from pg_stat_activity where datname = '$DB_NAME'")"
    sleep "$SAMPLE_SECONDS"
  done
) >"$samples" 2>/dev/null &
sampler_pid=$!

result="$temp_dir/result.txt"
started_at="$(date '+%Y-%m-%d %H:%M %z')"
(cd frontend && node perf/load.ts) >"$result"
cp "$result" "$LOG_DIR/load-result.txt"

# Mail backlog: the time until the Worker has sent everything the seed and the run queued.
drain_started=$SECONDS
mail_after_run="$(pending_mail)"
events_after_run="$(pending_events)"
deliveries_after_run="$(pending_deliveries)"
files_at_drain_start="$(pickup_count)"
drained="no"
while ((SECONDS - drain_started < DRAIN_TIMEOUT_SECONDS)); do
  if [[ "$(pending_mail)" == "0" ]]; then drained="yes"; break; fi
  sleep "$DRAIN_POLL_SECONDS"
done
drain_seconds=$((SECONDS - drain_started))
mail_left="$(pending_mail)"
files_at_drain_end="$(pickup_count)"
kill "$sampler_pid" 2>/dev/null || true
sampler_pid=""

burst_line="$(sed -n 's/^BURST //p' "$result")"
IFS='|' read -r burst_count burst_failed burst_numbers <<<"$burst_line"
burst_list="$(sed "s/[^,][^,]*/'&'/g" <<<"$burst_numbers")"
burst_unique="$(sql "select count(distinct number) from tickets where number in ($burst_list)")"
burst_without_two_sla="$(sql "select count(*) from tickets t where t.number in ($burst_list) and (select count(*) from sla_instances s where s.ticket_id = t.id) <> 2")"
duplicate_deliveries="$(sql "select count(*) from (select outbox_id, recipient_user_id from email_deliveries group by 1, 2 having count(*) > 1) d")"
pickup_files="$files_at_drain_end"
failed_mail="$(sql "select count(*) from email_deliveries where status = 'failed'")"
tickets_after="$(sql "select count(*) from tickets")"
readonly SECONDS_PER_MINUTE=60
# Only the files written during the drain, over the drain time: the files of the load phase are not part of it.
send_rate=$(((files_at_drain_end - files_at_drain_start) * SECONDS_PER_MINUTE / (drain_seconds > 0 ? drain_seconds : 1)))

if [[ "$(uname -s)" == "Darwin" ]]; then
  machine="$(sysctl -n machdep.cpu.brand_string), $(sysctl -n hw.ncpu) logical cores, $(( $(sysctl -n hw.memsize) / 1073741824 )) GiB RAM, macOS $(sw_vers -productVersion)"
else
  machine="$(uname -srm), $(nproc) logical cores"
fi

# Highest API/Worker memory (MiB) and DB connections inside one level's start and end marks.
level_peaks() {
  local start="$1" end="$2"
  awk -v s="$start" -v e="$end" -v k="$KIB_PER_MIB" '$1 >= s && $1 <= e { if ($2 > a) a = $2; if ($3 > w) w = $3; if ($4 > c) c = $4 } END { printf "%d|%d|%d", a / k, w / k, c }' "$samples"
}

slow_operations="$(sed -n 's/^LEVEL //p' "$result" | awk -F'|' -v limit="$P95_LIMIT_MS" '$5 > limit { n++ } END { print n + 0 }')"
server_errors="$(sed -n 's/^TOTAL //p' "$result" | awk -F'|' '{ n += $5 } END { print n + 0 }')"
verdict="passed"
if ((slow_operations > 0 || server_errors > 0)); then verdict="failed"; fi
mkdir -p "$(dirname "$OUTPUT_FILE")"
{
  echo "# Pilot capacity measurement"
  echo
  echo "Run by \`tools/load-pilot.sh\` on $started_at at commit \`$(git rev-parse --short HEAD)\`. Backlog spec D (\`docs/superpowers/specs/2026-11-28-backlog-operations.md\`)."
  echo
  echo "- Target: local Release API and Worker, database \`$DB_NAME\`, all on one machine (no network, no browser rendering)."
  echo "- Machine: $machine."
  echo "- Data before the run: $tickets_before tickets, $assets_before assets, $mail_before mail items (outbox events and mails) waiting to be sent."
  echo "- Assumed pilot: $LOAD_PILOT_USERS users (owner decision 2026-12-04; the real headcount replaces it on the target server). 15% act as IT staff, 85% as employees."
  echo "- Each virtual user repeats one operation, then waits 1–4 s. Each level runs $LOAD_LEVEL_SECONDS s. Seeded accounts are shared, so several virtual users can sign in as the same person."
  echo "- Times are wall-clock milliseconds from request to the last byte of the body. Errors count every answer of 400 or more."
  echo "- Pass criteria: p95 at or under $P95_LIMIT_MS ms for every operation and no 5xx at any level. Result: **$verdict** ($slow_operations operations over the limit, $server_errors 5xx)."
  echo
  echo "## Load levels"
  echo
  echo "| Level | Virtual users | Requests | Requests/s | 5xx | 4xx | Excel export during the level (ms) | API memory peak (MiB) | Worker memory peak (MiB) | DB connections peak |"
  echo "|---|---|---|---|---|---|---|---|---|---|"
  while IFS='|' read -r level users requests rate server client; do
    export_line="$(sed -n "s/^EXPORT $level|//p" "$result")"
    start="$(sed -n "s/^MARK $level start //p" "$result")"
    end="$(sed -n "s/^MARK $level end //p" "$result")"
    IFS='|' read -r api_mib worker_mib connections <<<"$(level_peaks "$start" "$end")"
    echo "| $level | $users | $requests | $rate | $server | $client | ${export_line%%|*} (HTTP ${export_line##*|}) | $api_mib | $worker_mib | $connections |"
  done < <(sed -n 's/^TOTAL //p' "$result")
  echo
  echo "## Operations per level"
  echo
  echo "| Level | Operation | Requests | p50 (ms) | p95 (ms) | Errors |"
  echo "|---|---|---|---|---|---|"
  sed -n 's/^LEVEL //p' "$result" | awk -F'|' '{ printf "| %s | %s | %s | %s | %s | %s |\n", $1, $2, $3, $4, $5, $6 }'
  echo
  echo "## Checks"
  echo
  echo "- Burst: $burst_count employees created an incident at the same moment; $burst_failed failed; $burst_unique distinct numbers; $burst_without_two_sla tickets without exactly two SLA instances."
  echo "- Mail backlog: $mail_after_run items waiting after the load ($events_after_run outbox events, each one mail per recipient, and $deliveries_after_run mails); drained: $drained after $drain_seconds s, $mail_left still waiting (timeout $DRAIN_TIMEOUT_SECONDS s, production job intervals); $pickup_files mail files written; $failed_mail deliveries failed; $duplicate_deliveries duplicate deliveries per event and recipient."
  echo "- Mail send rate while draining: about $send_rate mails per minute, $((files_at_drain_end - files_at_drain_start)) mail files in $drain_seconds s (EmailSender batch and interval from \`$WORKER_SETTINGS\`; ceiling: batch x $MAX_BATCHES_PER_RUN batches per run)."
  echo "- Tickets: $tickets_before before, $tickets_after after the run."
  echo
  echo "## Not covered yet"
  echo
  echo "- The real target server and the real headcount (re-run there; spec D)."
  echo "- ExportRunner with 100,000 rows and a CSV commit of 5,000 rows during load (\`tools/perf-measure.sh\` times them alone)."
  echo "- The SLA monitor cycle time with a large open set."
} >"$OUTPUT_FILE"
echo "Wrote $OUTPUT_FILE"
