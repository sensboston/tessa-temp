#!/usr/bin/env bash
# Native reference step: ratings (ratngs.cpp, matrix.cpp). Random scenarios on the LSTM unicharsets
# of real models and on a synthetic unicharset; see tests/native/ratngs/harness.cpp.
# Run by tools/reference/run-all.sh after 040-list-reference.sh (the upstream clone and the generated
# version.h in $RUNNER_TEMP) in the CI reference job (repository root, Linux, TESS_ORACLE_DIR /
# TESS_CORPUS_DIR / REF_OUT set).
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/ratngs-reference"
{
  bash tests/native/ratngs/build.sh "$RUNNER_TEMP/ratngs-reference"
  wc -l "$RUNNER_TEMP/ratngs-reference/ratngs-expected.txt"
  grep -c '^S ' "$RUNNER_TEMP/ratngs-reference/ratngs-expected.txt"
  du -sh "$RUNNER_TEMP/ratngs-reference"
} 2>&1 | tee ci-logs/ratngs-reference.log

publish ratngs-reference "$RUNNER_TEMP/ratngs-reference"
