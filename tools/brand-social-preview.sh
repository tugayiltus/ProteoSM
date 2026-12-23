#!/usr/bin/env bash
# Renders docs/brand/social-preview.html to docs/brand/social-preview.png (1280x640, the GitHub social preview size).
# GitHub has no API for the upload: set the file by hand in the repository settings, "Social preview".
# Needs `npm ci` in frontend/ (Playwright and the Figtree font).
set -euo pipefail
cd "$(dirname "$0")/.."

readonly SOURCE="$PWD/docs/brand/social-preview.html"
readonly OUTPUT="$PWD/docs/brand/social-preview.png"
readonly VIEWPORT="1280,640"
readonly MAX_BYTES=1000000 # GitHub refuses 1 MB and more.

(cd frontend && npx playwright screenshot --viewport-size="$VIEWPORT" --wait-for-timeout=500 "file://$SOURCE" "$OUTPUT")

size="$(wc -c <"$OUTPUT" | tr -d ' ')"
if ((size >= MAX_BYTES)); then
  echo "Too large for GitHub: $OUTPUT has $size bytes (limit $MAX_BYTES)." >&2
  exit 1
fi
echo "Rendered $OUTPUT ($size bytes)"
