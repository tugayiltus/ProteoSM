#!/usr/bin/env bash
# Fails when the committed OpenAPI document or frontend API types differ from what the API code generates (CI step "API contract").
set -euo pipefail
cd "$(dirname "$0")/.."

readonly GENERATED=(frontend/openapi/ProteoSM.Api.json frontend/src/shared/api/schema.d.ts)

tools/gen-api-types.sh >/dev/null
if ! git diff --quiet -- "${GENERATED[@]}"; then
  git diff --stat -- "${GENERATED[@]}"
  echo "The API contract changed without regenerated types: run tools/gen-api-types.sh and commit the result." >&2
  exit 1
fi
echo "API contract matches the committed types."
