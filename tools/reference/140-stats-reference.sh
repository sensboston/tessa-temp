#!/usr/bin/env bash
# Native reference step: Build stats reference.
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set). Intermediate files may stay in
# $RUNNER_TEMP for later steps; artifacts for the tests go to $REF_OUT via publish.
set -euo pipefail
source tools/reference/lib.sh

set -euo pipefail
mkdir -p ci-logs
{
  # Upstream 5.5.5 and the generated version.h come from the list reference step.
  # Leptonica headers come from the oracle archive (scrollview.h includes them).
  mkdir -p "$RUNNER_TEMP/stats-reference"
  src="$RUNNER_TEMP/tesseract/src"
  g++ -DNDEBUG -O2 -ffp-contract=off -std=c++17 -DGRAPHICS_DISABLED -fno-access-control \
      -I "$RUNNER_TEMP/tess-generated" \
      -I "$src/ccutil" -I "$src/ccstruct" -I "$src/viewer" \
      -I "$GITHUB_WORKSPACE/artifacts/oracle/include/leptonica" \
      -I "$RUNNER_TEMP/tesseract/include" \
      tests/native/stats/harness.cpp \
      "$src/ccstruct/statistc.cpp" \
      "$src/ccutil/params.cpp" \
      "$src/ccutil/tprintf.cpp" \
      "$src/ccutil/serialis.cpp" \
      "$src/ccutil/errcode.cpp" \
      -o "$RUNNER_TEMP/stats-harness"
  "$RUNNER_TEMP/stats-harness" "$RUNNER_TEMP/stats-reference/stats-expected.txt" 4000
  wc -l "$RUNNER_TEMP/stats-reference/stats-expected.txt"
  test "$(grep -c '^S ' "$RUNNER_TEMP/stats-reference/stats-expected.txt")" -eq 4000
} 2>&1 | tee ci-logs/stats-reference.log

publish stats-reference "$RUNNER_TEMP/stats-reference"
