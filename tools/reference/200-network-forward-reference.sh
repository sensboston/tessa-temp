#!/usr/bin/env bash
# Native reference step: forward passes of the layers (M1.6) and of the LSTM layers (M1.7).
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set); needs the upstream clone and the
# generated version.h made by 040-list-reference.sh.
#
# tests/native/network/forward.cpp links the unchanged upstream network classes (with the
# generic dot products) and writes forward-synthetic.txt and forward/<name>.bin: networks
# built with the upstream constructors, run on random inputs with the real Forward, every
# layer output written bit for bit (the format is in the header of forward.cpp). The tests
# read the directory from TESS_NETWORK_FORWARD_REFERENCE.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs
{
  reference="$RUNNER_TEMP/network-forward-reference"
  mkdir -p "$reference/forward"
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
  g++ $flags -ffunction-sections -fdata-sections -Wl,--gc-sections $includes \
      tests/native/network/forward.cpp \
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
      -L "$TESS_ORACLE_DIR/lib" -lleptonica \
      -Wl,-rpath,"$TESS_ORACLE_DIR/lib" \
      -o "$RUNNER_TEMP/network-forward-harness"
  "$RUNNER_TEMP/network-forward-harness" "$reference"
  test -s "$reference/forward-synthetic.txt"
  grep -c '^NET ' "$reference/forward-synthetic.txt"
  grep -c '^CASE ' "$reference/forward-synthetic.txt"
  grep -c '^T ' "$reference/forward-synthetic.txt"
  du -sh "$reference"
} 2>&1 | tee ci-logs/network-forward-reference.log

publish network-forward-reference "$RUNNER_TEMP/network-forward-reference"
