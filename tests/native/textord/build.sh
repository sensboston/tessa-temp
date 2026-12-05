#!/usr/bin/env bash
# Build the blkocc/underlin/fpchop/sortflts oracle against the pinned Tesseract and Leptonica sources.
# Usage: build.sh BINARIZE_DIR OUT_DIR
set -euo pipefail
: "${RUNNER_TEMP:?RUNNER_TEMP must be set}"
: "${TESS_ORACLE_DIR:?TESS_ORACLE_DIR must be set}"
binarize="${1:?binarized corpus reference directory}"
output="${2:?output directory}"
upstream="$RUNNER_TEMP/tesseract"
test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
src="$upstream/src"

g++ -DNDEBUG -DGRAPHICS_DISABLED -DDISABLED_LEGACY_ENGINE -O2 -g -rdynamic -ffp-contract=off \
    -ffunction-sections -fdata-sections -fno-access-control -std=c++17 \
    -I "$RUNNER_TEMP/tess-generated" -I "$TESS_ORACLE_DIR/include/leptonica" \
    -I "$src/ccutil" -I "$src/ccstruct" -I "$src/textord" -I "$src/viewer" \
    -I "$upstream/include" \
    tests/native/textord/harness.cpp \
    "$src/textord/blkocc.cpp" "$src/textord/underlin.cpp" \
    "$src/textord/scanedg.cpp" "$src/textord/edgloop.cpp" "$src/textord/sortflts.cpp" \
    "$src/ccstruct/blobbox.cpp" "$src/ccstruct/stepblob.cpp" "$src/ccstruct/werd.cpp" \
    "$src/ccstruct/ocrrow.cpp" "$src/ccstruct/ocrblock.cpp" "$src/ccstruct/quspline.cpp" \
    "$src/ccstruct/quadlsq.cpp" "$src/ccstruct/linlsq.cpp" "$src/ccstruct/coutln.cpp" \
    "$src/ccstruct/image.cpp" "$src/ccstruct/mod128.cpp" "$src/ccstruct/pdblock.cpp" \
    "$src/ccstruct/points.cpp" "$src/ccstruct/polyblk.cpp" "$src/ccstruct/rect.cpp" \
    "$src/ccstruct/statistc.cpp" \
    "$src/ccutil/errcode.cpp" "$src/ccutil/tprintf.cpp" "$src/ccutil/params.cpp" \
    "$src/ccutil/serialis.cpp" \
    -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" \
    -Wl,--gc-sections -lleptonica -pthread -o "$RUNNER_TEMP/textord-harness"
mkdir -p "$output"
if ! TESS_FPCHOP_TRACE=1 "$RUNNER_TEMP/textord-harness" "$binarize" "$output" \
    2> "$RUNNER_TEMP/textord-harness.err"; then
  cat "$RUNNER_TEMP/textord-harness.err" >&2
  exit 1
fi
sort "$RUNNER_TEMP/textord-harness.err" | uniq -c | sed -n '1,20p'
wc -l "$output"/*-expected.txt
grep -q '^END 15$' "$output/blkocc-expected.txt"
grep -q '^END 15$' "$output/underlin-expected.txt"
tail -n 1 "$output/sortflts-expected.txt" | grep -q '^END$'
grep -q '^DIRECT 1$' "$output/fpchop-expected.txt"
grep -q '^CHOP notch_min_runs.middle_error0 ' "$output/fpchop-expected.txt"
grep -q '^SPLIT notch_min_runs.middle_error0 ' "$output/fpchop-expected.txt"
grep -q '^CBLOB notch_min_runs.middle_error0 ' "$output/fpchop-expected.txt"
grep -q '^SPLIT_TO_BLOB notch_min_runs.middle_error0 ' "$output/fpchop-expected.txt"
grep -q '^MONO touching_rect ' "$output/fpchop-expected.txt"
grep -q '^MONO touching_runs ' "$output/fpchop-expected.txt"
tail -n 1 "$output/fpchop-expected.txt" | grep -q '^END$'
