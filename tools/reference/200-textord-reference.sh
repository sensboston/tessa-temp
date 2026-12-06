#!/usr/bin/env bash
# Native reference step for blkocc.cpp, underlin.cpp/fpchop.cpp and sortflts.cpp, plus corpus
# blobs extracted by the real upstream block_edges implementation.
# Depends on 120-thresholding-image-references.sh and 040-list-reference.sh.
set -euo pipefail
source tools/reference/lib.sh

: "${RUNNER_TEMP:?RUNNER_TEMP must be set}"
: "${TESS_ORACLE_DIR:?TESS_ORACLE_DIR must be set}"
mkdir -p ci-logs "$RUNNER_TEMP/textord-reference"
{
  bash tests/native/textord/build.sh "$RUNNER_TEMP/binarize-reference" "$RUNNER_TEMP/textord-reference"
} 2>&1 | tee ci-logs/textord-reference.log

publish blkocc-reference "$RUNNER_TEMP/textord-reference/blkocc-expected.txt"
publish underlin-reference "$RUNNER_TEMP/textord-reference/underlin-expected.txt"
publish sortflts-reference "$RUNNER_TEMP/textord-reference/sortflts-expected.txt"
publish fpchop-reference "$RUNNER_TEMP/textord-reference/fpchop-expected.txt"
