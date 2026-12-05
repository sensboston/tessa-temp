#!/usr/bin/env bash
# Native reference step: Build unicharset reference.
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set). Intermediate files may stay in
# $RUNNER_TEMP for later steps; artifacts for the tests go to $REF_OUT via publish.
set -euo pipefail
source tools/reference/lib.sh

set -euo pipefail
mkdir -p ci-logs
{
  if [ ! -d "$RUNNER_TEMP/tesseract" ]; then
    git clone --depth 1 --branch 5.5.5 https://github.com/tesseract-ocr/tesseract "$RUNNER_TEMP/tesseract"
    test "$(git -C "$RUNNER_TEMP/tesseract" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
    mkdir -p "$RUNNER_TEMP/tess-generated/tesseract"
    sed -e 's/@GENERIC_MAJOR_VERSION@/5/g' -e 's/@GENERIC_MINOR_VERSION@/5/g' \
        -e 's/@GENERIC_MICRO_VERSION@/5/g' -e 's/@PACKAGE_VERSION@/5.5.5/g' \
        "$RUNNER_TEMP/tesseract/include/tesseract/version.h.in" > "$RUNNER_TEMP/tess-generated/tesseract/version.h"
  fi
  g++ -DNDEBUG -O2 -std=c++17 -I "$RUNNER_TEMP/tess-generated" \
      -I "$RUNNER_TEMP/tesseract/src/ccutil" -I "$RUNNER_TEMP/tesseract/src/ccstruct" \
      -I "$RUNNER_TEMP/tesseract/src/dict" -I "$RUNNER_TEMP/tesseract/include" \
      tests/native/unicharset/harness.cpp \
      "$RUNNER_TEMP/tesseract/src/ccutil/unicharset.cpp" \
      "$RUNNER_TEMP/tesseract/src/ccutil/unichar.cpp" \
      "$RUNNER_TEMP/tesseract/src/ccutil/unicharmap.cpp" \
      "$RUNNER_TEMP/tesseract/src/ccutil/serialis.cpp" \
      "$RUNNER_TEMP/tesseract/src/ccutil/errcode.cpp" \
      "$RUNNER_TEMP/tesseract/src/ccutil/tprintf.cpp" \
      "$RUNNER_TEMP/tesseract/src/ccutil/params.cpp" \
      -o "$RUNNER_TEMP/unicharset-harness"
  echo "Unicharset harness built."
  ls -l "$TESS_ORACLE_DIR/bin/tessdump" "$TESS_ORACLE_DIR/bin/combine_tessdata"
  reference="$RUNNER_TEMP/unicharset-reference"
  extraction="$RUNNER_TEMP/unicharset-extraction"
  mkdir -p "$reference/dumps" "$reference/encode" "$extraction"
  for model in $(find "$TESS_CORPUS_DIR/models" -type f -name '*.traineddata' | sort); do
    relative="${model#"$TESS_CORPUS_DIR/"}"
    set_name="$(basename "$(dirname "$relative")")"
    lang="$(basename "${model%.traineddata}")"
    echo "Model $relative"
    mkdir -p "$reference/dumps/$set_name"
    dump_file="$reference/dumps/$set_name/$lang.unicharset.txt"
    "$TESS_ORACLE_DIR/bin/tessdump" unicharset "$TESS_CORPUS_DIR/models/$set_name" "$lang" \
      > "$dump_file" || { echo "FAIL: tessdump rc=$?"; exit 1; }
    echo "  dump ok: $(wc -l < "$dump_file") lines"
    recoder_file="$reference/recoder/$set_name/$lang.recoder.txt"
    mkdir -p "$(dirname "$recoder_file")"
    "$TESS_ORACLE_DIR/bin/tessdump" recoder "$TESS_CORPUS_DIR/models/$set_name" "$lang" \
      > "$recoder_file" || { echo "FAIL: tessdump recoder rc=$?"; exit 1; }
    echo "  recoder ok: $(wc -l < "$recoder_file") lines"
    prefix="$extraction/$set_name.$lang."
    "$TESS_ORACLE_DIR/bin/combine_tessdata" -u "$model" "$prefix" \
      || { echo "FAIL: combine_tessdata rc=$?"; exit 1; }
    test -f "${prefix}lstm-unicharset" \
      || { echo "FAIL: no component file; extraction contains:"; ls "$extraction"; exit 1; }
    encode_file="$reference/encode/${set_name}_${lang}.txt"
    "$RUNNER_TEMP/unicharset-harness" "${prefix}lstm-unicharset" \
      > "$encode_file" || { echo "FAIL: harness rc=$?"; exit 1; }
    echo "  encode ok: $(wc -l < "$encode_file") lines"
  done
  test "$(find "$reference/dumps" -name '*.unicharset.txt' | wc -l)" -eq 12
  test "$(find "$reference/recoder" -name '*.recoder.txt' | wc -l)" -eq 12
  test "$(find "$reference/encode" -name '*.txt' | wc -l)" -eq 12
  head -1 "$reference/dumps/tessdata_fast/eng.unicharset.txt"
  wc -l "$reference/encode/tessdata_fast_eng.txt"
  mkdir -p "$reference/synthetic"
  "$RUNNER_TEMP/unicharset-harness" --synthetic \
    > "$reference/synthetic/encode.txt" || { echo "FAIL: synthetic harness rc=$?"; exit 1; }
  echo "  synthetic encode ok: $(wc -l < "$reference/synthetic/encode.txt") lines"
  "$RUNNER_TEMP/unicharset-harness" --ops "$extraction" \
    > "$reference/synthetic/ops.txt" || { echo "FAIL: ops harness rc=$?"; exit 1; }
  echo "  ops ok: $(grep -c '^OP ' "$reference/synthetic/ops.txt") operations"
  test -s "$reference/synthetic/encode.txt"
  test -s "$reference/synthetic/ops.txt"
  test "$(grep -c '^OP ' "$reference/synthetic/ops.txt")" -eq 22
} 2>&1 | tee ci-logs/unicharset-reference.log

publish unicharset-reference "$RUNNER_TEMP/unicharset-reference"
