#!/usr/bin/env bash
# Native reference step: compact generic LSTM traces used to check M1.6 layer forwards.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs
{
  venv="$RUNNER_TEMP/lstm-forward-venv"
  lines="$RUNNER_TEMP/lstm-forward-lines"
  line_manifest="$RUNNER_TEMP/lstm-forward-lines.tsv"
  archive="$RUNNER_TEMP/lstm-forward-traces.tar.gz"
  reference="$RUNNER_TEMP/lstm-forward-reference"
  python3 -m venv "$venv"
  "$venv/bin/pip" install Pillow==11.3.0 numpy==2.2.6
  "$venv/bin/python" -m unittest discover -s tests/corpus-tools -v
  "$venv/bin/python" tools/corpus/make_lines.py --corpus "$TESS_CORPUS_DIR" \
    --tesseract "$TESS_ORACLE_DIR/bin/tesseract" --output "$lines" \
    --manifest "$line_manifest"
  "$venv/bin/python" tools/oracle/lstm_reference.py --corpus "$TESS_CORPUS_DIR" \
    --lines "$lines" --manifest "$line_manifest" \
    --tesseract "$TESS_ORACLE_DIR/bin/tesseract" --archive "$archive" \
    --limit 6 --main-models-only
  mkdir -p "$reference"
  tar -xzf "$archive" -C "$reference"
  indexes="$(find "$reference" -name index.tsv | wc -l)"
  test "$indexes" -eq 48
  size="$(du -sm "$reference" | awk '{print $1}')"
  test "$size" -lt 100
  echo "Forward trace index files: $indexes"
  echo "Uncompressed forward trace archive: ${size} MB"
  publish lstm-forward-reference "$reference"
} 2>&1 | tee ci-logs/lstm-forward-reference.log
