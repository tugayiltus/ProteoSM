#!/usr/bin/env bash
# Renders docs/brand/cover.html to the README covers (cover-en.png, cover-tr.png) and to social-preview.png
# (1280x640, the GitHub social preview size).
# GitHub has no API for the upload: set social-preview.png by hand in the repository settings, "Social preview".
# Needs `npm ci` in frontend/ (Playwright and the Figtree font).
set -euo pipefail
cd "$(dirname "$0")/.."

readonly BRAND_DIR="$PWD/docs/brand"
readonly COVER_VIEWPORT="1280,520"
readonly PREVIEW_VIEWPORT="1280,640"
readonly MAX_BYTES=1000000 # GitHub refuses a social preview of 1 MB and more.

render() {
  local language="$1" viewport="$2" output="$BRAND_DIR/$3"
  (cd frontend && npx playwright screenshot --viewport-size="$viewport" --wait-for-timeout=500 "file://$BRAND_DIR/cover.html#$language" "$output")
  local size
  size="$(wc -c <"$output" | tr -d ' ')"
  if ((size >= MAX_BYTES)); then
    echo "Too large for GitHub: $output has $size bytes (limit $MAX_BYTES)." >&2
    exit 1
  fi
  echo "Rendered $output ($size bytes)"
}

render en "$COVER_VIEWPORT" cover-en.png
render tr "$COVER_VIEWPORT" cover-tr.png
render en "$PREVIEW_VIEWPORT" social-preview.png
