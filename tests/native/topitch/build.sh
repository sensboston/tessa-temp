#!/usr/bin/env bash
# Build the topitch oracle against the pinned Tesseract and Leptonica sources and run it.
# Usage: build.sh BINARIZE_DIR MONO_DIR OUT_DIR
#
# The harness links the whole real textord, ccstruct and ccutil sources: the real TextordPage runs
# find_components, make_rows (or make_single_row) and the baselines, and the real compute_fixed_pitch
# (topitch.cpp with pithsync.cpp and pitsync1.cpp) decides on every block and row. One call is
# wrapped with ld --wrap on the mangled name, which is checked below:
#   compute_fixed_pitch  the wrapper writes the state of the TO_BLOCKs, forks the scenarios (each child
#                        calls the real compute_fixed_pitch with the same arguments) and stops the run.
set -euo pipefail
: "${RUNNER_TEMP:?}"
: "${TESS_ORACLE_DIR:?}"
binarize="${1:?binarize reference directory}"
mono="${2:?directory of the monospaced pages}"
output="${3:?output directory}"
upstream="$RUNNER_TEMP/tesseract"
test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28

objdir="${TOPITCH_OBJDIR:-$RUNNER_TEMP/topitch-obj}"
mkdir -p "$objdir"
cflags=(-DNDEBUG -DGRAPHICS_DISABLED -DDISABLED_LEGACY_ENGINE -O2 -ffp-contract=off
        -ffunction-sections -fdata-sections -fno-access-control -std=c++17
        -I "$RUNNER_TEMP/tess-generated" -I "$TESS_ORACLE_DIR/include/leptonica"
        -I "$upstream/src/ccutil" -I "$upstream/src/ccstruct" -I "$upstream/src/textord"
        -I "$upstream/src/viewer" -I "$upstream/include" -I "$upstream/src/ccmain"
        -I "$upstream/src/classify" -I "$upstream/src/dict" -I "$upstream/src/arch"
        -I "$upstream/src/lstm" -I "$upstream/src/cutil" -I "$upstream/src/wordrec"
        -I "$upstream/src/api")

# ccutil/ambigs.cpp belongs to the legacy engine.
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
  if [ ! -f "$obj" ]; then g++ -c $cflags_str "$src" -o "$obj"; fi' _ {}

# The mangled name that the harness wraps must be the one that the real wordseg.cpp calls.
nm "$objdir/textord_wordseg.o" > "$objdir/wordseg.nm"
grep -q " U _ZN9tesseract19compute_fixed_pitchENS_6ICOORDEPNS_13TO_BLOCK_LISTEfb\$" "$objdir/wordseg.nm"

harness_obj="$RUNNER_TEMP/topitch-harness.o"
g++ "${cflags[@]}" tests/native/topitch/harness.cpp -c -o "$harness_obj"
g++ "$objdir"/*.o "$harness_obj" \
    -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" \
    -Wl,--gc-sections \
    -Wl,--wrap=_ZN9tesseract19compute_fixed_pitchENS_6ICOORDEPNS_13TO_BLOCK_LISTEfb \
    -lleptonica -o "$RUNNER_TEMP/topitch-harness"
mkdir -p "$output"
# Leptonica and the harness report problems on stderr; summarize instead of flooding the log.
"$RUNNER_TEMP/topitch-harness" "$binarize" "$mono" "$output" 2> "$RUNNER_TEMP/topitch-harness.err"
sort "$RUNNER_TEMP/topitch-harness.err" | uniq -c | head -20
tail -n 1 "$output/topitch-expected.txt" | grep -q '^END '
