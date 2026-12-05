#!/usr/bin/env bash
# Native reference step: outline extraction (coutln.cpp, scanedg.cpp, edgloop.cpp).
# Run by tools/reference/run-all.sh after 120-thresholding-image-references.sh, whose binarized
# corpus pages in $RUNNER_TEMP/binarize-reference are read here; needs the upstream clone made by
# 040-list-reference.sh and the oracle Leptonica (TESS_ORACLE_DIR).
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/outlines-reference"
{
  bash tests/native/outlines/build.sh "$RUNNER_TEMP/binarize-reference" "$TESS_CORPUS_DIR" \
      "$RUNNER_TEMP/outlines-reference"
  wc -l "$RUNNER_TEMP/outlines-reference/outlines-expected.txt"
  du -sh "$RUNNER_TEMP/outlines-reference"
} 2>&1 | tee ci-logs/outlines-reference.log

publish outlines-reference "$RUNNER_TEMP/outlines-reference"
