#!/usr/bin/env bash
# Byte-for-byte public API reference for paragraph breaks in UTF8, hOCR and TSV (PSM 6 and 13).
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs
{
  upstream="$RUNNER_TEMP/tesseract"
  generated="$RUNNER_TEMP/tess-generated"
  baseapi_build="$RUNNER_TEMP/baseapi-build"
  tessclass_build="$RUNNER_TEMP/tessclass-build"
  build="$RUNNER_TEMP/paragraphs-layout-build"
  reference="$RUNNER_TEMP/paragraphs-layout-reference"
  image="$TESS_CORPUS_DIR/pages/phototest.tif"
  test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
  test -s "$baseapi_build/sources.txt"
  test -s "$image"
  rm -rf "$build" "$reference"
  mkdir -p "$build" "$reference"
  flags="-DNDEBUG -O1 -ffp-contract=off -std=c++17 -DFAST_FLOAT -DGRAPHICS_DISABLED -DDISABLED_LEGACY_ENGINE -fno-access-control -ffunction-sections -fdata-sections"
  includes="-I $generated \
      -I $upstream/src/ccutil -I $upstream/src/ccstruct -I $upstream/src/lstm \
      -I $upstream/src/arch -I $upstream/src/viewer -I $upstream/src/dict \
      -I $upstream/src/classify -I $upstream/src/cutil -I $upstream/src/textord \
      -I $upstream/src/wordrec -I $upstream/src/ccmain -I $upstream/src/api \
      -I $TESS_ORACLE_DIR/include/leptonica -I $upstream/include"
  objects=""
  : > "$build/compile.txt"
  while read -r source; do
    test -n "$source" || continue
    name="$(echo "$source" | tr '/' '_').o"
    if [ -s "$baseapi_build/$name" ]; then
      objects="$objects $baseapi_build/$name"
    elif [ -s "$tessclass_build/$name" ]; then
      objects="$objects $tessclass_build/$name"
    else
      objects="$objects $build/$name"
      echo "g++ $flags $includes -c $upstream/$source -o $build/$name" >> "$build/compile.txt"
    fi
  done < "$baseapi_build/sources.txt"
  echo "g++ $flags $includes -c tests/native/paragraphs/layout_harness.cpp -o $build/harness.o" >> "$build/compile.txt"
  xargs -P "$(nproc)" -I{} bash -c "{}" < "$build/compile.txt"
  g++ -Wl,--gc-sections "$build/harness.o" $objects \
      -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" -lleptonica -lpthread \
      -o "$build/paragraphs-layout-harness"
  "$build/paragraphs-layout-harness" "$TESS_CORPUS_DIR/models" "$image" > "$reference/paragraphs-layout-expected.txt"
  grep -qx $'HARNESS\tparagraph-layout\t1' "$reference/paragraphs-layout-expected.txt"
  grep -qx $'DONE\t2' "$reference/paragraphs-layout-expected.txt"
  test "$(grep -c '^CASE' "$reference/paragraphs-layout-expected.txt")" -eq 2
  for psm in 6 13; do
    grep -q "^UTF8[[:space:]]$psm[[:space:]]" "$reference/paragraphs-layout-expected.txt"
    grep -q "^HOCR[[:space:]]$psm[[:space:]]" "$reference/paragraphs-layout-expected.txt"
    grep -q "^TSV[[:space:]]$psm[[:space:]]" "$reference/paragraphs-layout-expected.txt"
    grep -q "^METRICS[[:space:]]$psm[[:space:]]" "$reference/paragraphs-layout-expected.txt"
  done
  awk -F $'\t' '$1 == "METRICS" && $2 == 6 { if ($3 < 1 || $4 < 1 || $5 < 1) exit 1; found = 1 } END { if (!found) exit 1 }' \
    "$reference/paragraphs-layout-expected.txt"
  wc -l "$reference/paragraphs-layout-expected.txt"
  du -sh "$reference"
} 2>&1 | tee ci-logs/paragraphs-layout-reference.log

publish paragraphs-layout-reference "$RUNNER_TEMP/paragraphs-layout-reference"
