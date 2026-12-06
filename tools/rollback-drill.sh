#!/usr/bin/env bash
# Rollback drill (docs/operations.md, "Rollback"; backlog Operations B): on one throw-away stack only, never a real stack
# or its volumes.
#   1. The stack runs the images of release N-1 (a git worktree; it builds proteosm-api/proteosm-worker there when they
#      are missing), gets pilot data and the restore-drill data; its own tools/backup.sh writes the pre-update archive.
#   2. Update: the N image runs migrate on that database.
#   3. Code rollback: the N-1 images start on the N schema; tools/lib/proteosm_drill.py check must pass.
#   4. Data rollback: the N-1 checkout's tools/restore.sh --force restores the pre-update archive; the checks run again.
# The migrations added between N-1 and N are scanned for destructive steps (drop, rename, alter). A destructive step
# means "old image incompatible": the rollback is restore-only (expand/contract rule, advisory).
# Run before a release, not on every PR (cost). The API is checked through nginx of the drill stack.
# Writes docs/release/rollback-drill.md. Needs Docker and a certificate pair in deploy/certs/
# (tools/gen-self-signed-cert.sh).
#
#   tools/rollback-drill.sh [git ref of N-1]   (default: the parent of the newest migration commit)
set -euo pipefail
export PYTHONDONTWRITEBYTECODE=1
cd "$(dirname "$0")/.."

