#!/usr/bin/env bash
# Native reference step: the dictionary (dict.cpp, context.cpp, stopper.cpp, hyphen.cpp) on the LSTM
# dictionaries of real models, on a small non-LSTM traineddata made from them and on synthetic
# unicharsets; see tests/native/dict/harness.cpp and docs/DICT.md.
# Run by tools/reference/run-all.sh after 040-list-reference.sh (the upstream clone and the generated
# version.h in $RUNNER_TEMP) in the CI reference job (repository root, Linux, TESS_ORACLE_DIR /
# TESS_CORPUS_DIR / REF_OUT set).
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/dict-reference"
{
  bash tests/native/dict/build.sh "$RUNNER_TEMP/dict-reference"
  wc -l "$RUNNER_TEMP/dict-reference/dict-expected.txt"
  grep -c '^H ' "$RUNNER_TEMP/dict-reference/dict-expected.txt"
  grep -h 'overflow:' "$RUNNER_TEMP/dict-reference/dict-expected.txt" | sort | uniq -c
  du -sh "$RUNNER_TEMP/dict-reference"
} 2>&1 | tee ci-logs/dict-reference.log

publish dict-reference "$RUNNER_TEMP/dict-reference"
