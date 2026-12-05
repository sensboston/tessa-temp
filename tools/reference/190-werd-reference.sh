#!/usr/bin/env bash
# Native reference step: blobs, words, rows, blocks and paragraphs (stepblob.cpp, werd.cpp,
# ocrrow.cpp, ocrblock.cpp, ocrpara.cpp, quspline.cpp).
# Run by tools/reference/run-all.sh after 120-thresholding-image-references.sh, whose binarized
# corpus pages in $RUNNER_TEMP/binarize-reference are read here; needs the upstream clone made by
# 040-list-reference.sh and the oracle Leptonica (TESS_ORACLE_DIR).
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/werd-reference"
{
  bash tests/native/werd/build.sh "$RUNNER_TEMP/binarize-reference" "$RUNNER_TEMP/werd-reference"
  wc -l "$RUNNER_TEMP/werd-reference/werd-expected.txt"
  du -sh "$RUNNER_TEMP/werd-reference"
} 2>&1 | tee ci-logs/werd-reference.log

publish werd-reference "$RUNNER_TEMP/werd-reference"