readonly USAGE="usage: tools/rollback-drill.sh [git ref of N-1]"
if (( $# > 1 )); then echo "$USAGE" >&2; exit 1; fi
readonly MIGRATIONS_DIR="backend/src/ProteoSM.Infrastructure/Persistence/Migrations"
readonly OLD_REF="${1:-$(git log -1 --format=%H -- "$MIGRATIONS_DIR")^}"
readonly PROJECT="proteosm-rollback-drill"
readonly HTTPS_PORT=9448
readonly HTTP_PORT=9085
readonly SUBNET="172.29.6.0/24"
readonly READY_TIMEOUT_SECONDS=240
readonly ADMIN_EMAIL="rollback-admin@example.com"
readonly TEMP_PASSWORD_PREFIX="Temporary password (shown once): "
readonly PILOT_SCALE="0.2"
readonly REPORT="docs/release/rollback-drill.md"
readonly LATEST_TAG="latest"
# EF Core migration builder calls in Up() that remove or change what the old code reads or writes. Raw SQL counts only
# when it drops, alters, renames or deletes; a backfill UPDATE keeps the old code working.
readonly DESTRUCTIVE_PATTERN='migrationBuilder\.(DropColumn|DropTable|RenameColumn|RenameTable|AlterColumn|DropIndex|DropForeignKey)\(|migrationBuilder\.Sql\(.*\b(DROP|ALTER|RENAME|DELETE|TRUNCATE)\b'

for file in deploy/certs/proteosm.crt deploy/certs/proteosm.key; do
  if [[ ! -f "$file" ]]; then echo "Missing $file (tools/gen-self-signed-cert.sh for a test host)" >&2; exit 1; fi
done
if [[ -n "$(git status --porcelain)" ]]; then echo "Commit or stash changes first: image N is tagged with HEAD" >&2; exit 1; fi

mkdir -p tmp
work="$(mktemp -d "$PWD/tmp/rollback-drill.XXXXXX")"
worktree="$work/old"
failures=0
results=()
new_tag="$(git rev-parse --short HEAD)"
old_tag="$(git rev-parse --short "$OLD_REF")"

# The stack always uses the N-1 checkout's compose file and scripts; only the image tag changes.
stack() { local tag="$1"; shift; (cd "$worktree" && COMPOSE_PROJECT_NAME="$PROJECT" PROTEOSM_ENV_FILE="$work/drill.env" PROTEOSM_VERSION="$tag" tools/compose.sh "$@"); }
old() { stack "$old_tag" "$@"; }
teardown() {
  if [[ -d "$worktree" ]]; then
    old down -v --remove-orphans >/dev/null 2>&1 || true
    git worktree remove --force "$worktree" >/dev/null 2>&1 || true
  fi
  rm -rf "$work"
}
trap teardown EXIT

record() {
  local check="$1" expected="$2" actual="$3" result="pass"
  if [[ "$expected" != "$actual" ]]; then result="FAIL"; failures=$((failures + 1)); fi
  results+=("| $check | $expected | $actual | $result |")
  echo "$result: $check (expected $expected, got $actual)"
}
wait_healthy() {
  for ((second = 0; second < READY_TIMEOUT_SECONDS; second++)); do
    if old ps api --format '{{.Status}}' 2>/dev/null | grep -q '(healthy)'; then return 0; fi
    sleep 1
  done
  return 1
}
# Runs the seeded-data checks; records how many of them failed.
run_checks() {
  local label="$1" code=0 failed
  python3 tools/lib/proteosm_drill.py check "https://localhost:$HTTPS_PORT" "$work/state.json" > "$work/$label.jsonl" || code=$?
  failed="$(python3 -c 'import json,sys; print(sum(1 for l in open(sys.argv[1]) if l.strip() and not json.loads(l)["ok"]))' "$work/$label.jsonl")"
  record "$label: seeded-data checks pass (failed checks)" "0" "$failed"
  record "$label: check script exit code" "0" "$code"
}
build_images() {
  local dir="$1" tag="$2"
  local image missing=false
  # Since ADR-0057 the build also makes proteosm-backup; an N-1 worktree from before it builds only the first two.
  for image in proteosm-api proteosm-worker; do docker image inspect "$image:$tag" >/dev/null 2>&1 || missing=true; done
  if [[ "$dir" == "$PWD" ]]; then docker image inspect "proteosm-backup:$tag" >/dev/null 2>&1 || missing=true; fi
  if [[ "$missing" == true ]]; then
    (cd "$dir" && tools/docker-build.sh) >"$work/build-$tag.log" 2>&1 || { tail -20 "$work/build-$tag.log" >&2; exit 1; }
  fi
}

echo "== Images: N-1 $old_tag, N $new_tag"
git worktree add --detach "$worktree" "$OLD_REF" >/dev/null 2>&1
build_images "$worktree" "$old_tag"
build_images "$PWD" "$new_tag"
# An N-1 build also moves "latest"; it must name N again.
for image in proteosm-api proteosm-worker proteosm-backup; do docker tag "$image:$new_tag" "$image:$LATEST_TAG"; done

# Plain strings, not arrays: macOS bash 3.2 has no mapfile and fails on empty arrays under set -u.
added="$(comm -13 <(git ls-tree --name-only "$OLD_REF" "$MIGRATIONS_DIR/" | sort) <(git ls-tree --name-only HEAD "$MIGRATIONS_DIR/" | sort) | grep -v -e '\.Designer\.cs$' -e 'ModelSnapshot\.cs$' || true)"
added_count=0
destructive=""
while IFS= read -r file; do
  [[ -z "$file" ]] && continue
  added_count=$((added_count + 1))
  # Only the Up() body: Down() undoes the migration and always drops what Up() added.
  if awk '/void Up\(/{up=1} /void Down\(/{up=0} up' "$file" | grep -Eiq "$DESTRUCTIVE_PATTERN"; then destructive="${destructive:+$destructive }$(basename "$file")"; fi
done <<< "$added"
if [[ -z "$destructive" ]]; then compatibility="expand-only"; else compatibility="old image incompatible"; fi
echo "Migrations added: $added_count; destructive: ${destructive:-none}"

echo "== 1. N-1 stack ($old_tag) with data"
mkdir -p "$worktree/deploy/certs"
cp deploy/certs/proteosm.crt deploy/certs/proteosm.key "$worktree/deploy/certs/"
sed -e "s/^POSTGRES_PASSWORD=.*/POSTGRES_PASSWORD=drill-$(openssl rand -hex 12)/" \
    -e "s#^PUBLIC_BASE_URL=.*#PUBLIC_BASE_URL=https://localhost:$HTTPS_PORT#" \
    -e "s/^HTTPS_PORT=.*/HTTPS_PORT=$HTTPS_PORT/" -e "s/^HTTP_PORT=.*/HTTP_PORT=$HTTP_PORT/" \
    -e "s#^PROTEOSM_SUBNET=.*#PROTEOSM_SUBNET=$SUBNET#" -e "s/^EMAIL_MODE=.*/EMAIL_MODE=Pickup/" \
    -e "s/^BACKUP_HOST_DIR=.*/BACKUP_HOST_DIR=/" -e "s/^# \(PROTEOSM_DEPLOYMENT=pilot\)/\1/" \
    -e "s/^FILE_SCAN_MODE=.*/FILE_SCAN_MODE=None/" -e "/^COMPOSE_PROFILES=/d" \
    "$worktree/deploy/.env.example" > "$work/drill.env"
old up -d >/dev/null 2>&1
wait_healthy || { echo "The N-1 stack did not become healthy" >&2; exit 1; }
temporary="$(old run --rm -T api setup-admin --email "$ADMIN_EMAIL" --first-name Rollback --last-name Admin 2>/dev/null | sed -n "s/^${TEMP_PASSWORD_PREFIX}//p")"
# The seed command directly: the compose environment also sets DOTNET_ENVIRONMENT=Production, so both names are set.
old run --rm -T -e ASPNETCORE_ENVIRONMENT=Pilot -e DOTNET_ENVIRONMENT=Pilot api seed-pilot --scale "$PILOT_SCALE" >"$work/pilot.log" 2>&1 \
  || { tail -20 "$work/pilot.log" >&2; exit 1; }
python3 tools/lib/proteosm_drill.py seed "https://localhost:$HTTPS_PORT" "$work/state.json" "$ADMIN_EMAIL" "$temporary"
run_checks "N-1 before the update"
archive_path="$(cd "$worktree" && COMPOSE_PROJECT_NAME="$PROJECT" PROTEOSM_ENV_FILE="$work/drill.env" PROTEOSM_VERSION="$old_tag" tools/backup.sh | sed -n 's/^Backup written: //p')"
mkdir -p "$work/archives"
old cp "backup:$archive_path" "$work/archives/" >/dev/null 2>&1
archive="$work/archives/$(basename "$archive_path")"
record "pre-update archive written" "yes" "$([[ -s "$archive" ]] && echo yes || echo no)"

echo "== 2. Update: N migrate"
old stop api worker >/dev/null 2>&1
started=$SECONDS
code=0
stack "$new_tag" run --rm -T api migrate >"$work/migrate.log" 2>&1 || code=$?
migrate_seconds=$((SECONDS - started))
record "N migrate on the N-1 database (exit code)" "0" "$code"

echo "== 3. Code rollback: N-1 images on the N schema"
old up -d >/dev/null 2>&1
if wait_healthy; then healthy=healthy; else healthy="not healthy"; fi
if [[ "$compatibility" == "expand-only" ]]; then
  record "N-1 API healthy on the N schema" "healthy" "$healthy"
  run_checks "N-1 on the N schema"
else
  # Expected to break: record what happened, but the restore below is the rollback path.
  results+=("| N-1 API on the N schema (destructive migrations: $destructive) | restore-only | $healthy | note |")
  echo "note: destructive migrations ($destructive); N-1 on the N schema is $healthy"
fi

echo "== 4. Data rollback: restore the pre-update archive with N-1"
started=$SECONDS
code=0
(cd "$worktree" && COMPOSE_PROJECT_NAME="$PROJECT" PROTEOSM_ENV_FILE="$work/drill.env" PROTEOSM_VERSION="$old_tag" tools/restore.sh "$archive" --force) >"$work/restore.log" 2>&1 || code=$?
restore_seconds=$((SECONDS - started))
record "N-1 tools/restore.sh --force of the pre-update archive (exit code)" "0" "$code"
if wait_healthy; then healthy=healthy; else healthy="not healthy"; fi
record "N-1 API healthy after the restore" "healthy" "$healthy"
run_checks "N-1 after the restore"

mkdir -p "$(dirname "$REPORT")"
{
  echo "# Rollback drill"
  echo
  echo "Run by \`tools/rollback-drill.sh\` on $(date -u +%Y-%m-%dT%H:%M:%SZ): N-1 \`$OLD_REF\` (images \`proteosm-*:$old_tag\`), N \`$new_tag\`. Procedure: \`docs/operations.md\`, \"Rollback\". Throw-away Compose project \`$PROJECT\`, removed at the end."
  echo
  echo "Steps: (1) N-1 stack, \`setup-admin\`, \`seed-pilot --scale $PILOT_SCALE\` (Pilot environment), \`tools/lib/proteosm_drill.py seed\`, N-1 \`tools/backup.sh\`; (2) N \`migrate\` with API and Worker stopped; (3) N-1 images start on the N schema; (4) N-1 \`tools/restore.sh --force\` of the pre-update archive."
  echo
  echo "## Migrations between N-1 and N"
  echo
  echo "Added: $added_count. Destructive (\`DropColumn\`, \`DropTable\`, \`Rename*\`, \`AlterColumn\`, \`DropIndex\`, \`DropForeignKey\`, raw \`Sql\` with \`DROP\`/\`ALTER\`/\`RENAME\`/\`DELETE\`/\`TRUNCATE\`, in \`Up()\` only): ${destructive:-none}."
  echo "Compatibility: **$compatibility**. $([[ "$compatibility" == "expand-only" ]] && echo "A code-only rollback (start the N-1 images) is possible." || echo "Rollback is restore-only: restore the pre-update archive with N-1.")"
  echo
  echo "Times: N migrate ${migrate_seconds} s; N-1 restore (with safety backup, migrate and health wait) ${restore_seconds} s."
  echo
  echo "## Checks"
  echo
  echo "| Check | Expected | Actual | Result |"
  echo "|---|---|---|---|"
  printf '%s\n' "${results[@]}"
  echo
  if [[ "$failures" -eq 0 ]]; then echo "Result: **all checks passed**."; else echo "Result: **$failures check(s) failed**."; fi
} > "$REPORT"
echo "Report: $REPORT"
if [[ "$failures" -gt 0 ]]; then exit 1; fi
echo "Rollback drill passed"
