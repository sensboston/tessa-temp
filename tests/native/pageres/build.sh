#!/usr/bin/env bash
# Builds the page results oracle (tests/native/pageres/harness.cpp) against the pinned Tesseract and
# Leptonica sources and runs it. Usage: build.sh BINARIZE_DIR WERD_DIR OUT_DIR
#
# The harness links the real pageres.cpp, boxword.cpp, rejctmap.cpp, seam.cpp, split.cpp and blamer.cpp
# and the sources they need (blobs, normalis, werd, ocrrow, ocrblock, ratngs, matrix, unicharset and the
# ccutil files). The link uses --gc-sections, so the parts of these files that need classes the harness
# does not link (classification) are dropped, none of them is called.
#
# Environment (all but the first three have defaults for the CI reference job):
#   TESS_ORACLE_DIR  native oracle: lib/libleptonica (and include/leptonica)
#   TESS_CORPUS_DIR  corpus with the models (the eng and ara unicharsets are read)
#   RUNNER_TEMP      scratch directory; $RUNNER_TEMP/tesseract is the upstream clone made by
#                    040-list-reference.sh and $RUNNER_TEMP/tess-generated has the generated version.h
#   TESS_SRC, TESS_GENERATED, LEPTONICA_INCLUDE, LEPTONICA_LIB  override the locations above
# BINARIZE_DIR holds the binarized corpus pages, WERD_DIR the output of the werd reference (its
# synthetic page images are read).
set -euo pipefail
: "${RUNNER_TEMP:?}"
: "${TESS_CORPUS_DIR:?}"
binarize="${1:?binarize reference directory}"
werd="${2:?werd reference directory}"
output="${3:?output directory}"
upstream="${TESS_SRC:-$RUNNER_TEMP/tesseract}"
generated="${TESS_GENERATED:-$RUNNER_TEMP/tess-generated}"
leptonica_include="${LEPTONICA_INCLUDE:-${TESS_ORACLE_DIR:?}/include/leptonica}"
leptonica_lib="${LEPTONICA_LIB:--L ${TESS_ORACLE_DIR:-.}/lib -Wl,-rpath,${TESS_ORACLE_DIR:-.}/lib -lleptonica}"
src="$upstream/src"
test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28

g++ -DNDEBUG -DGRAPHICS_DISABLED -DDISABLED_LEGACY_ENGINE -O2 -ffp-contract=off \
    -ffunction-sections -fdata-sections -fno-access-control -std=c++17 \
    -I "$generated" -I "$leptonica_include" \
    -I "$src/ccutil" -I "$src/ccstruct" -I "$src/textord" -I "$src/viewer" -I "$src/dict" \
    -I "$upstream/include" \
    tests/native/pageres/harness.cpp \
    "$src/ccstruct/pageres.cpp" "$src/ccstruct/boxword.cpp" "$src/ccstruct/rejctmap.cpp" \
    "$src/ccstruct/seam.cpp" "$src/ccstruct/split.cpp" "$src/ccstruct/blamer.cpp" \
    "$src/ccstruct/ratngs.cpp" "$src/ccstruct/matrix.cpp" "$src/ccstruct/blobs.cpp" \
    "$src/ccstruct/normalis.cpp" "$src/ccstruct/linlsq.cpp" "$src/ccstruct/coutln.cpp" \
    "$src/ccstruct/ocrblock.cpp" "$src/ccstruct/ocrrow.cpp" "$src/ccstruct/ocrpara.cpp" \
    "$src/ccstruct/werd.cpp" "$src/ccstruct/stepblob.cpp" "$src/ccstruct/pdblock.cpp" \
    "$src/ccstruct/polyblk.cpp" "$src/ccstruct/quspline.cpp" "$src/ccstruct/quadlsq.cpp" \
    "$src/ccstruct/image.cpp" "$src/ccstruct/mod128.cpp" "$src/ccstruct/points.cpp" \
    "$src/ccstruct/rect.cpp" \
    "$src/textord/scanedg.cpp" "$src/textord/edgloop.cpp" \
    "$src/ccutil/unicharset.cpp" "$src/ccutil/unichar.cpp" "$src/ccutil/unicharmap.cpp" \
    "$src/ccutil/tessdatamanager.cpp" "$src/ccutil/serialis.cpp" "$src/ccutil/errcode.cpp" \
    "$src/ccutil/tprintf.cpp" "$src/ccutil/params.cpp" \
    $leptonica_lib -Wl,--gc-sections -o "$RUNNER_TEMP/pageres-harness"

mkdir -p "$output"
# Leptonica and the harness report problems on stderr; summarize instead of flooding the log.
"$RUNNER_TEMP/pageres-harness" "$binarize" "$werd" \
    "$TESS_CORPUS_DIR/models/tessdata_fast/eng.traineddata" \
    "$TESS_CORPUS_DIR/models/tessdata_fast/ara.traineddata" "$output" 2> "$RUNNER_TEMP/pageres-harness.err"
sort "$RUNNER_TEMP/pageres-harness.err" | uniq -c | head -20
tail -n 1 "$output/pageres-expected.txt" | grep -q '^END '
