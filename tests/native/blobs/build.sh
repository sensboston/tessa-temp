#!/usr/bin/env bash
# Build the blob / outline / denorm oracle against the pinned Tesseract and Leptonica sources and
# run it. Usage: build.sh BINARIZE_DIR WERD_DIR OUT_DIR
#
# The harness links the real blobs.cpp (TBLOB, TESSLINE, EDGEPT, TWERD and the polygonal
# approximation) and normalis.cpp (DENORM). The link uses --gc-sections, so parts of the linked files
# that need classes the harness does not link are dropped, none of them is called.
#
# Environment: TESS_ORACLE_DIR (lib/libleptonica and include/leptonica), RUNNER_TEMP (scratch
# directory; $RUNNER_TEMP/tesseract is the upstream clone made by 040-list-reference.sh and
# $RUNNER_TEMP/tess-generated has the generated version.h).
set -euo pipefail
: "${RUNNER_TEMP:?}"
: "${TESS_ORACLE_DIR:?}"
binarize="${1:?binarize reference directory}"
werd="${2:?werd reference directory}"
output="${3:?output directory}"
upstream="$RUNNER_TEMP/tesseract"
src="$upstream/src"
test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
g++ -DNDEBUG -DGRAPHICS_DISABLED -DDISABLED_LEGACY_ENGINE -O2 -ffp-contract=off \
    -ffunction-sections -fdata-sections -fno-access-control -std=c++17 \
    -I "$RUNNER_TEMP/tess-generated" -I "$TESS_ORACLE_DIR/include/leptonica" \
    -I "$src/ccutil" -I "$src/ccstruct" -I "$src/textord" -I "$src/viewer" -I "$src/dict" \
    -I "$upstream/include" \
    tests/native/blobs/harness.cpp \
    "$src/ccstruct/blobs.cpp" "$src/ccstruct/normalis.cpp" "$src/ccstruct/linlsq.cpp" \
    "$src/ccstruct/stepblob.cpp" "$src/ccstruct/werd.cpp" \
    "$src/ccstruct/ocrrow.cpp" "$src/ccstruct/ocrblock.cpp" \
    "$src/ccstruct/ocrpara.cpp" "$src/ccstruct/quspline.cpp" \
    "$src/ccstruct/quadlsq.cpp" \
    "$src/ccstruct/coutln.cpp" "$src/ccstruct/image.cpp" \
    "$src/ccstruct/mod128.cpp" "$src/ccstruct/pdblock.cpp" \
    "$src/ccstruct/points.cpp" "$src/ccstruct/polyblk.cpp" \
    "$src/ccstruct/rect.cpp" \
    "$src/textord/scanedg.cpp" "$src/textord/edgloop.cpp" \
    "$src/ccutil/unicharset.cpp" "$src/ccutil/unichar.cpp" "$src/ccutil/unicharmap.cpp" \
    "$src/ccutil/tessdatamanager.cpp" "$src/ccutil/serialis.cpp" "$src/ccutil/errcode.cpp" \
    "$src/ccutil/tprintf.cpp" "$src/ccutil/params.cpp" \
    -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" \
    -Wl,--gc-sections -lleptonica -o "$RUNNER_TEMP/blobs-harness"
mkdir -p "$output"
# Leptonica and the harness report problems on stderr; summarize instead of flooding the log.
"$RUNNER_TEMP/blobs-harness" "$binarize" "$werd" "$output" 2> "$RUNNER_TEMP/blobs-harness.err"
sort "$RUNNER_TEMP/blobs-harness.err" | uniq -c | head -20
tail -n 1 "$output/blobs-expected.txt" | grep -q '^END '
