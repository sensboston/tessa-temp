#!/usr/bin/env bash
# Build the polygon block oracle against the pinned Tesseract and Leptonica sources and run it.
# Usage: build.sh OUTPUT_FILE SCENARIO_COUNT
set -euo pipefail
: "${RUNNER_TEMP:?}"
: "${TESS_ORACLE_DIR:?}"
output="${1:?output file}"
count="${2:?scenario count}"
upstream="$RUNNER_TEMP/tesseract"
test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
g++ -DNDEBUG -DGRAPHICS_DISABLED -DDISABLED_LEGACY_ENGINE -O2 -ffp-contract=off \
    -ffunction-sections -fdata-sections -fno-access-control -std=c++17 \
    -I "$RUNNER_TEMP/tess-generated" -I "$TESS_ORACLE_DIR/include/leptonica" \
    -I "$upstream/src/ccutil" -I "$upstream/src/ccstruct" \
    -I "$upstream/src/viewer" -I "$upstream/include" \
    tests/native/polyblk/harness.cpp \
    "$upstream/src/ccstruct/polyblk.cpp" "$upstream/src/ccstruct/pdblock.cpp" \
    "$upstream/src/ccstruct/points.cpp" "$upstream/src/ccstruct/rect.cpp" \
    "$upstream/src/ccutil/errcode.cpp" "$upstream/src/ccutil/tprintf.cpp" \
    "$upstream/src/ccutil/params.cpp" "$upstream/src/ccutil/serialis.cpp" \
    -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" \
    -Wl,--gc-sections -lleptonica -o "$RUNNER_TEMP/polyblk-harness"
# Leptonica reports a failed pixCreate (zero-size mask) on stderr; summarize instead of flooding the log.
"$RUNNER_TEMP/polyblk-harness" "$output" "$count" 2> "$RUNNER_TEMP/polyblk-harness.err"
sort "$RUNNER_TEMP/polyblk-harness.err" | uniq -c
test "$(grep -c '^S ' "$output")" -eq "$count"
