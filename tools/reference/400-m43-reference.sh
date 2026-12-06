#!/usr/bin/env bash
# Native reference step for M4.3/M4.4 textord line finding. Run after the binarized corpus reference.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/m43-reference"
{
  bash tests/native/m43/build.sh "$RUNNER_TEMP/binarize-reference" "$RUNNER_TEMP/m43-reference"
  wc -l "$RUNNER_TEMP/m43-reference/m43-expected.txt"
  du -sh "$RUNNER_TEMP/m43-reference"
} 2>&1 | tee ci-logs/m43-reference.log

publish m43-reference "$RUNNER_TEMP/m43-reference"
