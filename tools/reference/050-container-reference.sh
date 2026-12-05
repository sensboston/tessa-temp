#!/usr/bin/env bash
# Native reference step: Build container reference.
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set). Intermediate files may stay in
# $RUNNER_TEMP for later steps; artifacts for the tests go to $REF_OUT via publish.
set -euo pipefail
source tools/reference/lib.sh

set -euo pipefail
mkdir -p ci-logs
{
  g++ -DNDEBUG -O2 -std=c++17 -I "$RUNNER_TEMP/tess-generated" \
      -I "$RUNNER_TEMP/tesseract/src/ccutil" -I "$RUNNER_TEMP/tesseract/include" \
      tests/native/containers/harness.cpp -o "$RUNNER_TEMP/containers-harness"
  "$RUNNER_TEMP/containers-harness" "$RUNNER_TEMP/containers-expected.txt"
  wc -l "$RUNNER_TEMP/containers-expected.txt"
} 2>&1 | tee ci-logs/containers-reference.log

publish containers-reference "$RUNNER_TEMP/containers-expected.txt"
