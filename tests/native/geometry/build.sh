#!/usr/bin/env bash
# Build the geometry oracle against the pinned Tesseract and Leptonica sources.
set -euo pipefail
: "${RUNNER_TEMP:?}"
: "${TESS_ORACLE_DIR:?}"
upstream="$RUNNER_TEMP/tesseract"
test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
g++ -DNDEBUG -DGRAPHICS_DISABLED -DDISABLED_LEGACY_ENGINE -O2 -ffp-contract=off \
    -ffunction-sections -fdata-sections -std=c++17 \
    -I "$RUNNER_TEMP/tess-generated" -I "$TESS_ORACLE_DIR/include/leptonica" \
    -I "$upstream/src/ccutil" -I "$upstream/src/ccstruct" \
    -I "$upstream/src/viewer" -I "$upstream/include" \
    tests/native/geometry/harness.cpp \
    "$upstream/src/ccstruct/points.cpp" "$upstream/src/ccstruct/rect.cpp" \
    "$upstream/src/ccstruct/mod128.cpp" \
    -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" \
    -Wl,--gc-sections -lleptonica -o "$RUNNER_TEMP/geometry-harness"
"$RUNNER_TEMP/geometry-harness" "$RUNNER_TEMP/geometry-expected.txt"
test "$(wc -l < "$RUNNER_TEMP/geometry-expected.txt")" -eq 10000
g++ -O2 -std=c++17 -fno-builtin-atan2f tests/native/geometry/atan2f.cpp -lm -o "$RUNNER_TEMP/geometry-atan2f"
"$RUNNER_TEMP/geometry-atan2f" "$RUNNER_TEMP/geometry-atan2f-expected.txt"
test "$(wc -l < "$RUNNER_TEMP/geometry-atan2f-expected.txt")" -eq 1000000
