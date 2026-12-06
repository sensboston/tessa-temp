#!/usr/bin/env bash
# Native reference step for M4.2: textord/bbgrid (IntGrid, BBGrid, GridSearch in every mode),
# textord/blobgrid (BlobGrid::InsertBlobList), textord/alignedblob (AlignedBlobParams, FindAlignedBlob,
# AlignTabs, FindVerticalAlignment) and textord/tabvector (FitVector). Run by tools/reference/run-all.sh
# after 120-thresholding-image-references.sh, whose binarized corpus pages in $RUNNER_TEMP/binarize-reference
# are read here; needs the upstream clone made by 040-list-reference.sh and the oracle Leptonica
# (TESS_ORACLE_DIR).
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/m42-reference"
{
  bash tests/native/m42/build.sh "$RUNNER_TEMP/binarize-reference" "$RUNNER_TEMP/m42-reference"
  wc -l "$RUNNER_TEMP/m42-reference/m42-expected.txt"
  du -sh "$RUNNER_TEMP/m42-reference"
} 2>&1 | tee ci-logs/m42-reference.log

publish m42-reference "$RUNNER_TEMP/m42-reference"
