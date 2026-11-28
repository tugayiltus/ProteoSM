#!/usr/bin/env bash
# Image smoke (backlog operations B): starts the built proteosm-api and proteosm-worker images on a throw-away compose
# stack (same deploy/compose.yaml as production, nginx included), runs the migrations from the image, waits for
# /api/v1/health through nginx, creates the first admin, signs in and waits until every Worker job reports a
# heartbeat. Prints migration time, time to healthy and image sizes. Never touches the production stack or its
# volumes. Uses the images tagged PROTEOSM_VERSION (default "latest"); writes a self-signed certificate pair to
# deploy/certs/ only when none is there.
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/lib/product-env.sh

readonly PROJECT="proteosm-image-smoke"
readonly HTTPS_PORT=9543
readonly HTTP_PORT=9180
readonly SUBNET="172.29.3.0/24"
readonly READY_TIMEOUT_SECONDS=240
readonly ADMIN_EMAIL="smoke-admin@example.com"
readonly TEMP_PASSWORD_PREFIX="Temporary password (shown once): "
readonly HEALTH_PATH="/api/v1/health"
readonly HEALTH_OK='"status":"ok"'
readonly IMAGES=(proteosm-api proteosm-worker)
export PROTEOSM_VERSION="${PROTEOSM_VERSION:-latest}"

# Under the repository (git-ignored tmp/): Docker on macOS (Colima) shares only the home folder with containers.
mkdir -p tmp
work="$(mktemp -d "$PWD/tmp/image-smoke.XXXXXX")"

stack() { COMPOSE_PROJECT_NAME="$PROJECT" PROTEOSM_ENV_FILE="$work/smoke.env" tools/compose.sh "$@"; }

teardown() {
  stack down -v --remove-orphans >/dev/null 2>&1 || true
  rm -rf "$work"
}
trap teardown EXIT

fail() {
  echo "Image smoke failed: $1" >&2
  stack ps -a >&2 || true
  stack logs --no-color --tail 80 >&2 || true
  exit 1
}

if [[ ! -f deploy/certs/proteosm.crt || ! -f deploy/certs/proteosm.key ]]; then tools/gen-self-signed-cert.sh localhost; fi

sed -e "s/^POSTGRES_PASSWORD=.*/POSTGRES_PASSWORD=smoke-$(openssl rand -hex 12)/" \
    -e "s#^PUBLIC_BASE_URL=.*#PUBLIC_BASE_URL=https://localhost:$HTTPS_PORT#" \
    -e "s/^HTTPS_PORT=.*/HTTPS_PORT=$HTTPS_PORT/" \
    -e "s/^HTTP_PORT=.*/HTTP_PORT=$HTTP_PORT/" \
    -e "s#^PROTEOSM_SUBNET=.*#PROTEOSM_SUBNET=$SUBNET#" \
    -e "s/^EMAIL_MODE=.*/EMAIL_MODE=Pickup/" \
    -e "s/^BACKUP_HOST_DIR=.*/BACKUP_HOST_DIR=/" \
    deploy/.env.example > "$work/smoke.env"

echo "== Image $PROTEOSM_VERSION"
stack up -d --wait postgres >/dev/null || fail "postgres did not start"

echo "== Migrate"
migrate_started=$SECONDS
# A failing migration ends the smoke here; the EF Core output above names the migration.
stack run --rm -T migrate || fail "the migrate command of the api image failed"
migrate_seconds=$((SECONDS - migrate_started))

echo "== Start"
start_started=$SECONDS
stack up -d api worker nginx >/dev/null || fail "compose up failed"
healthy=false
for ((second = 0; second < READY_TIMEOUT_SECONDS; second++)); do
  if curl -fsSk "https://localhost:$HTTPS_PORT$HEALTH_PATH" 2>/dev/null | tr -d '[:space:]' | grep -qF "$HEALTH_OK"; then
    healthy=true
    break
  fi
  sleep 1
done
[[ "$healthy" == true ]] || fail "$HEALTH_PATH was not ok through nginx after $READY_TIMEOUT_SECONDS s"
healthy_seconds=$((SECONDS - start_started))

echo "== Sign-in and Worker"
setup="$(stack run --rm -T api setup-admin --email "$ADMIN_EMAIL" --first-name Smoke --last-name Admin 2>/dev/null)" \
  || fail "setup-admin failed"
temporary="$(sed -n "s/^${TEMP_PASSWORD_PREFIX}//p" <<<"$setup")"
[[ -n "$temporary" ]] || fail "setup-admin printed no temporary password"
worker="$(python3 tools/lib/proteosm_drill.py smoke "https://localhost:$HTTPS_PORT" "$ADMIN_EMAIL" "$temporary")" \
  || fail "sign-in or Worker heartbeats"

echo "== Result"
echo "migration_seconds=$migrate_seconds"
echo "healthy_seconds=$healthy_seconds"
echo "$worker"
for image in "${IMAGES[@]}"; do
  echo "${image}_size=$(docker image inspect "$image:$PROTEOSM_VERSION" --format '{{.Size}}' | awk '{ printf "%.0f MB", $1 / 1000000 }')"
done
echo "Image smoke passed."
