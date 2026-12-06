#!/usr/bin/env bash
# Native reference for the remaining TessBaseAPI methods in the LSTM build (M5.1).
# Uses the pinned upstream clone, generated version.h and objects from 310/340 when available.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs
{
  upstream="$RUNNER_TEMP/tesseract"
  generated="$RUNNER_TEMP/tess-generated"
  tessclass_build="$RUNNER_TEMP/tessclass-build"
  reference="$RUNNER_TEMP/m51-reference"
  build="$RUNNER_TEMP/m51-build"
  test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
  rm -rf "$reference" "$build"
  mkdir -p "$reference" "$build"

  lists="$build/SourceLists.cmake"
  tr -d '\r' < "$upstream/cmake/SourceLists.cmake" > "$lists"
  : > "$build/all.txt"
  for set in API CCMAIN CCSTRUCT CCUTIL CLASSIFY CUTIL DICT LSTM TEXTORD VIEWER WORDREC ARCH; do
    awk -v set="$set" '
      $0 == ("set(TESSERACT_SRC_" set) { on = 1; next }
      on && /^\)/ { on = 0 }
      on { gsub(/^[ \t]+|[ \t]+$/, ""); if ($0 ~ /^src\/.*\.cpp$/) print }
    ' "$lists" >> "$build/all.txt"
  done
  awk '
    /^set\(TESSERACT_SRC_LEGACY$/ { on = 1; next }
    on && /^\)/ { on = 0 }
    on { gsub(/^[ \t]+|[ \t]+$/, ""); if ($0 ~ /^src\/.*\.cpp$/) print }
  ' "$lists" > "$build/legacy.txt"
  grep -vxFf "$build/legacy.txt" "$build/all.txt" > "$build/sources.txt"

  flags="-DNDEBUG -O1 -ffp-contract=off -std=c++17 -DFAST_FLOAT -DGRAPHICS_DISABLED -DDISABLED_LEGACY_ENGINE -fno-access-control -ffunction-sections -fdata-sections"
  includes="-I $generated \
      -I $upstream/src/ccutil -I $upstream/src/ccstruct -I $upstream/src/lstm \
      -I $upstream/src/arch -I $upstream/src/viewer -I $upstream/src/dict \
      -I $upstream/src/classify -I $upstream/src/cutil -I $upstream/src/textord \
      -I $upstream/src/wordrec -I $upstream/src/ccmain -I $upstream/src/api \
      -I $TESS_ORACLE_DIR/include/leptonica -I $upstream/include"
  objects=""
  : > "$build/compile.txt"
  reused=0
  while read -r source; do
    test -n "$source" || continue
    name="$(echo "$source" | tr '/' '_').o"
    if [ -s "$tessclass_build/$name" ]; then
      objects="$objects $tessclass_build/$name"
      reused=$((reused + 1))
    else
      objects="$objects $build/$name"
      echo "g++ $flags $includes -c $upstream/$source -o $build/$name" >> "$build/compile.txt"
    fi
  done < "$build/sources.txt"
  echo "g++ $flags $includes -c tests/native/m51/harness.cpp -o $build/harness.o" >> "$build/compile.txt"
  echo "object files reused from the tessclass build: $reused"
  xargs -P "$(nproc)" -I{} bash -c "{}" < "$build/compile.txt"
  g++ -Wl,--gc-sections "$build/harness.o" $objects \
      -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" -lleptonica -lpthread \
      -o "$build/m51-harness"

  "$build/m51-harness" "$TESS_CORPUS_DIR/models" "$TESS_CORPUS_DIR" "$reference"
  test -s "$reference/m51-expected.txt"
  grep -c '^RUN' "$reference/m51-expected.txt"
  grep -c '^COMP' "$reference/m51-expected.txt"
  grep '^INIT\|^PROCESS\|^DONE' "$reference/m51-expected.txt"
  du -sh "$reference"
} 2>&1 | tee ci-logs/m51-reference.log

publish m51-reference "$RUNNER_TEMP/m51-reference"
