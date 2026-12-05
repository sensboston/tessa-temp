#!/usr/bin/env bash
# Native reference step: the hOCR, ALTO, PAGE, WordStr and LSTM box API methods and renderers on PSM 13 lines (M5.2).
# Run by tools/reference/run-all.sh after 340-baseapi-reference.sh; uses its cases and compiled native objects.
# The published directory has cases.tsv, images/ and renderers-expected.txt. Tests read TESS_RENDERERS_REFERENCE,
# TESS_RENDERERS_EXPECTED and TESS_CORPUS_DIR.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs
{
  upstream="$RUNNER_TEMP/tesseract"
  generated="$RUNNER_TEMP/tess-generated"
  baseapi_reference="$RUNNER_TEMP/baseapi-reference"
  baseapi_build="$RUNNER_TEMP/baseapi-build"
  tessclass_build="$RUNNER_TEMP/tessclass-build"
  reference="$RUNNER_TEMP/renderers-reference"
  build="$RUNNER_TEMP/renderers-build"
  test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
  test -s "$baseapi_reference/cases.tsv"
  test -s "$baseapi_build/sources.txt"
  rm -rf "$reference" "$build"
  mkdir -p "$reference" "$build"
  cp "$baseapi_reference/cases.tsv" "$reference/cases.tsv"
  cp -r "$baseapi_reference/images" "$reference/images"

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
  echo "g++ $flags $includes -c tests/native/renderers/harness.cpp -o $build/harness.o" >> "$build/compile.txt"
  xargs -P "$(nproc)" -I{} bash -c "{}" < "$build/compile.txt"
  g++ -Wl,--gc-sections "$build/harness.o" $objects \
      -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" -lleptonica -lpthread \
      -o "$build/renderers-harness"

  "$build/renderers-harness" "$TESS_CORPUS_DIR/models" "$reference/cases.tsv" "$reference/images" \
      "$reference/renderers-expected.txt"
  test -s "$reference/renderers-expected.txt"
  grep -c '^RUN' "$reference/renderers-expected.txt"
  grep -c '^ROW' "$reference/renderers-expected.txt"
  grep -c '^API' "$reference/renderers-expected.txt"
  grep -c '^FILE' "$reference/renderers-expected.txt"
  grep -c '^FILEHOCR' "$reference/renderers-expected.txt"
  tail -n 1 "$reference/renderers-expected.txt"
  du -sh "$reference"
} 2>&1 | tee ci-logs/renderers-reference.log

publish renderers-reference "$RUNNER_TEMP/renderers-reference"
