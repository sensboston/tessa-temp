#!/usr/bin/env bash
# Build the M4.7 oracle against the pinned Tesseract and Leptonica sources and run it. EquationDetectBase
# has no executable non-debug body in upstream 5.5.5; its abstract managed contract is source-only.
# Usage: build.sh BINARIZE_DIR OUT_DIR
#
# The harness links real upstream textord, ccstruct and ccutil sources, as tests/native/tordmain does.
# The three TextordPage stages that it never reaches are redirected with ld --wrap.
set -euo pipefail
: "${RUNNER_TEMP:?}"
: "${TESS_ORACLE_DIR:?}"
binarize="${1:?binarize reference directory}"
output="${2:?output directory}"
upstream="$RUNNER_TEMP/tesseract"
test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28

objdir="$RUNNER_TEMP/m47-obj"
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

# The wrapped functions must be the ones textord.cpp calls.
nm "$objdir/textord_textord.o" > "$objdir/textord.nm"
for sym in _ZN9tesseract9make_rowsENS_6ICOORDEPNS_13TO_BLOCK_LISTE \
           _ZN9tesseract15make_single_rowEbPNS_8TO_BLOCKEPNS_13TO_BLOCK_LISTE \
           _ZN9tesseract14BaselineDetectC1EiRKNS_6FCOORDEPNS_13TO_BLOCK_LISTE; do
  grep -q " U $sym\$" "$objdir/textord.nm"
done

g++ "${cflags[@]}" tests/native/m47/harness.cpp -c -o "$objdir/harness.o"
g++ "$objdir"/*.o \
    -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" \
    -Wl,--gc-sections \
    -Wl,--wrap=_ZN9tesseract9make_rowsENS_6ICOORDEPNS_13TO_BLOCK_LISTE \
    -Wl,--wrap=_ZN9tesseract15make_single_rowEbPNS_8TO_BLOCKEPNS_13TO_BLOCK_LISTE \
    -Wl,--wrap=_ZN9tesseract14BaselineDetectC1EiRKNS_6FCOORDEPNS_13TO_BLOCK_LISTE \
    -lleptonica -o "$RUNNER_TEMP/m47-harness"
mkdir -p "$output"
set +e
"$RUNNER_TEMP/m47-harness" "$binarize" "$output" 2> "$RUNNER_TEMP/m47-harness.err"
status=$?
set -e
sort "$RUNNER_TEMP/m47-harness.err" | uniq -c | head -20
tail -n 25 "$RUNNER_TEMP/m47-harness.err"
test "$status" -eq 0
tail -n 1 "$output/m47-expected.txt" | grep -q '^END 10$'
