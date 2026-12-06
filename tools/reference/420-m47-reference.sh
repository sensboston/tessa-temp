#!/usr/bin/env bash
# Native reference step for M4.7's executable paths: textord/ccnontextdetect and
# textlineprojection. EquationDetectBase has only an abstract contract and debug drawing helper in
# upstream 5.5.5. Run by tools/reference/run-all.sh after thresholding; it reads
# the method-0 corpus pages from $RUNNER_TEMP/binarize-reference and publishes m47-expected.txt.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/m47-reference"
{
  bash tests/native/m47/build.sh "$RUNNER_TEMP/binarize-reference" "$RUNNER_TEMP/m47-reference"
  wc -l "$RUNNER_TEMP/m47-reference/m47-expected.txt"
  du -sh "$RUNNER_TEMP/m47-reference"
} 2>&1 | tee ci-logs/m47-reference.log

publish m47-reference "$RUNNER_TEMP/m47-reference"
