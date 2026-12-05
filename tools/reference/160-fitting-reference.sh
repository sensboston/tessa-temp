#!/usr/bin/env bash
# Native reference step: fitting and textord helpers (M3.5).
# The harness links real Tesseract 5.5.5 implementations; it is run in CI only.
set -euo pipefail
source tools/reference/lib.sh

: "${RUNNER_TEMP:?RUNNER_TEMP must be set}"
: "${TESS_ORACLE_DIR:?TESS_ORACLE_DIR must be set}"
mkdir -p ci-logs "$RUNNER_TEMP/fitting-reference"
{
  tests/native/fitting/build.sh
  mv "$RUNNER_TEMP/fitting-expected.txt" "$RUNNER_TEMP/fitting-reference/fitting-expected.txt"
  wc -l "$RUNNER_TEMP/fitting-reference/fitting-expected.txt"
} 2>&1 | tee ci-logs/fitting-reference.log

publish fitting-reference "$RUNNER_TEMP/fitting-reference"
