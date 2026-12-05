#!/usr/bin/env bash
# Native reference step: Build native reference.
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set). Intermediate files may stay in
# $RUNNER_TEMP for later steps; artifacts for the tests go to $REF_OUT via publish.
set -euo pipefail
source tools/reference/lib.sh

set -euo pipefail
mkdir -p ci-logs
{
  g++ --version
  ldd --version
  g++ -std=c++17 -O2 tests/native/stdalgo/harness.cpp -o /tmp/stdalgo-harness
  /tmp/stdalgo-harness "$RUNNER_TEMP/stdalgo-expected.txt"
} 2>&1 | tee ci-logs/native-reference.log

publish stdalgo-reference "$RUNNER_TEMP/stdalgo-expected.txt"
