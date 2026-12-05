#!/usr/bin/env bash
# Native reference step: blobs, outlines and denorms (blobs.cpp with the polygonal approximation, and
# normalis.cpp). See tests/native/blobs/harness.cpp.
# Run by tools/reference/run-all.sh after 190-werd-reference.sh, whose synthetic page images in
# $RUNNER_TEMP/werd-reference/synthetic are read here, and after 120-thresholding-image-references.sh
# (the binarized corpus pages in $RUNNER_TEMP/binarize-reference); needs the upstream clone made by
# 040-list-reference.sh and the oracle Leptonica (TESS_ORACLE_DIR).
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/blobs-reference"
{
  bash tests/native/blobs/build.sh "$RUNNER_TEMP/binarize-reference" "$RUNNER_TEMP/werd-reference" \
      "$RUNNER_TEMP/blobs-reference"
  wc -l "$RUNNER_TEMP/blobs-reference/blobs-expected.txt"
  grep -c '^S ' "$RUNNER_TEMP/blobs-reference/blobs-expected.txt"
  du -sh "$RUNNER_TEMP/blobs-reference"
} 2>&1 | tee ci-logs/blobs-reference.log

publish blobs-reference "$RUNNER_TEMP/blobs-reference"
