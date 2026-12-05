#!/usr/bin/env bash
# Native reference step: BLOBNBOX, TO_ROW, TO_BLOCK and the free functions of blobbox.cpp, and the
# ROW(TO_ROW*) constructor of ocrrow.cpp.
# Run by tools/reference/run-all.sh after 120-thresholding-image-references.sh, whose binarized
# corpus pages in $RUNNER_TEMP/binarize-reference are read here; needs the upstream clone made by
# 040-list-reference.sh and the oracle Leptonica (TESS_ORACLE_DIR).
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/blobbox-reference"
{
  bash tests/native/blobbox/build.sh "$RUNNER_TEMP/binarize-reference" "$RUNNER_TEMP/blobbox-reference"
  wc -l "$RUNNER_TEMP/blobbox-reference/blobbox-expected.txt"
  du -sh "$RUNNER_TEMP/blobbox-reference"
} 2>&1 | tee ci-logs/blobbox-reference.log

publish blobbox-reference "$RUNNER_TEMP/blobbox-reference"
