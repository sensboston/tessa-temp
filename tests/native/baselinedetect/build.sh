#!/usr/bin/env bash
# Build the baselinedetect oracle against the pinned Tesseract and Leptonica sources and run it.
# Usage: build.sh BINARIZE_DIR OUT_DIR
#
# The harness links the whole real textord, ccstruct and ccutil sources: the real TextordPage runs
# find_components and make_rows (or make_single_row) on every page. The only wrapped call is the
# constructor of BaselineDetect (ld --wrap on the mangled name, which is checked below): the wrapper
# of the harness gets the real TO_BLOCK_LIST, writes its state, and runs the scenarios in forked
# children, which call the REAL constructor and the real members of baselinedetect.cpp.
set -euo pipefail
: "${RUNNER_TEMP:?}"
: "${TESS_ORACLE_DIR:?}"
binarize="${1:?binarize reference directory}"
output="${2:?output directory}"
upstream="${TESS_UPSTREAM_DIR:-$RUNNER_TEMP/tesseract}"
generated="${TESS_GENERATED_DIR:-$RUNNER_TEMP/tess-generated}"
test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28

objdir="$RUNNER_TEMP/baselinedetect-obj"
rm -rf "$objdir"
mkdir -p "$objdir"
cflags=(-DNDEBUG -DGRAPHICS_DISABLED -DDISABLED_LEGACY_ENGINE -O2 -ffp-contract=off
        -ffunction-sections -fdata-sections -fno-access-control -std=c++17
        -I "$generated" -I "$TESS_ORACLE_DIR/include/leptonica"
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
  g++ -c $cflags_str "$src" -o "$obj"' _ {}

# The mangled name that the harness wraps must be the one that textord.cpp calls.
nm "$objdir/textord_textord.o" > "$objdir/textord.nm"
grep -q " U _ZN9tesseract14BaselineDetectC1EiRKNS_6FCOORDEPNS_13TO_BLOCK_LISTE\$" "$objdir/textord.nm"

g++ "${cflags[@]}" tests/native/baselinedetect/harness.cpp -c -o "$objdir/harness.o"
g++ "$objdir"/*.o \
    -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" \
    -Wl,--gc-sections \
    -Wl,--wrap=_ZN9tesseract14BaselineDetectC1EiRKNS_6FCOORDEPNS_13TO_BLOCK_LISTE \
    -lleptonica -o "$RUNNER_TEMP/baselinedetect-harness"
mkdir -p "$output"
# Leptonica and the harness report problems on stderr; summarize instead of flooding the log.
"$RUNNER_TEMP/baselinedetect-harness" "$binarize" "$output" 2> "$RUNNER_TEMP/baselinedetect-harness.err"
sort "$RUNNER_TEMP/baselinedetect-harness.err" | uniq -c | head -20
tail -n 1 "$output/baselinedetect-expected.txt" | grep -q '^END '
