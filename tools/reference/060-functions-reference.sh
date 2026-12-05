#!/usr/bin/env bash
# Native reference step: Build functions reference.
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set). Intermediate files may stay in
# $RUNNER_TEMP for later steps; artifacts for the tests go to $REF_OUT via publish.
set -euo pipefail
source tools/reference/lib.sh

set -euo pipefail
mkdir -p ci-logs
{
  g++ -DNDEBUG -O2 -ffp-contract=off -std=c++17 -DFAST_FLOAT \
      -I "$RUNNER_TEMP/tess-generated" \
      -I "$RUNNER_TEMP/tesseract/src/ccutil" \
      -I "$RUNNER_TEMP/tesseract/src/ccstruct" \
      -I "$RUNNER_TEMP/tesseract/src/lstm" \
      -I "$RUNNER_TEMP/tesseract/src/arch" \
      -I "$RUNNER_TEMP/tesseract/include" \
      tests/native/functions/harness.cpp \
      "$RUNNER_TEMP/tesseract/src/lstm/functions.cpp" \
      "$RUNNER_TEMP/tesseract/src/arch/dotproduct.cpp" \
      "$RUNNER_TEMP/tesseract/src/arch/intsimdmatrix.cpp" \
      "$RUNNER_TEMP/tesseract/src/arch/simddetect.cpp" \
      "$RUNNER_TEMP/tesseract/src/ccutil/params.cpp" \
      "$RUNNER_TEMP/tesseract/src/ccutil/tprintf.cpp" \
      "$RUNNER_TEMP/tesseract/src/ccutil/serialis.cpp" \
      "$RUNNER_TEMP/tesseract/src/ccutil/errcode.cpp" \
      -o "$RUNNER_TEMP/functions-harness"
  "$RUNNER_TEMP/functions-harness" "$RUNNER_TEMP/functions-expected.txt"
  wc -l "$RUNNER_TEMP/functions-expected.txt"
} 2>&1 | tee ci-logs/functions-reference.log

publish functions-reference "$RUNNER_TEMP/functions-expected.txt"
