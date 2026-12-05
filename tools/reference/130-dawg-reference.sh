#!/usr/bin/env bash
# Native reference step: Build dawg reference.
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set). Intermediate files may stay in
# $RUNNER_TEMP for later steps; artifacts for the tests go to $REF_OUT via publish.
set -euo pipefail
source tools/reference/lib.sh

set -euo pipefail
mkdir -p ci-logs
{
  # Upstream 5.5.5 and the generated version.h come from the list reference step.
  TESS_SRC="$RUNNER_TEMP/tesseract" \
  TESS_GENERATED="$RUNNER_TEMP/tess-generated" \
  OUT="$RUNNER_TEMP/dawg-reference" \
  WORK="$RUNNER_TEMP/dawg-work" \
    bash tests/native/dawg/reference.sh
  du -sh "$RUNNER_TEMP/dawg-reference"/*
} 2>&1 | tee ci-logs/dawg-reference.log

publish dawg-reference "$RUNNER_TEMP/dawg-reference"
