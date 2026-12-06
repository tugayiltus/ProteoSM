#!/usr/bin/env bash
# Off-server backup drill (ADR-0057), run before a release. Self-contained: a throw-away Compose project with an S3
# server (Versity S3 Gateway) and an SFTP container beside it; never touches the production stack, its volumes or deploy/.env.offsite.
# Per target: the nightly run (tools/backup.sh --nightly) encrypts and uploads the archive, reports both jobs to
# worker_heartbeats, deletes an expired copy; the copy on the target is age-encrypted and decrypts to the same bytes.
# S3 also restores the stack from the copy (tools/restore-offsite.sh) and refuses another key and a changed copy.
# Failures land in worker_heartbeats as errors (wrong secret, wrong host key, no public key, no host key).
# Needs Docker and the images from tools/docker-build.sh. Writes docs/release/offsite-drill.md.
set -euo pipefail
cd "$(dirname "$0")/.."

readonly PROJECT="proteosm-offsite-drill"
readonly HTTPS_PORT=9449
readonly HTTP_PORT=9086
readonly SUBNET="172.29.7.0/24"
readonly REPORT="docs/release/offsite-drill.md"
readonly IMAGES=(proteosm-api proteosm-worker proteosm-backup)
# MinIO no longer publishes public images; the Versity gateway checks keys like S3 does.
readonly S3_IMAGE="versity/versitygw:latest"
readonly SFTP_IMAGE="atmoz/sftp:latest"
readonly S3_NAME="$PROJECT-s3"
readonly SFTP_NAME="$PROJECT-sftp"
readonly S3_PORT=7070
readonly DRILL_USER="drill"
readonly SFTP_UID=1001
readonly S3_PATH="proteosm-drill/nightly"
readonly SFTP_PATH="upload/nightly"
readonly RETENTION_DAYS=30
readonly EXPIRED_DAYS=40
readonly EXPIRED_COPY="proteosm-20000101-000000.tar.gz.age"
readonly MARKER_JOB="OffsiteDrillMarker"
readonly AGE_HEADER="age-encryption.org/v1"
readonly READY_TIMEOUT_SECONDS=120
readonly RECIPIENT_PREFIX="BACKUP_AGE_RECIPIENT="
# Inside the backup container: the SFTP host key for rclone calls made outside offsite.sh and fetch-offsite.sh.
# Variables written \$NAME below expand in the container, not here.
readonly RCLONE_SETUP="if [[ -n \"\${BACKUP_OFFSITE_KNOWN_HOSTS:-}\" ]]; then printf '%b\\n' \"\$BACKUP_OFFSITE_KNOWN_HOSTS\" > /tmp/known_hosts; export RCLONE_CONFIG_OFFSITE_KNOWN_HOSTS_FILE=/tmp/known_hosts; fi; "

for image in "${IMAGES[@]}"; do
  if ! docker image inspect "$image:latest" >/dev/null 2>&1; then echo "Missing $image:latest: run tools/docker-build.sh first." >&2; exit 1; fi
done
if [[ ! -f deploy/certs/proteosm.crt || ! -f deploy/certs/proteosm.key ]]; then tools/gen-self-signed-cert.sh localhost; fi

# Under the repository (git-ignored tmp/): Docker on macOS (Colima) shares only the home folder with containers.
mkdir -p tmp
work="$(mktemp -d "$PWD/tmp/offsite-drill.XXXXXX")"
chmod 700 "$work"
mkdir "$work/fetched"
failures=0
results=()

export COMPOSE_PROJECT_NAME="$PROJECT"
export PROTEOSM_ENV_FILE="$work/drill.env"
export PROTEOSM_OFFSITE_ENV_FILE="$work/offsite.env"
export PROTEOSM_VERSION="latest"
stack() { tools/compose.sh "$@"; }
sql() { stack exec -T postgres psql -U proteosm -d proteosm -XtAc "$1"; }
remote() { stack exec -T backup bash -c "$RCLONE_SETUP$1"; }
# fetch <copy> <key file name in $work>: prints the SHA-256 of the decrypted archive; exits non-zero when refused.
fetch() {
  stack run --rm --no-deps -T -v "$work:/drill" --entrypoint bash backup -c \
    "rm -f /drill/fetched/* && bash /backup/fetch-offsite.sh '$1' /drill/fetched '/drill/$2' >/dev/null && sha256sum /drill/fetched/* | cut -d ' ' -f 1"
}

