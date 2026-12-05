#!/usr/bin/env bash
# Builds the ratings harness (tests/native/ratngs/harness.cpp) against the pinned Tesseract and
# Leptonica sources and writes the reference file. Usage: build.sh OUT_DIR
#
# The harness links the real ratngs.cpp, matrix.cpp and blobs.cpp (TBLOB and TWERD, for
# WERD_CHOICE::SetScriptPositions). The link uses --gc-sections, so the parts of these files that
# need classes the harness does not link (normalization, classification) are dropped, none of
# them is called.
#
# Environment (all but the first have defaults for the CI reference job):
#   TESS_ORACLE_DIR  native oracle: lib/libleptonica (and include/leptonica)
#   TESS_CORPUS_DIR  corpus with the models
#   RUNNER_TEMP      scratch directory; $RUNNER_TEMP/tesseract is the upstream clone made by
#                    040-list-reference.sh and $RUNNER_TEMP/tess-generated has the generated version.h
#   TESS_SRC, TESS_GENERATED, LEPTONICA_INCLUDE, LEPTONICA_LIB  override the locations above
# The output has one section per source of the unicharset, started by a MODEL line with the seed
# and the number of scenarios; the managed test reads these lines.
set -euo pipefail
: "${RUNNER_TEMP:?}"
: "${TESS_CORPUS_DIR:?}"
output="${1:?output directory}"
upstream="${TESS_SRC:-$RUNNER_TEMP/tesseract}"
generated="${TESS_GENERATED:-$RUNNER_TEMP/tess-generated}"
leptonica_include="${LEPTONICA_INCLUDE:-${TESS_ORACLE_DIR:?}/include/leptonica}"
leptonica_lib="${LEPTONICA_LIB:--L ${TESS_ORACLE_DIR:-.}/lib -Wl,-rpath,${TESS_ORACLE_DIR:-.}/lib -lleptonica}"
scenarios="${RATNGS_SCENARIOS:-500}"
src="$upstream/src"

g++ -DNDEBUG -DGRAPHICS_DISABLED -DDISABLED_LEGACY_ENGINE -O2 -ffp-contract=off \
    -ffunction-sections -fdata-sections -fno-access-control -std=c++17 \
    -I "$generated" -I "$leptonica_include" \
    -I "$src/ccutil" -I "$src/ccstruct" -I "$src/textord" -I "$src/viewer" -I "$src/dict" \
    -I "$upstream/include" \
    tests/native/ratngs/harness.cpp \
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
    $leptonica_lib -Wl,--gc-sections -o "$RUNNER_TEMP/ratngs-harness"

mkdir -p "$output"
expected="$output/ratngs-expected.txt"
: > "$expected"
index=0
for set_name in tessdata_fast tessdata_best; do
  for lang in eng hin ara; do
    index=$((index + 1))
    seed=$((1000 + index))
    echo "MODEL models/$set_name/$lang.traineddata $seed $scenarios" >> "$expected"
    "$RUNNER_TEMP/ratngs-harness" model "$TESS_CORPUS_DIR/models/$set_name/$lang.traineddata" \
        "$seed" "$scenarios" >> "$expected"
  done
done
index=$((index + 1))
seed=$((1000 + index))
echo "MODEL models/tessdata_fast/chi_sim.traineddata $seed $scenarios" >> "$expected"
"$RUNNER_TEMP/ratngs-harness" model "$TESS_CORPUS_DIR/models/tessdata_fast/chi_sim.traineddata" \
    "$seed" "$scenarios" >> "$expected"
index=$((index + 1))
seed=$((1000 + index))
echo "SYNTHETIC $seed $scenarios" >> "$expected"
"$RUNNER_TEMP/ratngs-harness" synthetic "$seed" "$scenarios" >> "$expected"
echo "END" >> "$expected"
tail -n 1 "$expected" | grep -q '^END$'
