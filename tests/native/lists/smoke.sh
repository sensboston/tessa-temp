#!/usr/bin/env bash
# Preliminary native API smoke test, not the differential reference generator.
set -euo pipefail
upstream=${1:?Pass the path to the Tesseract 5.5.5 checkout}
expected=4292f6890aa86ef64eba32090358f40f69dd6d28
actual=$(git -C "$upstream" rev-parse HEAD)
if [[ "$actual" != "$expected" ]]; then
  echo "Unexpected Tesseract commit: $actual" >&2
  exit 1
fi
build=$(mktemp -d)
trap 'rm -rf "$build"' EXIT
mkdir -p "$build/include/tesseract"
sed -e 's/@GENERIC_MAJOR_VERSION@/5/g' \
    -e 's/@GENERIC_MINOR_VERSION@/5/g' \
    -e 's/@GENERIC_MICRO_VERSION@/5/g' \
    -e 's/@PACKAGE_VERSION@/5.5.5/g' \
    "$upstream/include/tesseract/version.h.in" > "$build/include/tesseract/version.h"
g++ -DNDEBUG -O2 -std=c++17 -I "$build/include" -I "$upstream/src/ccutil" \
    -I "$upstream/include" "$(dirname "$0")/smoke.cpp" \
    "$upstream/src/ccutil/errcode.cpp" -o "$build/lists-smoke"
"$build/lists-smoke"