teardown() {
  docker rm -f "$S3_NAME" "$SFTP_NAME" >/dev/null 2>&1 || true
  stack --profile restore down -v --remove-orphans >/dev/null 2>&1 || true
  rm -rf "$work"
}
trap teardown EXIT

record() {
  local check="$1" expected="$2" actual="$3" result="pass"
  if [[ "$expected" != "$actual" ]]; then result="FAIL"; failures=$((failures + 1)); fi
  results+=("| $check | $expected | $actual | $result |")
  echo "$result: $check (expected $expected, got $actual)"
}
exit_of() { local code=0; "$@" >"$work/last.log" 2>&1 || code=$?; echo "$code"; }
refused() { if "$@" >"$work/last.log" 2>&1; then echo "accepted"; else echo "refused"; fi; }
heartbeats() { sql "SELECT string_agg(job || '=' || CASE WHEN last_error IS NULL THEN 'ok' ELSE 'error' END, ' ' ORDER BY job) FROM worker_heartbeats WHERE instance = 'backup'"; }
offsite_error() { sql "SELECT split_part(coalesce(last_error, ''), ':', 1) FROM worker_heartbeats WHERE job = 'BackupOffsite' AND instance = 'backup'"; }
# use_target <settings file>: the backup container reads its env_file when it is created.
use_target() {
  cp "$1" "$work/offsite.env"
  stack up -d --no-deps --force-recreate backup >/dev/null 2>&1
}
wait_remote() {
  for ((second = 0; second < READY_TIMEOUT_SECONDS; second++)); do
    if remote "rclone mkdir --contimeout 5s --low-level-retries 1 \"offsite:\$BACKUP_OFFSITE_PATH\"" >/dev/null 2>&1; then return 0; fi
    sleep 1
  done
  echo "The target did not answer within $READY_TIMEOUT_SECONDS s." >&2
  exit 1
}
place_expired_copy() {
  remote "f=\"\$(mktemp -d)/$EXPIRED_COPY\"; echo expired > \"\$f\"; touch -d '$EXPIRED_DAYS days ago' \"\$f\"; rclone copyto \"\$f\" \"offsite:\$BACKUP_OFFSITE_PATH/$EXPIRED_COPY\"" >/dev/null
}
newest_archive() { stack exec -T backup bash -c "basename \"\$(ls -t /backups/proteosm-*.tar.gz | head -1)\""; }

# The nightly run on a working target: report, encryption, retention, same bytes after decryption.
check_target() {
  local label="$1" archive copies header local_sha fetched_sha
  wait_remote
  place_expired_copy
  record "$label: nightly run exit code" "0" "$(exit_of tools/backup.sh --nightly)"
  record "$label: both jobs reported without error" "Backup=ok BackupOffsite=ok" "$(heartbeats)"
  archive="$(newest_archive)"
  copies="$(stack exec -T backup bash /backup/fetch-offsite.sh --list | tr '\n' ' ' | sed 's/ $//')"
  record "$label: copies on the target (expired copy deleted)" "$archive.age" "$copies"
  header="$(remote "rclone cat \"offsite:\$BACKUP_OFFSITE_PATH/$archive.age\" | head -1")"
  record "$label: the copy is age-encrypted" "$AGE_HEADER" "$header"
  local_sha="$(stack exec -T backup sha256sum "/backups/$archive" | cut -d ' ' -f 1)"
  fetched_sha="$(fetch latest age.key || echo "fetch failed")"
  record "$label: decrypted copy has the archive's SHA-256" "$local_sha" "$fetched_sha"
}

