#!/usr/bin/env bash
# Native reference step: compact generic LSTM traces used to check M1.6 layer forwards.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs
{
  # CI may restore the older oracle cache entry, which has no LSTM trace points.
  # Reuse the pinned release fetched by 160-network-reference.sh, or fetch it here.
  source oracle/versions.env
  native_oracle="$RUNNER_TEMP/oracle-$ORACLE_RELEASE"
  if [ ! -x "$native_oracle/bin/tesseract" ]; then
    repo="${GITHUB_REPOSITORY:-$(git remote get-url origin | sed -E 's#.*github\.com[:/]##; s#\.git$##')}"
    url="https://github.com/$repo/releases/download/$ORACLE_RELEASE/$ORACLE_ARCHIVE_NAME"
    mkdir -p "$native_oracle"
    curl -fsSL --retry 3 "$url" | tar -xz -C "$native_oracle"
  fi
  test -x "$native_oracle/bin/tesseract"
  venv="$RUNNER_TEMP/lstm-forward-venv"
  lines="$RUNNER_TEMP/lstm-forward-lines"
  line_manifest="$RUNNER_TEMP/lstm-forward-lines.tsv"
  archive="$RUNNER_TEMP/lstm-forward-traces.tar.gz"
  reference="$RUNNER_TEMP/lstm-forward-reference"
  python3 -m venv "$venv"
  "$venv/bin/pip" install Pillow==11.3.0 numpy==2.2.6
  "$venv/bin/python" -m unittest discover -s tests/corpus-tools -v
  "$venv/bin/python" tools/corpus/make_lines.py --corpus "$TESS_CORPUS_DIR" \
    --tesseract "$native_oracle/bin/tesseract" --output "$lines" \
    --manifest "$line_manifest"
  "$venv/bin/python" tools/oracle/lstm_reference.py --corpus "$TESS_CORPUS_DIR" \
    --lines "$lines" --manifest "$line_manifest" \
    --tesseract "$native_oracle/bin/tesseract" --archive "$archive" \
    --limit 6 --main-models-only
  mkdir -p "$reference"
  cp "$archive" "$reference/lstm-forward-traces.tar.gz"
  indexes="$(tar -tzf "$archive" | grep -c '/index.tsv$')"
  test "$indexes" -eq 48
  size="$(du -sm "$archive" | awk '{print $1}')"
  echo "Forward trace index files: $indexes"
  echo "Compressed forward trace archive: ${size} MB"
  test "$size" -lt 100
  publish lstm-forward-reference "$reference"
} 2>&1 | tee ci-logs/lstm-forward-reference.log
