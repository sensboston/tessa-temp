#!/usr/bin/env bash
# Native reference step: Build native tessdata reference.
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set). Intermediate files may stay in
# $RUNNER_TEMP for later steps; artifacts for the tests go to $REF_OUT via publish.
set -euo pipefail
source tools/reference/lib.sh

set -euo pipefail
mkdir -p ci-logs
{
  reference="$RUNNER_TEMP/tessdata-reference"
  extraction="$RUNNER_TEMP/tessdata-extraction"
  mkdir -p "$reference/directories" "$extraction"
  : > "$reference/components.sha256.tsv"
  while IFS= read -r model; do
    relative="${model#"$TESS_CORPUS_DIR/"}"
    mkdir -p "$reference/directories/$(dirname "$relative")"
    "$TESS_ORACLE_DIR/bin/combine_tessdata" -d "$model" \
      > "$reference/directories/$relative.directory"
    prefix="$extraction/$(basename "${model%.traineddata}")."
    "$TESS_ORACLE_DIR/bin/combine_tessdata" -u "$model" "$prefix" \
      > "$RUNNER_TEMP/combine-extract.log"
    while IFS= read -r suffix; do
      component="$prefix$suffix"
      if [ -f "$component" ]; then
        hash="$(sha256sum "$component" | awk '{print $1}')"
        printf '%s\t%s\t%s\n' "$relative" "$suffix" "$hash" \
          >> "$reference/components.sha256.tsv"
      fi
    done < <(awk -F: '/^[0-9]+:/ { print $2 }' \
      "$reference/directories/$relative.directory")
  done < <(find "$TESS_CORPUS_DIR/models" -type f -name '*.traineddata' | sort)
  test "$(find "$reference/directories" -name '*.directory' | wc -l)" -eq 12
  test "$(wc -l < "$reference/components.sha256.tsv")" -gt 12
  echo "Native manager reference covers 12 models and $(wc -l < "$reference/components.sha256.tsv") components."
} 2>&1 | tee ci-logs/tessdata-reference.log

publish tessdata-reference "$RUNNER_TEMP/tessdata-reference"
