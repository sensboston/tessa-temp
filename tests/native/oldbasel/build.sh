#!/usr/bin/env bash
# Build the oldbasel oracle against the pinned Tesseract and Leptonica sources and run it.
# Usage: build.sh BINARIZE_DIR OUT_DIR
#
# The harness links the whole real textord, ccstruct and ccutil sources. The real TextordPage calls
# make_rows, make_single_row and the BaselineDetect constructor; those are wrapped as in the makerow
# harness (ld --wrap on the mangled names, checked below). Textord::make_old_baselines is NOT wrapped:
# the harness calls it directly, and --wrap would redirect that call too.
set -euo pipefail
: "${RUNNER_TEMP:?}"
: "${TESS_ORACLE_DIR:?}"
binarize="${1:?binarize reference directory}"
output="${2:?output directory}"
upstream="$RUNNER_TEMP/tesseract"
test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28

objdir="$RUNNER_TEMP/oldbasel-obj"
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

# The mangled names that the harness wraps must be the ones that the callers use.
nm "$objdir/textord_textord.o" > "$objdir/textord.nm"
for sym in _ZN9tesseract9make_rowsENS_6ICOORDEPNS_13TO_BLOCK_LISTE \
           _ZN9tesseract15make_single_rowEbPNS_8TO_BLOCKEPNS_13TO_BLOCK_LISTE \
           _ZN9tesseract14BaselineDetectC1EiRKNS_6FCOORDEPNS_13TO_BLOCK_LISTE; do
  grep -q " U $sym\$" "$objdir/textord.nm"
done
nm "$objdir/textord_oldbasel.o" > "$objdir/oldbasel.nm"
grep -q " T _ZN9tesseract7Textord18make_old_baselinesEPNS_8TO_BLOCKEf\$" "$objdir/oldbasel.nm"

g++ "${cflags[@]}" tests/native/oldbasel/harness.cpp -c -o "$objdir/harness.o"
g++ "$objdir"/*.o \
    -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" \
    -Wl,--gc-sections \
    -Wl,--wrap=_ZN9tesseract9make_rowsENS_6ICOORDEPNS_13TO_BLOCK_LISTE \
    -Wl,--wrap=_ZN9tesseract15make_single_rowEbPNS_8TO_BLOCKEPNS_13TO_BLOCK_LISTE \
    -Wl,--wrap=_ZN9tesseract14BaselineDetectC1EiRKNS_6FCOORDEPNS_13TO_BLOCK_LISTE \
    -lleptonica -o "$RUNNER_TEMP/oldbasel-harness"
mkdir -p "$output"
# Leptonica and the harness report problems on stderr; summarize instead of flooding the log.
"$RUNNER_TEMP/oldbasel-harness" "$binarize" "$output" 2> "$RUNNER_TEMP/oldbasel-harness.err"
sort "$RUNNER_TEMP/oldbasel-harness.err" | uniq -c | sort -rn > "$RUNNER_TEMP/oldbasel-harness.sum"
wc -l < "$RUNNER_TEMP/oldbasel-harness.sum"
head -20 "$RUNNER_TEMP/oldbasel-harness.sum"
tail -n 1 "$output/oldbasel-expected.txt" | grep -q '^END '
