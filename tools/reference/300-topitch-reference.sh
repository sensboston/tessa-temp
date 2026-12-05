#!/usr/bin/env bash
# Native reference step for textord/topitch.cpp, pithsync.cpp and pitsync1.cpp.
# The harness links the pinned upstream textord, ccstruct and ccutil sources.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/topitch-reference"
{
  bash tests/native/topitch/build.sh "$RUNNER_TEMP/topitch-reference"
  wc -l "$RUNNER_TEMP/topitch-reference/topitch-expected.txt"
  du -sh "$RUNNER_TEMP/topitch-reference"
} 2>&1 | tee ci-logs/topitch-reference.log

publish topitch-reference "$RUNNER_TEMP/topitch-reference"
