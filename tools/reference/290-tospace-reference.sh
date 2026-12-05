#!/usr/bin/env bash
# Native reference step: word segmentation (textord/wordseg.cpp, tospace.cpp, gap_map.cpp).
# Run by tools/reference/run-all.sh after 120-thresholding-image-references.sh, whose binarized
# corpus pages in $RUNNER_TEMP/binarize-reference are read here; needs the upstream clone made by
# 040-list-reference.sh and the oracle Leptonica (TESS_ORACLE_DIR).
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/tospace-reference"
{
  bash tests/native/tospace/build.sh "$RUNNER_TEMP/binarize-reference" "$RUNNER_TEMP/tospace-reference"
  wc -l "$RUNNER_TEMP/tospace-reference/tospace-expected.txt"
  du -sh "$RUNNER_TEMP/tospace-reference"
} 2>&1 | tee ci-logs/tospace-reference.log

publish tospace-reference "$RUNNER_TEMP/tospace-reference"
