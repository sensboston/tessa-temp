#!/usr/bin/env bash
# Export TESS_<NAME>_REFERENCE / TESS_<NAME>_EXPECTED for every refs/<name>-reference
# directory into $GITHUB_ENV (test jobs). Paths are native for the runner OS.
set -euo pipefail
root="$(pwd -W 2>/dev/null || pwd)"
for d in refs/*-reference; do
  [ -d "$d" ] || continue
  base="$(basename "$d" -reference)"
  var="$(echo "$base" | tr 'a-z-' 'A-Z_')"
  echo "TESS_${var}_REFERENCE=$root/$d" >> "$GITHUB_ENV"
  echo "TESS_${var}_EXPECTED=$root/$d/$base-expected.txt" >> "$GITHUB_ENV"
  echo "TESS_${var}_REFERENCE=$root/$d"
done
echo "TESS_CORPUS_DIR=$root/artifacts/corpus" >> "$GITHUB_ENV"
