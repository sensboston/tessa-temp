#!/usr/bin/env bash
# Build the blobbox oracle against the pinned Tesseract and Leptonica sources and run it.
# Usage: build.sh BINARIZE_DIR OUT_DIR
set -euo pipefail
: "${RUNNER_TEMP:?}"
: "${TESS_ORACLE_DIR:?}"
binarize="${1:?binarize reference directory}"
output="${2:?output directory}"
upstream="$RUNNER_TEMP/tesseract"
test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
g++ -DNDEBUG -DGRAPHICS_DISABLED -DDISABLED_LEGACY_ENGINE -O2 -ffp-contract=off \
    -ffunction-sections -fdata-sections -fno-access-control -std=c++17 \
    -I "$RUNNER_TEMP/tess-generated" -I "$TESS_ORACLE_DIR/include/leptonica" \
    -I "$upstream/src/ccutil" -I "$upstream/src/ccstruct" -I "$upstream/src/textord" \
    -I "$upstream/src/viewer" -I "$upstream/include" \
    tests/native/blobbox/harness.cpp \
    "$upstream/src/ccstruct/blobbox.cpp" "$upstream/src/ccstruct/stepblob.cpp" \
    "$upstream/src/ccstruct/werd.cpp" "$upstream/src/ccstruct/ocrrow.cpp" \
    "$upstream/src/ccstruct/ocrblock.cpp" "$upstream/src/ccstruct/ocrpara.cpp" \
    "$upstream/src/ccstruct/quspline.cpp" "$upstream/src/ccstruct/quadlsq.cpp" \
    "$upstream/src/ccstruct/linlsq.cpp" "$upstream/src/ccstruct/statistc.cpp" \
    "$upstream/src/ccstruct/coutln.cpp" "$upstream/src/ccstruct/image.cpp" \
    "$upstream/src/ccstruct/mod128.cpp" "$upstream/src/ccstruct/pdblock.cpp" \
    "$upstream/src/ccstruct/points.cpp" "$upstream/src/ccstruct/polyblk.cpp" \
    "$upstream/src/ccstruct/rect.cpp" \
    "$upstream/src/textord/scanedg.cpp" "$upstream/src/textord/edgloop.cpp" \
    "$upstream/src/ccutil/errcode.cpp" \
    "$upstream/src/ccutil/tprintf.cpp" "$upstream/src/ccutil/params.cpp" \
    "$upstream/src/ccutil/serialis.cpp" \
    -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" \
    -Wl,--gc-sections -lleptonica -o "$RUNNER_TEMP/blobbox-harness"
mkdir -p "$output"
# Leptonica and the harness report problems on stderr; summarize instead of flooding the log.
"$RUNNER_TEMP/blobbox-harness" "$binarize" "$output" 2> "$RUNNER_TEMP/blobbox-harness.err"
sort "$RUNNER_TEMP/blobbox-harness.err" | uniq -c | head -20
tail -n 1 "$output/blobbox-expected.txt" | grep -q '^END '
