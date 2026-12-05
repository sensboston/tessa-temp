#!/usr/bin/env bash
# Native reference step: Textord::make_old_baselines (textord/oldbasel.cpp, milestone M3.9) on the
# real blocks of the real TextordPage and make_rows, run on the binarized corpus pages and on the
# synthetic pages. Run by tools/reference/run-all.sh after 120-thresholding-image-references.sh,
# whose binarized corpus pages in $RUNNER_TEMP/binarize-reference are read here; needs the upstream
# clone made by 040-list-reference.sh and the oracle Leptonica (TESS_ORACLE_DIR).
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/oldbasel-reference"
{
  bash tests/native/oldbasel/build.sh "$RUNNER_TEMP/binarize-reference" "$RUNNER_TEMP/oldbasel-reference"
  wc -l "$RUNNER_TEMP/oldbasel-reference/oldbasel-expected.txt"
  du -sh "$RUNNER_TEMP/oldbasel-reference"
} 2>&1 | tee ci-logs/oldbasel-reference.log

publish oldbasel-reference "$RUNNER_TEMP/oldbasel-reference"
