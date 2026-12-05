#!/usr/bin/env bash
# Build the topitch reference harness against the pinned Tesseract and Leptonica sources.
# Usage: build.sh OUT_DIR
set -euo pipefail
: "${RUNNER_TEMP:?RUNNER_TEMP must be set}"
: "${TESS_ORACLE_DIR:?TESS_ORACLE_DIR must be set}"
output="${1:?output directory}"
upstream="$RUNNER_TEMP/tesseract"
test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28

objdir="$RUNNER_TEMP/topitch-obj"
rm -rf "$objdir"
mkdir -p "$objdir"
cflags=(-DNDEBUG -DGRAPHICS_DISABLED -DDISABLED_LEGACY_ENGINE -O2 -ffp-contract=off
        -ffunction-sections -fdata-sections -fno-access-control -std=c++17
        -I "$RUNNER_TEMP/tess-generated" -I "$TESS_ORACLE_DIR/include/leptonica"
        -I "$upstream/src/ccutil" -I "$upstream/src/ccstruct" -I "$upstream/src/textord"
        -I "$upstream/src/viewer" -I "$upstream/include" -I "$upstream/src/ccmain"
        -I "$upstream/src/classify" -I "$upstream/src/dict" -I "$upstream/src/arch"
        -I "$upstream/src/lstm" -I "$upstream/src/cutil" -I "$upstream/src/wordrec"
        -I "$upstream/src/api")

sources=()
for dir in textord ccstruct ccutil; do
  for f in "$upstream"/src/$dir/*.cpp; do
    case "$f" in
      */ccutil/ambigs.cpp) ;;
      *) sources+=("$f") ;;
    esac
  done
done
export objdir
export cflags_str="${cflags[*]}"
printf '%s\n' "${sources[@]}" | xargs -P "$(nproc)" -I{} bash -c '
  src="$1"
  obj="$objdir/$(basename "$(dirname "$src")")_$(basename "$src" .cpp).o"
  g++ -c $cflags_str "$src" -o "$obj"' _ {}
g++ "${cflags[@]}" tests/native/topitch/harness.cpp -c -o "$objdir/harness.o"
g++ "$objdir"/*.o \
    -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" \
    -Wl,--gc-sections -lleptonica -pthread -o "$RUNNER_TEMP/topitch-harness"
mkdir -p "$output"
"$RUNNER_TEMP/topitch-harness" "$output/topitch-expected.txt" 2> "$RUNNER_TEMP/topitch-harness.err"
sort "$RUNNER_TEMP/topitch-harness.err" | uniq -c | head -20
tail -n 1 "$output/topitch-expected.txt" | grep -q '^END$'
