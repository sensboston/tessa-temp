#!/usr/bin/env bash
# Native reference step: page results (pageres.cpp, boxword.cpp, rejctmap.cpp, seam.cpp, split.cpp,
# blamer.cpp). See tests/native/pageres/harness.cpp.
# Run by tools/reference/run-all.sh after 190-werd-reference.sh, whose synthetic page images in
# $RUNNER_TEMP/werd-reference/synthetic are read here, and after 120-thresholding-image-references.sh
# (the binarized corpus pages in $RUNNER_TEMP/binarize-reference); needs the upstream clone made by
# 040-list-reference.sh, the oracle Leptonica (TESS_ORACLE_DIR) and the models of the corpus
# (TESS_CORPUS_DIR).
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/pageres-reference"
{
  bash tests/native/pageres/build.sh "$RUNNER_TEMP/binarize-reference" "$RUNNER_TEMP/werd-reference" \
      "$RUNNER_TEMP/pageres-reference"
  wc -l "$RUNNER_TEMP/pageres-reference/pageres-expected.txt"
  grep -c '^S ' "$RUNNER_TEMP/pageres-reference/pageres-expected.txt"
  du -sh "$RUNNER_TEMP/pageres-reference"
} 2>&1 | tee ci-logs/pageres-reference.log

publish pageres-reference "$RUNNER_TEMP/pageres-reference"
