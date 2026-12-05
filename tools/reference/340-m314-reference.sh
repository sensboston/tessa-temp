#!/usr/bin/env bash
# Native reference step: devanagari_processing (ShiroRekhaSplitter, PixelHistogram) and cjkpitch
# (compute_fixed_pitch_cjk), milestone M3.14.
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux, TESS_ORACLE_DIR /
# TESS_CORPUS_DIR / REF_OUT set); needs the upstream clone and the generated version.h made by
# 040-list-reference.sh.
#
# tests/native/m314/harness.cpp links the unchanged upstream library sources of the DISABLED_LEGACY_ENGINE build
# (the same list as 310-tessclass-reference.sh: cmake/SourceLists.cmake minus TESSERACT_SRC_LEGACY). It calls the
# real ShiroRekhaSplitter, PixelHistogram and compute_fixed_pitch_cjk on synthetic Devanagari lines, on the
# devatest.png page of the corpus (when it is in TESS_CORPUS_DIR) and on synthetic CJK pages. The published
# directory has m314-expected.txt and cases/ (the Devanagari input images, binary PBM); the test reads them from
# TESS_M314_REFERENCE and TESS_M314_EXPECTED.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs
{
  upstream="$RUNNER_TEMP/tesseract"
  generated="$RUNNER_TEMP/tess-generated"
  reference="$RUNNER_TEMP/m314-reference"
  build="$RUNNER_TEMP/m314-build"
  test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
  rm -rf "$reference" "$build"
  mkdir -p "$reference" "$build/obj"

  # The sources of libtesseract of the DISABLED_LEGACY_ENGINE build, from the CMake lists of upstream.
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
  while read -r source; do
    test -n "$source" || continue
    object="$build/obj/$(echo "$source" | tr '/' '_').o"
    objects="$objects $object"
    echo "g++ $flags $includes -c $upstream/$source -o $object"
  done < "$build/sources.txt" > "$build/compile.txt"
  echo "g++ $flags $includes -c tests/native/m314/harness.cpp -o $build/harness.o" >> "$build/compile.txt"
  xargs -P "$(nproc)" -I{} bash -c "{}" < "$build/compile.txt"
  g++ -Wl,--gc-sections "$build/harness.o" $objects \
      -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" -lleptonica -lpthread \
      -o "$build/m314-harness"

  if [ -d "${TESS_CORPUS_DIR:-}" ]; then
    "$build/m314-harness" "$reference" "$TESS_CORPUS_DIR"
  else
    "$build/m314-harness" "$reference"
  fi
  test -s "$reference/m314-expected.txt"
  test "$(head -n 1 "$reference/m314-expected.txt")" = "M314 1"
  test "$(tail -n 1 "$reference/m314-expected.txt")" = "END"
  for kind in HIST MODE SPLIT CC YEXT SWS CJK CJKBLOCK CJKROW CJKBLOB CJKOUT; do
    printf '%s %s\n' "$kind" "$(grep -c "^$kind " "$reference/m314-expected.txt")"
  done
  grep '^SPLIT' "$reference/m314-expected.txt" | cut -d' ' -f3,4,7 | sort | uniq -c | head -n 40
  grep '^CJKOUT' "$reference/m314-expected.txt" | cut -d' ' -f5 | sort | uniq -c
  ls "$reference/cases" | wc -l
  du -sh "$reference"
} 2>&1 | tee ci-logs/m314-reference.log

publish m314-reference "$RUNNER_TEMP/m314-reference"
