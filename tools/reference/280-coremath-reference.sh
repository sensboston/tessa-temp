#!/usr/bin/env bash
# Native reference step: CORE-MATH sin, cos and atan2 (double precision).
# Builds the real CORE-MATH C sources (tests/native/coremath/core-math, commit
# e2e6db2d8dcbef1d586b0c7f10935822d0958d3e) with a harness that hashes the results for about
# 18 million generated inputs, and counts the differences between CORE-MATH and the system
# libm (glibc 2.39 on this runner). Run by tools/reference/run-all.sh in the CI reference job.
set -euo pipefail
source tools/reference/lib.sh

: "${RUNNER_TEMP:?RUNNER_TEMP must be set}"
mkdir -p ci-logs "$RUNNER_TEMP/coremath-reference"
{
  tests/native/coremath/build.sh "$RUNNER_TEMP/coremath-reference/coremath-expected.txt" "$RUNNER_TEMP"
  head -1 "$RUNNER_TEMP/coremath-reference/coremath-expected.txt"
  grep '^[GF] ' "$RUNNER_TEMP/coremath-reference/coremath-expected.txt"
  wc -l "$RUNNER_TEMP/coremath-reference/coremath-expected.txt"
} 2>&1 | tee ci-logs/coremath-reference.log

publish coremath-reference "$RUNNER_TEMP/coremath-reference"
