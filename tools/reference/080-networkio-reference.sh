#!/usr/bin/env bash
# Native reference step: Build NetworkIO reference.
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set). Intermediate files may stay in
# $RUNNER_TEMP for later steps; artifacts for the tests go to $REF_OUT via publish.
set -euo pipefail
source tools/reference/lib.sh

set -euo pipefail
mkdir -p ci-logs
tests/native/networkio/build.sh 2>&1 | tee ci-logs/networkio-reference.log

publish networkio-reference "$RUNNER_TEMP/networkio-expected.txt"
