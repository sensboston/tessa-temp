#!/usr/bin/env bash
# Native reference step: geometry (points.cpp, rect.cpp, mod128.cpp) and glibc atan2f.
# Run by tools/reference/run-all.sh; needs the upstream clone made by 040-list-reference.sh.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs
tests/native/geometry/build.sh 2>&1 | tee ci-logs/geometry-reference.log

publish geometry-reference "$RUNNER_TEMP/geometry-expected.txt"
publish geometry-reference "$RUNNER_TEMP/geometry-atan2f-expected.txt"
