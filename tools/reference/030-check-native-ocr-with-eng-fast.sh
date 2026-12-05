#!/usr/bin/env bash
# Native reference step: Check native OCR with eng fast.
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set). Intermediate files may stay in
# $RUNNER_TEMP for later steps; artifacts for the tests go to $REF_OUT via publish.
set -euo pipefail
source tools/reference/lib.sh

set -euo pipefail
mkdir -p ci-logs
output="$RUNNER_TEMP/oracle-ocr.txt"
if ! "$TESS_ORACLE_DIR/bin/tesseract" \
    "$TESS_CORPUS_DIR/pages/phototest.tif" stdout \
    --tessdata-dir "$TESS_CORPUS_DIR/models/tessdata_fast" \
    -l eng --oem 1 --psm 6 > "$output" 2> ci-logs/native-ocr-stderr.log; then
  cat ci-logs/native-ocr-stderr.log >&2
  exit 1
fi
cat "$output" | tee ci-logs/native-ocr.log
test -s "$output" || { echo "FAIL: native OCR output is empty" >&2; exit 1; }
grep -Fqi "quick" "$output" || { echo "FAIL: expected word 'quick' was not recognized" >&2; exit 1; }
echo "PASS: native OCR recognized 'quick' on pages/phototest.tif"
