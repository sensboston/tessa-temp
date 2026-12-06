#!/usr/bin/env bash
# Native reference step for M4.8 to M4.11: textord/colpartition (block construction, spacing and
# partner code), textord/colpartitionset and textord/workingpartset. Run by tools/reference/run-all.sh
# after 120-thresholding-image-references.sh, whose binarized corpus pages in $RUNNER_TEMP/binarize-reference
# are read here; needs the upstream clone made by 040-list-reference.sh and the oracle Leptonica
# (TESS_ORACLE_DIR).
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/m48-reference"
{
  bash tests/native/m48/build.sh "$RUNNER_TEMP/binarize-reference" "$RUNNER_TEMP/m48-reference"
  wc -l "$RUNNER_TEMP/m48-reference/m48-expected.txt"
  du -sh "$RUNNER_TEMP/m48-reference"
} 2>&1 | tee ci-logs/m48-reference.log

publish m48-reference "$RUNNER_TEMP/m48-reference"
