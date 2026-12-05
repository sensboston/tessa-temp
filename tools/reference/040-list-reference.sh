#!/usr/bin/env bash
# Native reference step: Build list reference.
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set). Intermediate files may stay in
# $RUNNER_TEMP for later steps; artifacts for the tests go to $REF_OUT via publish.
set -euo pipefail
source tools/reference/lib.sh

set -euo pipefail
mkdir -p ci-logs
{
  git clone --depth 1 --branch 5.5.5 https://github.com/tesseract-ocr/tesseract "$RUNNER_TEMP/tesseract"
  test "$(git -C "$RUNNER_TEMP/tesseract" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
  mkdir -p "$RUNNER_TEMP/tess-generated/tesseract"
  sed -e 's/@GENERIC_MAJOR_VERSION@/5/g' -e 's/@GENERIC_MINOR_VERSION@/5/g' \
      -e 's/@GENERIC_MICRO_VERSION@/5/g' -e 's/@PACKAGE_VERSION@/5.5.5/g' \
      "$RUNNER_TEMP/tesseract/include/tesseract/version.h.in" > "$RUNNER_TEMP/tess-generated/tesseract/version.h"
  g++ -DNDEBUG -O2 -std=c++17 -I "$RUNNER_TEMP/tess-generated" \
      -I "$RUNNER_TEMP/tesseract/src/ccutil" -I "$RUNNER_TEMP/tesseract/include" \
      tests/native/lists/harness.cpp "$RUNNER_TEMP/tesseract/src/ccutil/errcode.cpp" \
      -o "$RUNNER_TEMP/lists-harness"
  "$RUNNER_TEMP/lists-harness" "$RUNNER_TEMP/lists-expected.txt"
} 2>&1 | tee ci-logs/lists-reference.log

publish lists-reference "$RUNNER_TEMP/lists-expected.txt"
