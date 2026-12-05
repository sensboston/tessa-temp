#!/usr/bin/env bash
# Native reference step: Build network reference (M1.5, the network graph).
# Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set); needs the upstream clone and the
# generated version.h made by 040-list-reference.sh.
#
# tests/native/network/graph.cpp links the unchanged upstream network classes and writes
#   network-models.txt     the recognizer header and the LAYER/SHAPE walk of the 12 models,
#   network-synthetic.txt  the walk of 53 networks built with the upstream constructors,
#   synthetic/<name>.bin   those networks, written with the upstream Serialize.
# The oracle's own view of every model (`tessdump network`, docs/DUMPS.md section 8) goes to
#   oracle/<set>/<lang>.network.txt.
# The tests read the directory from TESS_NETWORK_REFERENCE.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs
{
  reference="$RUNNER_TEMP/network-reference"
  mkdir -p "$reference/synthetic"
  flags="-DNDEBUG -O2 -ffp-contract=off -std=c++17 -DFAST_FLOAT -DGRAPHICS_DISABLED -fno-access-control"
  includes="-I $RUNNER_TEMP/tess-generated \
      -I $RUNNER_TEMP/tesseract/src/ccutil \
      -I $RUNNER_TEMP/tesseract/src/ccstruct \
      -I $RUNNER_TEMP/tesseract/src/lstm \
      -I $RUNNER_TEMP/tesseract/src/arch \
      -I $RUNNER_TEMP/tesseract/src/viewer \
      -I $TESS_ORACLE_DIR/include/leptonica \
      -I $RUNNER_TEMP/tesseract/include"
  src="$RUNNER_TEMP/tesseract/src"
  g++ $flags -ffunction-sections -fdata-sections -Wl,--gc-sections $includes \
      tests/native/network/graph.cpp \
      "$src/lstm/network.cpp" \
      "$src/lstm/plumbing.cpp" \
      "$src/lstm/series.cpp" \
      "$src/lstm/parallel.cpp" \
      "$src/lstm/reversed.cpp" \
      "$src/lstm/input.cpp" \
      "$src/lstm/dropout.cpp" \
      "$src/lstm/reconfig.cpp" \
      "$src/lstm/maxpool.cpp" \
      "$src/lstm/convolve.cpp" \
      "$src/lstm/fullyconnected.cpp" \
      "$src/lstm/lstm.cpp" \
      "$src/lstm/networkio.cpp" \
      "$src/lstm/stridemap.cpp" \
      "$src/lstm/weightmatrix.cpp" \
      "$src/lstm/functions.cpp" \
      "$src/arch/dotproduct.cpp" \
      "$src/arch/intsimdmatrix.cpp" \
      "$src/arch/simddetect.cpp" \
      "$src/ccstruct/statistc.cpp" \
      "$src/ccutil/params.cpp" \
      "$src/ccutil/tprintf.cpp" \
      "$src/ccutil/serialis.cpp" \
      "$src/ccutil/errcode.cpp" \
      "$src/ccutil/tessdatamanager.cpp" \
      -o "$RUNNER_TEMP/network-graph-harness"
  mapfile -t models < <(find "$TESS_CORPUS_DIR/models" -type f -name '*.traineddata' | sort)
  test "${#models[@]}" -eq 12
  "$RUNNER_TEMP/network-graph-harness" "$reference" "${models[@]}" 2> /dev/null
  test "$(grep -c '^MODEL ' "$reference/network-models.txt")" -eq 12
  test "$(grep -c '^NET ' "$reference/network-synthetic.txt")" -eq 53
  test "$(find "$reference/synthetic" -name '*.bin' | wc -l)" -eq 53
  wc -l "$reference/network-models.txt" "$reference/network-synthetic.txt"
  # The oracle binary's own view of every model: the root spec and the serialized weight
  # count, the acceptance criterion of M1.5. `tessdump network` exists since the
  # oracle-5.5.5-r3 release. The workflow caches the oracle by the hash of
  # oracle/versions.env; a cache filled while the pinned release was not published yet
  # holds the fallback release (tools/oracle/fetch.sh), whose tessdump has no `network`
  # command. Fetch the pinned release into $RUNNER_TEMP in that case (public release
  # asset, no token needed).
  tessdump="$TESS_ORACLE_DIR/bin/tessdump"
  usage="$("$tessdump" help 2>&1 || true)"
  if ! grep -q '^  network ' <<< "$usage"; then
    # shellcheck disable=SC1091
    source oracle/versions.env
    repo="${GITHUB_REPOSITORY:-$(git remote get-url origin | sed -E 's#.*github\.com[:/]##; s#\.git$##')}"
    url="https://github.com/$repo/releases/download/$ORACLE_RELEASE/$ORACLE_ARCHIVE_NAME"
    pinned="$RUNNER_TEMP/oracle-$ORACLE_RELEASE"
    echo "The cached oracle has no 'tessdump network' (stale cache of the fallback release); fetching $url"
    rm -rf "$pinned"
    mkdir -p "$pinned"
    curl -fsSL --retry 3 "$url" | tar -xz -C "$pinned"
    tessdump="$pinned/bin/tessdump"
    usage="$("$tessdump" help 2>&1 || true)"
    grep -q '^  network ' <<< "$usage" \
      || { echo "FAIL: $ORACLE_RELEASE tessdump has no network command either"; exit 1; }
  fi
  for model in "${models[@]}"; do
    set_name="$(basename "$(dirname "$model")")"
    lang="$(basename "${model%.traineddata}")"
    mkdir -p "$reference/oracle/$set_name"
    "$tessdump" network "$TESS_CORPUS_DIR/models/$set_name" "$lang" \
      > "$reference/oracle/$set_name/$lang.network.txt" 2> "$RUNNER_TEMP/tessdump-network.err" \
      || { echo "FAIL: tessdump network rc=$? for $set_name/$lang"; cat "$RUNNER_TEMP/tessdump-network.err"; exit 1; }
  done
  test "$(find "$reference/oracle" -name '*.network.txt' | wc -l)" -eq 12
  cat "$reference/oracle/tessdata_fast/eng.network.txt"
} 2>&1 | tee ci-logs/network-reference.log

publish network-reference "$RUNNER_TEMP/network-reference"
