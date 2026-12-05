#!/usr/bin/env bash
# Native reference step: the Tesseract class, init_tesseract for OEM_LSTM_ONLY and recognition pass 1 (M2.10).
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux, TESS_ORACLE_DIR /
# TESS_CORPUS_DIR / REF_OUT set); needs the upstream clone and the generated version.h made by
# 040-list-reference.sh and the cases made by 220-recognize-reference.sh (cases.tsv and images/, taken from
# $RUNNER_TEMP/recognize-reference).
#
# tests/native/tessclass/harness.cpp links the unchanged upstream library sources of the
# DISABLED_LEGACY_ENGINE build: the files of cmake/SourceLists.cmake (api, ccmain, ccstruct, ccutil, classify,
# cutil, dict, lstm, textord, viewer, wordrec and the generic arch files) minus TESSERACT_SRC_LEGACY, the same
# list that CMake compiles into libtesseract. It runs the real TessBaseAPI (Init with OEM_LSTM_ONLY and
# dotproduct=generic, PSM 13, SetImage, Recognize) on every line image of the recognize reference and dumps the
# parameters after Init (once for every model) and every WERD_RES of the page. The published directory has
# cases.tsv, images/ and tessclass-expected.txt; the test reads it from TESS_TESSCLASS_REFERENCE and
# TESS_TESSCLASS_EXPECTED.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs
{
  upstream="$RUNNER_TEMP/tesseract"
  generated="$RUNNER_TEMP/tess-generated"
  recognize="$RUNNER_TEMP/recognize-reference"
  reference="$RUNNER_TEMP/tessclass-reference"
  build="$RUNNER_TEMP/tessclass-build"
  test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
  test -s "$recognize/cases.tsv"
  rm -rf "$reference" "$build"
  mkdir -p "$reference" "$build"
  cp "$recognize/cases.tsv" "$reference/cases.tsv"
  cp -r "$recognize/images" "$reference/images"
  # Extra cases for the sub-languages (the + syntax of the language string): the first four lines of every
  # English and German model with the other language added, and three Arabic lines of each model with eng.
  awk -F'\t' '
    NR > 1 && ($3 == "eng" || $3 == "deu") {
      key = $2 FS $3
      if (++n[key] <= 4) {
        printf "x%04d\t%s\t%s+%s\t%s\n", ++k, $2, $3, ($3 == "eng" ? "deu" : "eng"), $4
      }
    }
    NR > 1 && $3 == "ara" {
      key = $2 FS $3
      if (++n[key] <= 3) {
        printf "x%04d\t%s\tara+eng\t%s\n", ++k, $2, $4
      }
    }
  ' "$reference/cases.tsv" >> "$reference/cases.tsv.extra"
  cat "$reference/cases.tsv.extra" >> "$reference/cases.tsv"
  rm "$reference/cases.tsv.extra"
  grep -c '+' "$reference/cases.tsv"

  # The sources of libtesseract of the DISABLED_LEGACY_ENGINE build, from the CMake lists of upstream.
  lists="$build/SourceLists.cmake"
  tr -d '\r' < "$upstream/cmake/SourceLists.cmake" > "$lists"
  # The order of the object files is the order of CMake (TESSERACT_SRC_CORE, then the arch files): the
  # file-scope parameters register themselves in that order, which is the order of the parameter dump.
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

  flags="-DNDEBUG -O2 -ffp-contract=off -std=c++17 -DFAST_FLOAT -DGRAPHICS_DISABLED -DDISABLED_LEGACY_ENGINE -fno-access-control -ffunction-sections -fdata-sections"
  includes="-I $generated \
      -I $upstream/src/ccutil -I $upstream/src/ccstruct -I $upstream/src/lstm \
      -I $upstream/src/arch -I $upstream/src/viewer -I $upstream/src/dict \
      -I $upstream/src/classify -I $upstream/src/cutil -I $upstream/src/textord \
      -I $upstream/src/wordrec -I $upstream/src/ccmain -I $upstream/src/api \
      -I $TESS_ORACLE_DIR/include/leptonica -I $upstream/include"
  objects=""
  while read -r source; do
    test -n "$source" || continue
    object="$build/$(echo "$source" | tr '/' '_').o"
    objects="$objects $object"
    echo "g++ $flags $includes -c $upstream/$source -o $object"
  done < "$build/sources.txt" > "$build/compile.txt"
  echo "g++ $flags $includes -c tests/native/tessclass/harness.cpp -o $build/harness.o" >> "$build/compile.txt"
  xargs -P "$(nproc)" -I{} bash -c "{}" < "$build/compile.txt"
  g++ -Wl,--gc-sections "$build/harness.o" $objects \
      -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" -lleptonica -lpthread \
      -o "$build/tessclass-harness"

  "$build/tessclass-harness" "$TESS_CORPUS_DIR/models" "$reference/cases.tsv" "$reference/images" \
      "$reference/tessclass-expected.txt"
  test -s "$reference/tessclass-expected.txt"
  grep -c '^RUN' "$reference/tessclass-expected.txt"
  grep -c '^WORD' "$reference/tessclass-expected.txt"
  grep '^INIT' "$reference/tessclass-expected.txt"
  grep '^RUN' "$reference/tessclass-expected.txt" | cut -f3,4 | sort | uniq -c
  tail -n 1 "$reference/tessclass-expected.txt"
  du -sh "$reference"
} 2>&1 | tee ci-logs/tessclass-reference.log

publish tessclass-reference "$RUNNER_TEMP/tessclass-reference"