echo "== Stack"
sed -e "s/^POSTGRES_PASSWORD=.*/POSTGRES_PASSWORD=drill-$(openssl rand -hex 12)/" \
    -e "s#^PUBLIC_BASE_URL=.*#PUBLIC_BASE_URL=https://localhost:$HTTPS_PORT#" \
    -e "s/^HTTPS_PORT=.*/HTTPS_PORT=$HTTPS_PORT/" \
    -e "s/^HTTP_PORT=.*/HTTP_PORT=$HTTP_PORT/" \
    -e "s#^PROTEOSM_SUBNET=.*#PROTEOSM_SUBNET=$SUBNET#" \
    -e "s/^EMAIL_MODE=.*/EMAIL_MODE=Pickup/" \
    -e "s/^FILE_SCAN_MODE=.*/FILE_SCAN_MODE=None/" -e "/^COMPOSE_PROFILES=/d" \
    -e "s/^BACKUP_HOST_DIR=.*/BACKUP_HOST_DIR=/" \
    deploy/.env.example > "$work/drill.env"
: > "$work/offsite.env"
stack up -d --wait postgres >/dev/null
stack run --rm -T migrate >"$work/migrate.log" 2>&1 || { tail -20 "$work/migrate.log" >&2; exit 1; }
network="${PROJECT}_default"

echo "== Keys"
recipient="$(tools/backup-key.sh "$work/age.key" | sed -n "s/^$RECIPIENT_PREFIX//p")"
tools/backup-key.sh "$work/wrong.key" >/dev/null
record "tools/backup-key.sh writes an owner-only key file" "600" "$(stat -c '%a' "$work/age.key" 2>/dev/null || stat -f '%Lp' "$work/age.key")"
ssh-keygen -q -t ed25519 -N '' -C drill -f "$work/sftp_key"
ssh-keygen -q -t ed25519 -N '' -C other-host -f "$work/other_host_key"
s3_secret="$(openssl rand -hex 16)"

echo "== Targets"
docker run -d --name "$S3_NAME" --network "$network" --tmpfs /data -e "ROOT_ACCESS_KEY=$DRILL_USER" -e "ROOT_SECRET_KEY=$s3_secret" \
  "$S3_IMAGE" posix /data >/dev/null
docker run -d --name "$SFTP_NAME" --network "$network" -v "$work/sftp_key.pub:/home/$DRILL_USER/.ssh/keys/drill.pub:ro" \
  "$SFTP_IMAGE" "$DRILL_USER::$SFTP_UID:$SFTP_UID:upload" >/dev/null
host_key=""
for ((second = 0; second < READY_TIMEOUT_SECONDS; second++)); do
  # Every host key: the server may offer any of them, and rclone does not prefer the one it knows.
  host_key="$(docker exec "$SFTP_NAME" sh -c 'cat /etc/ssh/ssh_host_ed25519_key.pub /etc/ssh/ssh_host_rsa_key.pub' 2>/dev/null | awk -v host="$SFTP_NAME" '{ printf "%s%s %s %s", (NR > 1 ? "\\n" : ""), host, $1, $2 }' || true)"
  if [[ "$host_key" != *'\n'* ]]; then host_key=""; fi
  if [[ -n "$host_key" ]]; then break; fi
  sleep 1
done
if [[ -z "$host_key" ]]; then echo "The SFTP container did not create its host key." >&2; exit 1; fi

pem() { awk '{ printf "%s\\n", $0 }' "$1"; }
cat > "$work/s3.env" <<EOF
BACKUP_AGE_RECIPIENT=$recipient
BACKUP_OFFSITE_PATH=$S3_PATH
BACKUP_OFFSITE_RETENTION_DAYS=$RETENTION_DAYS
RCLONE_CONFIG_OFFSITE_TYPE=s3
RCLONE_CONFIG_OFFSITE_PROVIDER=Other
RCLONE_CONFIG_OFFSITE_ENDPOINT=http://$S3_NAME:$S3_PORT
RCLONE_CONFIG_OFFSITE_ACCESS_KEY_ID=$DRILL_USER
RCLONE_CONFIG_OFFSITE_SECRET_ACCESS_KEY=$s3_secret
EOF
cat > "$work/sftp.env" <<EOF
BACKUP_AGE_RECIPIENT=$recipient
BACKUP_OFFSITE_PATH=$SFTP_PATH
BACKUP_OFFSITE_RETENTION_DAYS=$RETENTION_DAYS
RCLONE_CONFIG_OFFSITE_TYPE=sftp
RCLONE_CONFIG_OFFSITE_HOST=$SFTP_NAME
RCLONE_CONFIG_OFFSITE_USER=$DRILL_USER
RCLONE_CONFIG_OFFSITE_SHELL_TYPE=none
RCLONE_CONFIG_OFFSITE_KEY_PEM=$(pem "$work/sftp_key")
BACKUP_OFFSITE_KNOWN_HOSTS=$host_key
EOF

