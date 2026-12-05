#!/usr/bin/env bash
# Native reference step: baseline detection (textord/baselinedetect.cpp, and the stages of makerow.cpp
# and underlin.cpp that it runs).
# Run by tools/reference/run-all.sh after 120-thresholding-image-references.sh, whose binarized
# corpus pages in $RUNNER_TEMP/binarize-reference are read here; needs the upstream clone made by
# 040-list-reference.sh and the oracle Leptonica (TESS_ORACLE_DIR).
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/baselinedetect-reference"
{
  bash tests/native/baselinedetect/build.sh "$RUNNER_TEMP/binarize-reference" "$RUNNER_TEMP/baselinedetect-reference"
  wc -l "$RUNNER_TEMP/baselinedetect-reference/baselinedetect-expected.txt"
  du -sh "$RUNNER_TEMP/baselinedetect-reference"
} 2>&1 | tee ci-logs/baselinedetect-reference.log

publish baselinedetect-reference "$RUNNER_TEMP/baselinedetect-reference"
