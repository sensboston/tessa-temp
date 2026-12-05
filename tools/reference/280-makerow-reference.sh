#!/usr/bin/env bash
# Native reference step: rows, baselines and x-height of a block of blobs (textord/makerow.cpp), run
# on the real intermediate data of the real TextordPage (textord.cpp, tordmain.cpp, edgblob.cpp).
# Run by tools/reference/run-all.sh after 120-thresholding-image-references.sh, whose binarized
# corpus pages in $RUNNER_TEMP/binarize-reference are read here; needs the upstream clone made by
# 040-list-reference.sh and the oracle Leptonica (TESS_ORACLE_DIR).
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/makerow-reference"
{
  bash tests/native/makerow/build.sh "$RUNNER_TEMP/binarize-reference" "$RUNNER_TEMP/makerow-reference"
  wc -l "$RUNNER_TEMP/makerow-reference/makerow-expected.txt"
  du -sh "$RUNNER_TEMP/makerow-reference"
} 2>&1 | tee ci-logs/makerow-reference.log

publish makerow-reference "$RUNNER_TEMP/makerow-reference"
