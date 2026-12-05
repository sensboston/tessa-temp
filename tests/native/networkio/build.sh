#!/usr/bin/env bash
# Build against the checked-out pinned sources and the oracle's Leptonica 1.87.0.
set -euo pipefail
: "${RUNNER_TEMP:?}"
: "${TESS_ORACLE_DIR:?}"
: "${TESS_CORPUS_DIR:?}"
upstream="$RUNNER_TEMP/tesseract"
test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
g++ -DNDEBUG -O2 -ffp-contract=off -ffunction-sections -fdata-sections -std=c++17 -DFAST_FLOAT -DGRAPHICS_DISABLED \
    -I "$RUNNER_TEMP/tess-generated" -I "$TESS_ORACLE_DIR/include/leptonica" \
    -I "$upstream/src/ccutil" -I "$upstream/src/ccstruct" -I "$upstream/src/lstm" \
    -I "$upstream/src/viewer" -I "$upstream/src/arch" -I "$upstream/include" \
    tests/native/networkio/harness.cpp \
    "$upstream/src/lstm/stridemap.cpp" "$upstream/src/lstm/networkio.cpp" \
    "$upstream/src/ccstruct/statistc.cpp" "$upstream/src/lstm/functions.cpp" \
    "$upstream/src/lstm/weightmatrix.cpp" \
    "$upstream/src/arch/dotproduct.cpp" "$upstream/src/arch/intsimdmatrix.cpp" \
    "$upstream/src/arch/simddetect.cpp" "$upstream/src/ccutil/params.cpp" \
    "$upstream/src/ccutil/tprintf.cpp" "$upstream/src/ccutil/serialis.cpp" \
    "$upstream/src/ccutil/errcode.cpp" \
    -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" -Wl,--gc-sections \
    -lleptonica -o "$RUNNER_TEMP/networkio-harness"
"$RUNNER_TEMP/networkio-harness" "$RUNNER_TEMP/networkio-expected.txt" "$TESS_CORPUS_DIR"
test -s "$RUNNER_TEMP/networkio-expected.txt"
wc -l "$RUNNER_TEMP/networkio-expected.txt"
printf 'NetworkIO scenarios: '
grep -c '^M ' "$RUNNER_TEMP/networkio-expected.txt"
printf 'NetworkIO snapshots: '
grep -c '^D ' "$RUNNER_TEMP/networkio-expected.txt"
printf 'StrideMap snapshots: '
grep -c '^V ' "$RUNNER_TEMP/networkio-expected.txt"
printf 'Image scenarios: '
grep -Ec '^(IMAGE|BATCH) ' "$RUNNER_TEMP/networkio-expected.txt"
