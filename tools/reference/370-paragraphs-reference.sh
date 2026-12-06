#!/usr/bin/env bash
# Native reference for the 5.5.5 paragraph detector on 400 broad and 6 targeted RowInfo cases,
# plus a direct ParagraphModelSmearer edge-case check.
# Uses the real paragraphs.cpp object files from the earlier baseapi/tessclass reference builds.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs
{
  upstream="$RUNNER_TEMP/tesseract"
  generated="$RUNNER_TEMP/tess-generated"
  baseapi_build="$RUNNER_TEMP/baseapi-build"
  tessclass_build="$RUNNER_TEMP/tessclass-build"
  build="$RUNNER_TEMP/paragraphs-build"
  reference="$RUNNER_TEMP/paragraphs-reference"
  test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
  test -s "$baseapi_build/sources.txt"
  rm -rf "$build" "$reference"
  mkdir -p "$build" "$reference"
  cp "$baseapi_build/sources.txt" "$build/sources.txt"
  grep -qx 'src/ccmain/paragraphs.cpp' "$build/sources.txt"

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
  done < "$build/sources.txt"
  echo "g++ $flags $includes -c tests/native/paragraphs/harness.cpp -o $build/harness.o" >> "$build/compile.txt"
  xargs -P "$(nproc)" -I{} bash -c "{}" < "$build/compile.txt"
  g++ -Wl,--gc-sections "$build/harness.o" $objects \
      -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" -lleptonica -lpthread \
      -o "$build/paragraphs-harness"

  "$build/paragraphs-harness" > "$reference/paragraphs-expected.txt"
  grep -qx $'HARNESS\tparagraphs\t1' "$reference/paragraphs-expected.txt"
  grep -qx $'DONE\t402' "$reference/paragraphs-expected.txt"
  grep -qx $'SMEAR\tS\tS' "$reference/paragraphs-expected.txt"
  test "$(grep -c '^ROW' "$reference/paragraphs-expected.txt")" -gt 1000
  tail -n 1 "$reference/paragraphs-expected.txt"
  wc -l "$reference/paragraphs-expected.txt"
  du -sh "$reference"
} 2>&1 | tee ci-logs/paragraphs-reference.log

publish paragraphs-reference "$RUNNER_TEMP/paragraphs-reference"
