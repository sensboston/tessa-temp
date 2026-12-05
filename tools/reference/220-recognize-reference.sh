#!/usr/bin/env bash
# Native reference step: from a line image to the network outputs and the decoded text (M1.8).
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set); needs the upstream clone and the
# generated version.h made by 040-list-reference.sh.
#
# tests/native/recognize/harness.cpp links the unchanged upstream files listed in
# tests/native/recognize/sources.txt (ImageData, Input, LSTMRecognizer, the layers, the
# RecodeBeamSearch and what they need) with the generic dot products, and runs
# LSTMRecognizer::RecognizeLine, LabelsFromOutputs and the label decoding on the line images
# chosen by tools/corpus/make_recognize_cases.py. It does not link the libtesseract of the
# oracle (its classes carry the dump patch and its symbols are hidden); only the Leptonica
# of the oracle is used. The published directory has cases.tsv, images/ and
# recognize-expected.txt; the tests read it from TESS_RECOGNIZE_REFERENCE.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs
{
  upstream="$RUNNER_TEMP/tesseract"
  generated="$RUNNER_TEMP/tess-generated"
  reference="$RUNNER_TEMP/recognize-reference"
  build="$RUNNER_TEMP/recognize-build"
  test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
  rm -rf "$reference" "$build"
  mkdir -p "$reference" "$build"

  venv="$RUNNER_TEMP/lstm-forward-venv"
  if [ ! -x "$venv/bin/python" ]; then
    python3 -m venv "$venv"
    "$venv/bin/pip" install Pillow==11.3.0 numpy==2.2.6
  fi
  "$venv/bin/python" tools/corpus/make_recognize_cases.py --corpus "$TESS_CORPUS_DIR" \
    --lines-tsv corpus/lines.tsv --output "$reference"
  test -s "$reference/cases.tsv"

  flags="-DNDEBUG -O2 -ffp-contract=off -std=c++17 -DFAST_FLOAT -DGRAPHICS_DISABLED -fno-access-control -ffunction-sections -fdata-sections"
  includes="-I $generated \
      -I $upstream/src/ccutil -I $upstream/src/ccstruct -I $upstream/src/lstm \
      -I $upstream/src/arch -I $upstream/src/viewer -I $upstream/src/dict \
      -I $upstream/src/classify -I $upstream/src/cutil -I $upstream/src/textord \
      -I $upstream/src/wordrec -I $upstream/src/ccmain \
      -I $TESS_ORACLE_DIR/include/leptonica -I $upstream/include"
  objects=""
  while read -r source; do
    test -n "$source" || continue
    object="$build/$(echo "$source" | tr '/' '_').o"
    objects="$objects $object"
    echo "g++ $flags $includes -c $upstream/src/$source -o $object"
  done < tests/native/recognize/sources.txt > "$build/compile.txt"
  echo "g++ $flags $includes -c tests/native/recognize/harness.cpp -o $build/harness.o" >> "$build/compile.txt"
  xargs -P "$(nproc)" -I{} bash -c "{}" < "$build/compile.txt"
  g++ -Wl,--gc-sections "$build/harness.o" $objects \
      -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" -lleptonica \
      -o "$build/recognize-harness"

  "$build/recognize-harness" "$TESS_CORPUS_DIR/models" "$reference/cases.tsv" "$reference/images" \
      "$reference/recognize-expected.txt"
  test -s "$reference/recognize-expected.txt"
  grep -c '^V' "$reference/recognize-expected.txt"
  grep -c '^TXT' "$reference/recognize-expected.txt"
  tail -n 1 "$reference/recognize-expected.txt"
  du -sh "$reference"
} 2>&1 | tee ci-logs/recognize-reference.log

publish recognize-reference "$RUNNER_TEMP/recognize-reference"
