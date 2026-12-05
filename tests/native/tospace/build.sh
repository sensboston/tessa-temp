#!/usr/bin/env bash
# Build the tospace oracle against the pinned Tesseract and Leptonica sources and run it.
# Usage: build.sh BINARIZE_DIR OUT_DIR
#
# The harness links the whole real textord, ccstruct and ccutil sources: the real TextordPage runs
# find_components, make_rows (or make_single_row), the baselines and compute_fixed_pitch. Three
# calls are wrapped with ld --wrap on the mangled names, which are checked below:
#   compute_fixed_pitch  the wrapper calls the real function with the same arguments and then
#                        takes the state and starts the scenarios (nothing is substituted);
#   make_words           the wrapper calls the real function and then dumps the result;
#   make_single_word     the wrapper dumps the state, calls the real function and dumps the result.
set -euo pipefail
: "${RUNNER_TEMP:?}"
: "${TESS_ORACLE_DIR:?}"
binarize="${1:?binarize reference directory}"
output="${2:?output directory}"
upstream="$RUNNER_TEMP/tesseract"
test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28

objdir="${TOSPACE_OBJDIR:-$RUNNER_TEMP/tospace-obj}"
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

# The mangled names that the harness wraps must be the ones that the real files call.
nm "$objdir/textord_wordseg.o" > "$objdir/wordseg.nm"
nm "$objdir/textord_textord.o" > "$objdir/textord.nm"
grep -q " U _ZN9tesseract19compute_fixed_pitchENS_6ICOORDEPNS_13TO_BLOCK_LISTEfb\$" "$objdir/wordseg.nm"
grep -q " U _ZN9tesseract10make_wordsEPNS_7TextordENS_6ICOORDEfPNS_13TO_BLOCK_LISTE\$" "$objdir/textord.nm"
grep -q " U _ZN9tesseract16make_single_wordEbPNS_11TO_ROW_LISTEPNS_8ROW_LISTE\$" "$objdir/textord.nm"

harness_obj="$RUNNER_TEMP/tospace-harness.o"
g++ "${cflags[@]}" tests/native/tospace/harness.cpp -c -o "$harness_obj"
g++ "$objdir"/*.o "$harness_obj" \
    -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" \
    -Wl,--gc-sections \
    -Wl,--wrap=_ZN9tesseract19compute_fixed_pitchENS_6ICOORDEPNS_13TO_BLOCK_LISTEfb \
    -Wl,--wrap=_ZN9tesseract10make_wordsEPNS_7TextordENS_6ICOORDEfPNS_13TO_BLOCK_LISTE \
    -Wl,--wrap=_ZN9tesseract16make_single_wordEbPNS_11TO_ROW_LISTEPNS_8ROW_LISTE \
    -lleptonica -o "$RUNNER_TEMP/tospace-harness"
mkdir -p "$output"
# Leptonica and the harness report problems on stderr; summarize instead of flooding the log.
"$RUNNER_TEMP/tospace-harness" "$binarize" "$output" 2> "$RUNNER_TEMP/tospace-harness.err"
sort "$RUNNER_TEMP/tospace-harness.err" | uniq -c | head -20
tail -n 1 "$output/tospace-expected.txt" | grep -q '^END '
