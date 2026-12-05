#!/usr/bin/env bash
# Native reference step: Build weightmatrix reference.
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set). Intermediate files may stay in
# $RUNNER_TEMP for later steps; artifacts for the tests go to $REF_OUT via publish.
set -euo pipefail
source tools/reference/lib.sh

set -euo pipefail
mkdir -p ci-logs
{
  reference="$RUNNER_TEMP/weightmatrix-reference"
  mkdir -p "$reference"
  # Leptonica headers come from the oracle archive (the network headers include them).
  flags="-DNDEBUG -O2 -ffp-contract=off -std=c++17 -DFAST_FLOAT -DGRAPHICS_DISABLED -fno-access-control"
  includes="-I $RUNNER_TEMP/tess-generated \
      -I $RUNNER_TEMP/tesseract/src/ccutil \
      -I $RUNNER_TEMP/tesseract/src/ccstruct \
      -I $RUNNER_TEMP/tesseract/src/lstm \
      -I $RUNNER_TEMP/tesseract/src/arch \
      -I $RUNNER_TEMP/tesseract/src/viewer \
      -I $TESS_ORACLE_DIR/include/leptonica \
      -I $RUNNER_TEMP/tesseract/include"
  src="$RUNNER_TEMP/tesseract/src"
  # (a) random matrices, real weightmatrix.cpp and the arch files.
  g++ $flags $includes \
      tests/native/weightmatrix/harness.cpp \
      "$src/lstm/weightmatrix.cpp" \
      "$src/lstm/functions.cpp" \
      "$src/arch/dotproduct.cpp" \
      "$src/arch/intsimdmatrix.cpp" \
      "$src/arch/simddetect.cpp" \
      "$src/ccstruct/statistc.cpp" \
      "$src/ccutil/params.cpp" \
      "$src/ccutil/tprintf.cpp" \
      "$src/ccutil/serialis.cpp" \
      "$src/ccutil/errcode.cpp" \
      -o "$RUNNER_TEMP/weightmatrix-harness"
  "$RUNNER_TEMP/weightmatrix-harness" "$reference/weightmatrix-expected.txt" 2> /dev/null
  wc -l "$reference/weightmatrix-expected.txt"
  # (b) the weight matrices of the 12 models, real network classes.
  g++ $flags -ffunction-sections -fdata-sections -Wl,--gc-sections $includes \
      tests/native/weightmatrix/models.cpp \
      "$src/lstm/network.cpp" \
      "$src/lstm/plumbing.cpp" \
      "$src/lstm/series.cpp" \
      "$src/lstm/parallel.cpp" \
      "$src/lstm/reversed.cpp" \
      "$src/lstm/input.cpp" \
      "$src/lstm/dropout.cpp" \
      "$src/lstm/reconfig.cpp" \
      "$src/lstm/maxpool.cpp" \
      "$src/lstm/convolve.cpp" \
      "$src/lstm/fullyconnected.cpp" \
      "$src/lstm/lstm.cpp" \
      "$src/lstm/networkio.cpp" \
      "$src/lstm/stridemap.cpp" \
      "$src/lstm/weightmatrix.cpp" \
      "$src/lstm/functions.cpp" \
      "$src/arch/dotproduct.cpp" \
      "$src/arch/intsimdmatrix.cpp" \
      "$src/arch/simddetect.cpp" \
      "$src/ccstruct/statistc.cpp" \
      "$src/ccutil/params.cpp" \
      "$src/ccutil/tprintf.cpp" \
      "$src/ccutil/serialis.cpp" \
      "$src/ccutil/errcode.cpp" \
      "$src/ccutil/tessdatamanager.cpp" \
      -o "$RUNNER_TEMP/weightmatrix-models-harness"
  mapfile -t models < <(find "$TESS_CORPUS_DIR/models" -type f -name '*.traineddata' | sort)
  test "${#models[@]}" -eq 12
  "$RUNNER_TEMP/weightmatrix-models-harness" "$reference/weightmatrix-models.txt" "${models[@]}" 2> /dev/null
  test "$(grep -c '^MODEL ' "$reference/weightmatrix-models.txt")" -eq 12
  wc -l "$reference/weightmatrix-models.txt"
} 2>&1 | tee ci-logs/weightmatrix-reference.log

publish weightmatrix-reference "$RUNNER_TEMP/weightmatrix-reference"