echo "== S3"
use_target "$work/s3.env"
sql "INSERT INTO worker_heartbeats (id, job, instance, last_run_at) VALUES (gen_random_uuid(), '$MARKER_JOB', 'drill', now())" >/dev/null
check_target "S3"
sql "DELETE FROM worker_heartbeats WHERE job = '$MARKER_JOB'" >/dev/null
restore_started=$SECONDS
record "S3: tools/restore-offsite.sh latest --force exit code" "0" \
  "$(exit_of tools/restore-offsite.sh latest --identity "$work/age.key" --force --no-safety-backup)"
restore_seconds=$((SECONDS - restore_started))
record "S3: restored database has the row written before the backup" "1" "$(sql "SELECT count(*) FROM worker_heartbeats WHERE job = '$MARKER_JOB'")"
use_target "$work/s3.env"
record "S3: fetch with another age key" "refused" "$(refused fetch latest wrong.key)"
copy="$(stack exec -T backup bash /backup/fetch-offsite.sh --list | tail -1)"
remote "echo changed | rclone rcat \"offsite:\$BACKUP_OFFSITE_PATH/$copy\"" >/dev/null
record "S3: fetch of a changed copy (SHA-256 check)" "refused" "$(refused fetch latest age.key)"
sed "s/^RCLONE_CONFIG_OFFSITE_SECRET_ACCESS_KEY=.*/RCLONE_CONFIG_OFFSITE_SECRET_ACCESS_KEY=wrong-secret/" "$work/s3.env" > "$work/s3-wrong.env"
use_target "$work/s3-wrong.env"
record "S3 wrong secret: nightly run fails" "1" "$(exit_of tools/backup.sh --nightly)"
record "S3 wrong secret: reported" "Backup=ok BackupOffsite=error" "$(heartbeats)"
grep -v "^BACKUP_AGE_RECIPIENT=" "$work/s3.env" > "$work/s3-no-key.env"
use_target "$work/s3-no-key.env"
record "No public key: nightly run fails" "1" "$(exit_of tools/backup.sh --nightly)"
record "No public key: reported error" "BACKUP_AGE_RECIPIENT is not set" "$(offsite_error)"

echo "== SFTP"
use_target "$work/sftp.env"
check_target "SFTP"
sed "s#^BACKUP_OFFSITE_KNOWN_HOSTS=.*#BACKUP_OFFSITE_KNOWN_HOSTS=$SFTP_NAME $(cut -d ' ' -f 1,2 "$work/other_host_key.pub")#" "$work/sftp.env" > "$work/sftp-wrong-host.env"
use_target "$work/sftp-wrong-host.env"
record "SFTP wrong host key: nightly run fails" "1" "$(exit_of tools/backup.sh --nightly)"
record "SFTP wrong host key: reported" "Backup=ok BackupOffsite=error" "$(heartbeats)"
grep -v "^BACKUP_OFFSITE_KNOWN_HOSTS=" "$work/sftp.env" > "$work/sftp-no-host.env"
use_target "$work/sftp-no-host.env"
record "SFTP without host key: nightly run fails" "1" "$(exit_of tools/backup.sh --nightly)"
record "SFTP without host key: reported error" "BACKUP_OFFSITE_KNOWN_HOSTS is not set" "$(offsite_error)"

mkdir -p "$(dirname "$REPORT")"
{
  echo "# Off-server backup drill"
  echo
  echo "Run by \`tools/offsite-drill.sh\` on $(date -u +%Y-%m-%dT%H:%M:%SZ) at commit \`$(git rev-parse --short HEAD)\` (images \`proteosm-*:latest\`). ADR-0057; procedure: \`docs/operations.md\`. Throw-away Compose project \`$PROJECT\` with \`$S3_IMAGE\` (S3) and \`$SFTP_IMAGE\` (SFTP), removed at the end."
  echo
  echo "Restore from the S3 copy (download, SHA-256 check, decryption, \`tools/restore.sh --force\` with migrate and health wait): ${restore_seconds} s on this machine, with an almost empty database."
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
echo "Off-server backup drill passed"
