#!/usr/bin/env bash
# Native reference step: polygon blocks (polyblk.cpp, pdblock.cpp with points.cpp and rect.cpp).
# Run by tools/reference/run-all.sh; needs the upstream clone made by 040-list-reference.sh and
# the oracle Leptonica (TESS_ORACLE_DIR) for the render_mask pixel comparison.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/polyblk-reference"
{
  bash tests/native/polyblk/build.sh "$RUNNER_TEMP/polyblk-reference/polyblk-expected.txt" 2500
  wc -l "$RUNNER_TEMP/polyblk-reference/polyblk-expected.txt"
} 2>&1 | tee ci-logs/polyblk-reference.log

publish polyblk-reference "$RUNNER_TEMP/polyblk-reference"
