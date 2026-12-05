#!/usr/bin/env bash
# Native reference step: Build params and scanutils reference.
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set). Intermediate files may stay in
# $RUNNER_TEMP for later steps; artifacts for the tests go to $REF_OUT via publish.
set -euo pipefail
source tools/reference/lib.sh

set -euo pipefail
mkdir -p ci-logs
{
  g++ -DNDEBUG -O2 -ffp-contract=off -std=c++17 \
      -I "$RUNNER_TEMP/tess-generated" \
      -I "$RUNNER_TEMP/tesseract/src/ccutil" \
      -I "$RUNNER_TEMP/tesseract/include" \
      tests/native/params/harness.cpp \
      "$RUNNER_TEMP/tesseract/src/ccutil/params.cpp" \
      "$RUNNER_TEMP/tesseract/src/ccutil/scanutils.cpp" \
      "$RUNNER_TEMP/tesseract/src/ccutil/tprintf.cpp" \
      "$RUNNER_TEMP/tesseract/src/ccutil/serialis.cpp" \
      "$RUNNER_TEMP/tesseract/src/ccutil/errcode.cpp" \
      -lm -o "$RUNNER_TEMP/params-harness"
  "$RUNNER_TEMP/params-harness" "$RUNNER_TEMP/params-expected.txt"
  wc -l "$RUNNER_TEMP/params-expected.txt"

  # Verify tools/gen/lstm_params_data.py matches the checked-in catalog.
  "$TESS_ORACLE_DIR/bin/tessdump" params "$TESS_CORPUS_DIR/models/tessdata_fast" eng \
      > "$RUNNER_TEMP/params-default.txt" 2> /dev/null
  python3 tools/gen/lstm_params_data.py \
      "$RUNNER_TEMP/params-default.txt" \
      "$RUNNER_TEMP/tesseract" \
      "$RUNNER_TEMP/LstmParamsData.cs"
  cmp -s src/Tesseract.Managed/CCUtil/LstmParamsData.cs "$RUNNER_TEMP/LstmParamsData.cs" || {
    echo "FAIL: src/Tesseract.Managed/CCUtil/LstmParamsData.cs is out of sync with tools/gen/lstm_params_data.py" >&2
    diff -u src/Tesseract.Managed/CCUtil/LstmParamsData.cs "$RUNNER_TEMP/LstmParamsData.cs" >&2
    exit 1
  }

  # Generate native `tessdump params` dumps across all 6 corpus languages,
  # all 27 upstream configs, all 6 upstream tessconfigs, and a multi-config/-c combo.
  pref="$RUNNER_TEMP/params-oracle-reference"
  mkdir -p "$pref/langs" "$pref/configs" "$pref/tessconfigs" "$pref/combo" "$pref/data/configs" "$pref/data/tessconfigs"
  cp "$TESS_ORACLE_DIR/share/tessdata/configs/"* "$pref/data/configs/"
  cp "$TESS_ORACLE_DIR/share/tessdata/tessconfigs/"* "$pref/data/tessconfigs/"
  for lang in eng deu rus ara hin chi_sim; do
    "$TESS_ORACLE_DIR/bin/tessdump" params "$TESS_CORPUS_DIR/models/tessdata_fast" "$lang" \
        > "$pref/langs/$lang.txt" 2> /dev/null
  done
  for cfg in "$pref/data/configs/"*; do
    name="$(basename "$cfg")"
    "$TESS_ORACLE_DIR/bin/tessdump" params "$TESS_CORPUS_DIR/models/tessdata_fast" eng "$cfg" \
        > "$pref/configs/$name.txt" 2> /dev/null
  done
  for cfg in "$pref/data/tessconfigs/"*; do
    name="$(basename "$cfg")"
    "$TESS_ORACLE_DIR/bin/tessdump" params "$TESS_CORPUS_DIR/models/tessdata_fast" eng "$cfg" \
        > "$pref/tessconfigs/$name.txt" 2> /dev/null
  done
  "$TESS_ORACLE_DIR/bin/tessdump" params "$TESS_CORPUS_DIR/models/tessdata_fast" hin \
      "$pref/data/configs/tsv" "$pref/data/configs/digits" \
      -c tessedit_char_blacklist=xyz -c textord_noise_hfract=0.125 \
      > "$pref/combo/hin-tsv-digits-vars.txt" 2> /dev/null
  test "$(ls "$pref/configs" | wc -l)" -eq 27
  test "$(ls "$pref/tessconfigs" | wc -l)" -eq 6
  echo "Native params oracle reference: 6 langs, 27 configs, 6 tessconfigs, 1 combo."
} 2>&1 | tee ci-logs/params-reference.log

publish params-reference "$RUNNER_TEMP/params-expected.txt"
publish params-oracle-reference "$RUNNER_TEMP/params-oracle-reference"
