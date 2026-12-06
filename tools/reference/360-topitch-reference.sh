#!/usr/bin/env bash
# Native reference step: fixed pitch detection (textord/topitch.cpp, pithsync.cpp, pitsync1.cpp).
# Run by tools/reference/run-all.sh after 120-thresholding-image-references.sh, whose binarized
# corpus pages in $RUNNER_TEMP/binarize-reference are read here; needs the upstream clone made by
# 040-list-reference.sh and the oracle Leptonica (TESS_ORACLE_DIR). The pages with a monospaced font
# are rendered here (Pillow, DejaVu Sans Mono) so that the fixed pitch branches run on real glyphs.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs "$RUNNER_TEMP/topitch-reference"
{
  venv="$RUNNER_TEMP/topitch-venv"
  python3 -m venv "$venv"
  "$venv/bin/pip" install Pillow==11.3.0
  test -f /usr/share/fonts/truetype/dejavu/DejaVuSansMono.ttf
  "$venv/bin/python" tests/native/topitch/make_mono_pages.py "$RUNNER_TEMP/topitch-mono"
  test "$(find "$RUNNER_TEMP/topitch-mono" -name 'mono__*.pnm' | wc -l)" -eq 5
  bash tests/native/topitch/build.sh "$RUNNER_TEMP/binarize-reference" "$RUNNER_TEMP/topitch-mono" \
    "$RUNNER_TEMP/topitch-reference"
  wc -l "$RUNNER_TEMP/topitch-reference/topitch-expected.txt"
  du -sh "$RUNNER_TEMP/topitch-reference"
} 2>&1 | tee ci-logs/topitch-reference.log

publish topitch-reference "$RUNNER_TEMP/topitch-reference"
