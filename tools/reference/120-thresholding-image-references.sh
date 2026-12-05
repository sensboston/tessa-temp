#!/usr/bin/env bash
# Native reference step: Build thresholding image references.
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set). Intermediate files may stay in
# $RUNNER_TEMP for later steps; artifacts for the tests go to $REF_OUT via publish.
set -euo pipefail
source tools/reference/lib.sh

set -euo pipefail
mkdir -p ci-logs
{
reference="$RUNNER_TEMP/binarize-reference"
mkdir -p "$reference"
for set in pages blocks; do
  while IFS= read -r image; do
    stem="$(basename "${image%.*}")"
    for method in 0 1 2; do
      output="$reference/${set}__${stem}__${method}.pnm"
      echo "Native binarize: $set/$stem method=$method"
      "$TESS_ORACLE_DIR/bin/tessdump" binarize \
        "$TESS_CORPUS_DIR/models/tessdata_fast" eng "$image" "$output" \
        --psm 3 -c "thresholding_method=$method"
    done
  done < <(find "$TESS_CORPUS_DIR/$set" -maxdepth 1 -type f | sort)
done
harness="$RUNNER_TEMP/thresholding-reference"
g++ -O2 -std=c++17 \
  -I"$TESS_ORACLE_DIR/include" -I"$TESS_ORACLE_DIR/include/leptonica" \
  tests/native/thresholding/harness.cpp \
  -L"$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" \
  -ltesseract -lleptonica -pthread -o "$harness"
export LD_LIBRARY_PATH="$TESS_ORACLE_DIR/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
for spec in "pages phototest.tif 0 144" "pages phototest.tif 1 300" \
            "pages phototest.tif 2 600" "blocks devatest.png 0 200" \
            "blocks devatest.png 1 300" "blocks devatest.png 2 600"; do
  read -r set image method ppi <<< "$spec"
  stem="${image%.*}"
  "$harness" "$TESS_CORPUS_DIR/models/tessdata_fast" \
    "$TESS_CORPUS_DIR/$set/$image" \
    "$reference/rect__${set}__${stem}__${method}__${ppi}.pnm" "$method" "$ppi"
done
test "$(find "$reference" -type f -name '*.pnm' | wc -l)" -eq 51
} 2>&1 | tee ci-logs/thresholding-reference.log

publish binarize-reference "$RUNNER_TEMP/binarize-reference"
