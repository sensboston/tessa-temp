#!/usr/bin/env bash
# Build the fitting oracle against the pinned Tesseract and Leptonica sources.
# This script is run only by tools/reference/160-fitting-reference.sh in native-reference CI.
set -euo pipefail
: "${RUNNER_TEMP:?RUNNER_TEMP must be set}"
: "${TESS_ORACLE_DIR:?TESS_ORACLE_DIR must be set}"
upstream="$RUNNER_TEMP/tesseract"
test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
src="$upstream/src"
output="$RUNNER_TEMP/fitting-expected.txt"
g++ -DNDEBUG -DGRAPHICS_DISABLED -DDISABLED_LEGACY_ENGINE -O2 -ffp-contract=off \
    -ffunction-sections -fdata-sections -std=c++17 \
    -I "$RUNNER_TEMP/tess-generated" \
    -I "$src/ccutil" -I "$src/ccstruct" -I "$src/textord" -I "$src/viewer" \
    -I "$TESS_ORACLE_DIR/include/leptonica" -I "$upstream/include" \
    tests/native/fitting/harness.cpp \
    "$src/ccstruct/linlsq.cpp" "$src/ccstruct/quadlsq.cpp" "$src/ccstruct/quspline.cpp" \
    "$src/ccstruct/detlinefit.cpp" "$src/ccstruct/dppoint.cpp" "$src/ccstruct/points.cpp" \
    "$src/textord/sortflts.cpp" \
    "$src/ccutil/params.cpp" "$src/ccutil/tprintf.cpp" "$src/ccutil/serialis.cpp" \
    "$src/ccutil/errcode.cpp" \
    -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" -Wl,--gc-sections \
    -lleptonica -o "$RUNNER_TEMP/fitting-harness"
"$RUNNER_TEMP/fitting-harness" "$output"
test "$(wc -l < "$output")" -eq 21000
