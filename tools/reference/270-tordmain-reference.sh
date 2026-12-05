#!/usr/bin/env bash
# Native reference step: the textord driver for a single block (textord/tordmain.cpp, textord.cpp,
# edgblob.cpp, the BBGrid of bbgrid.h and RemoveEnclosingCircle of ccmain/pagesegmain.cpp).
# Run by tools/reference/run-all.sh after 120-thresholding-image-references.sh, whose binarized
# corpus pages in $RUNNER_TEMP/binarize-reference are read here; needs the upstream clone made by
# 040-list-reference.sh and the oracle Leptonica (TESS_ORACLE_DIR).
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/tordmain-reference"
{
  bash tests/native/tordmain/build.sh "$RUNNER_TEMP/binarize-reference" "$RUNNER_TEMP/tordmain-reference"
  wc -l "$RUNNER_TEMP/tordmain-reference/tordmain-expected.txt"
  du -sh "$RUNNER_TEMP/tordmain-reference"
} 2>&1 | tee ci-logs/tordmain-reference.log

publish tordmain-reference "$RUNNER_TEMP/tordmain-reference"
