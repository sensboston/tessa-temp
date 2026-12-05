#!/usr/bin/env bash
# Native reference step: the result iterators (PageIterator, LTRResultIterator, ResultIterator, ChoiceIterator,
# MutableIterator) on the recognition results of PSM 13 line images (M2.11).
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux, TESS_ORACLE_DIR /
# TESS_CORPUS_DIR / REF_OUT set); needs the upstream clone and the generated version.h made by
# 040-list-reference.sh and the cases made by 310-tessclass-reference.sh (cases.tsv with the sub-language cases
# and images/, taken from $RUNNER_TEMP/tessclass-reference). The object files of the library that 310 compiled
# ($RUNNER_TEMP/tessclass-build) are reused when they are there, otherwise the same sources are compiled here.
#
# tests/native/iterators/harness.cpp links the unchanged upstream library sources of the DISABLED_LEGACY_ENGINE
# build (the files of cmake/SourceLists.cmake minus TESSERACT_SRC_LEGACY, generic arch files), runs the real
# TessBaseAPI (Init with OEM_LSTM_ONLY and dotproduct=generic, PSM 13, SetImage, Recognize) on every line image and
# walks the real iterators of the page, see the header of the harness. The published directory has cases.tsv,
# images/ and iterators-expected.txt; the test reads it from TESS_ITERATORS_REFERENCE and TESS_ITERATORS_EXPECTED.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs
{
  upstream="$RUNNER_TEMP/tesseract"
  generated="$RUNNER_TEMP/tess-generated"
  tessclass="$RUNNER_TEMP/tessclass-reference"
  tessclass_build="$RUNNER_TEMP/tessclass-build"
  reference="$RUNNER_TEMP/iterators-reference"
  build="$RUNNER_TEMP/iterators-build"
  test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
  test -s "$tessclass/cases.tsv"
  rm -rf "$reference" "$build"
  mkdir -p "$reference" "$build"
  cp "$tessclass/cases.tsv" "$reference/cases.tsv"
  cp -r "$tessclass/images" "$reference/images"

  # The sources of libtesseract of the DISABLED_LEGACY_ENGINE build, from the CMake lists of upstream (the same
  # list as 310-tessclass-reference.sh).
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
  wc -l "$build/all.txt" "$build/legacy.txt" "$build/sources.txt"
  test "$(wc -l < "$build/legacy.txt")" -gt 50
  test "$(wc -l < "$build/sources.txt")" -gt 100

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
  echo "g++ $flags $includes -c tests/native/iterators/harness.cpp -o $build/harness.o" >> "$build/compile.txt"
  echo "object files reused from the tessclass build: $reused"
  xargs -P "$(nproc)" -I{} bash -c "{}" < "$build/compile.txt"
  g++ -Wl,--gc-sections "$build/harness.o" $objects \
      -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" -lleptonica -lpthread \
      -o "$build/iterators-harness"

  "$build/iterators-harness" "$TESS_CORPUS_DIR/models" "$reference/cases.tsv" "$reference/images" \
      "$reference/iterators-expected.txt"
  test -s "$reference/iterators-expected.txt"
  grep -c '^RUN' "$reference/iterators-expected.txt"
  grep -c '^POS' "$reference/iterators-expected.txt"
  grep '^RUN' "$reference/iterators-expected.txt" | cut -f3,4 | sort | uniq -c
  tail -n 1 "$reference/iterators-expected.txt"
  du -sh "$reference"
} 2>&1 | tee ci-logs/iterators-reference.log

publish iterators-reference "$RUNNER_TEMP/iterators-reference"
