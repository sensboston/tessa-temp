#!/usr/bin/env bash
# Builds the dictionary harness (tests/native/dict/harness.cpp) against the pinned Tesseract and
# Leptonica sources and writes the reference files. Usage: build.sh OUT_DIR
#
# The harness links the real dict.cpp, context.cpp, stopper.cpp, hyphen.cpp, dawg.cpp, trie.cpp,
# dawg_cache.cpp, ratngs.cpp and matrix.cpp, plus the sources they need. The link uses --gc-sections,
# so the parts of these files that need classes the harness does not link are dropped (none of them is
# called). -fno-access-control lets the harness dump the private state of Dict and Trie.
#
# Environment (all but the first have defaults for the CI reference job):
#   TESS_ORACLE_DIR  native oracle: lib/libleptonica (and include/leptonica)
#   TESS_CORPUS_DIR  corpus with the models
#   RUNNER_TEMP      scratch directory; $RUNNER_TEMP/tesseract is the upstream clone made by
#                    040-list-reference.sh and $RUNNER_TEMP/tess-generated has the generated version.h
#   TESS_SRC, TESS_GENERATED, LEPTONICA_INCLUDE, LEPTONICA_LIB  override the locations above
#   DICT_QUERIES     queries per model and mode (default 20000)
#   DICT_MODELS      space separated list of models relative to the corpus (default: all 12)
# The output has one section per model and mode, started by a MODEL line with the seed and the number
# of queries; the managed test reads these lines. The files made by "prepare" (user words, user
# patterns, legacy traineddata) are next to it: the test needs them.
set -euo pipefail
: "${RUNNER_TEMP:?}"
: "${TESS_CORPUS_DIR:?}"
output="${1:?output directory}"
upstream="${TESS_SRC:-$RUNNER_TEMP/tesseract}"
generated="${TESS_GENERATED:-$RUNNER_TEMP/tess-generated}"
leptonica_include="${LEPTONICA_INCLUDE:-${TESS_ORACLE_DIR:?}/include/leptonica}"
leptonica_lib="${LEPTONICA_LIB:--L ${TESS_ORACLE_DIR:-.}/lib -Wl,-rpath,${TESS_ORACLE_DIR:-.}/lib -lleptonica}"
queries="${DICT_QUERIES:-20000}"
src="$upstream/src"
cxxflags="${DICT_CXXFLAGS:-}"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

if [ -z "${DICT_PREBUILT:-}" ]; then
g++ -DNDEBUG -DGRAPHICS_DISABLED -DDISABLED_LEGACY_ENGINE -O2 -ffp-contract=off $cxxflags \
    -ffunction-sections -fdata-sections -fno-access-control -std=c++17 \
    -I "$generated" -I "$leptonica_include" \
    -I "$src/ccutil" -I "$src/ccstruct" -I "$src/textord" -I "$src/viewer" -I "$src/dict" \
    -I "$src/classify" -I "$src/wordrec" -I "$src/ccmain" -I "$src/lstm" -I "$src/cutil" -I "$src/arch" \
    -I "$upstream/include" \
    "$here/harness.cpp" \
    "$src/dict/dict.cpp" "$src/dict/context.cpp" "$src/dict/stopper.cpp" "$src/dict/hyphen.cpp" \
    "$src/dict/dawg.cpp" "$src/dict/trie.cpp" "$src/dict/dawg_cache.cpp" \
    "$src/ccstruct/ratngs.cpp" "$src/ccstruct/matrix.cpp" "$src/ccstruct/blobs.cpp" \
    "$src/ccstruct/normalis.cpp" "$src/ccstruct/linlsq.cpp" "$src/ccstruct/coutln.cpp" \
    "$src/ccstruct/ocrblock.cpp" "$src/ccstruct/ocrrow.cpp" "$src/ccstruct/ocrpara.cpp" \
    "$src/ccstruct/werd.cpp" "$src/ccstruct/stepblob.cpp" "$src/ccstruct/pdblock.cpp" \
    "$src/ccstruct/polyblk.cpp" "$src/ccstruct/quspline.cpp" "$src/ccstruct/quadlsq.cpp" \
    "$src/ccstruct/image.cpp" "$src/ccstruct/mod128.cpp" "$src/ccstruct/points.cpp" \
    "$src/ccstruct/rect.cpp" "$src/ccstruct/pageres.cpp" \
    "$src/textord/scanedg.cpp" "$src/textord/edgloop.cpp" \
    "$src/ccutil/unicharset.cpp" "$src/ccutil/unichar.cpp" "$src/ccutil/unicharmap.cpp" \
    "$src/ccutil/tessdatamanager.cpp" "$src/ccutil/serialis.cpp" "$src/ccutil/errcode.cpp" \
    "$src/ccutil/tprintf.cpp" "$src/ccutil/params.cpp" "$src/ccutil/ccutil.cpp" \
    $leptonica_lib -Wl,--gc-sections -o "$RUNNER_TEMP/dict-harness"
fi

if [ -n "${DICT_BUILD_ONLY:-}" ]; then
  exit 0
fi

mkdir -p "$output"
expected="$output/dict-expected.txt"
: > "$expected"
errors="$RUNNER_TEMP/dict-harness-stderr.log"
: > "$errors"

# run_section MODEL SEED COUNT MODE TAG HEADER_MODEL: one section of the reference file. The messages
# that the native code prints (tprintf) go to $errors; the number of patterns that could not be inserted
# is part of the evidence in docs/DICT.md.
run_section() {
  local model="$1" seed="$2" count="$3" mode="$4" tag="$5" header="$6"
  echo "SECTION $header $seed $count $mode $tag" >> "$expected"
  "$RUNNER_TEMP/dict-harness" run "$model" "$seed" "$count" "$mode" "$output/$tag" >> "$expected" \
      2> "$RUNNER_TEMP/dict-harness-run.err"
  local failures
  failures=$(grep -c 'failed to insert pattern' "$RUNNER_TEMP/dict-harness-run.err" || true)
  echo "$tag $mode: $count queries, $failures patterns that the trie could not insert"
  cat "$RUNNER_TEMP/dict-harness-run.err" >> "$errors"
}

index=0
for set_name in tessdata_fast tessdata_best; do
  for lang in eng deu ara hin rus chi_sim; do
    index=$((index + 1))
    seed=$((5000 + index))
    model="$TESS_CORPUS_DIR/models/$set_name/$lang.traineddata"
    tag="${set_name}_${lang}"
    "$RUNNER_TEMP/dict-harness" prepare "$model" "$seed" "$output/$tag"
    for mode in lstm lstmuser legacy; do
      count="$queries"
      if [ "$mode" = legacy ]; then
        count=$((queries / 2))
      fi
      run_section "$model" "$seed" "$count" "$mode" "$tag" "$set_name/$lang.traineddata"
    done
  done
done

# Synthetic unicharsets with the Latin letters that the pattern escapes need, at sizes where the six
# pattern unichars of initialize_patterns stay below (120, 250) or cross (124, 126, 127, 253) a power of
# two. The real hin and rus unicharsets have no Latin letters, so a pattern file for them cannot use the
# character classes at all.
for size in 120 124 126 127 250 253; do
  index=$((index + 1))
  seed=$((5000 + index))
  "$RUNNER_TEMP/dict-harness" prepare "synthetic:$size" "$seed" "$output/synthetic$size"
  run_section "synthetic:$size" "$seed" "$queries" lstmuser "synthetic$size" "synthetic:$size"
done
echo "FINISHED" >> "$expected"
tail -n 1 "$expected" | grep -q '^FINISHED$'
grep -c '^SECTION ' "$expected"
