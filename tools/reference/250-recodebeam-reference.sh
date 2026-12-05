#!/usr/bin/env bash
# Native reference step: the real RecodeBeamSearch on the network outputs of line images, with and without
# the dictionary (M2.6). Run by tools/reference/run-all.sh in the CI reference job (repository root, Linux,
# TESS_ORACLE_DIR / TESS_CORPUS_DIR / REF_OUT set); needs the upstream clone and the generated version.h made by
# 040-list-reference.sh and the cases made by 220-recognize-reference.sh (cases.tsv and images/, taken from
# $RUNNER_TEMP/recognize-reference).
#
# tests/native/recodebeam/harness.cpp links the unchanged upstream files listed in
# tests/native/recodebeam/sources.txt (the same list as the recognize harness, with the generic dot products),
# loads every model with and without the LSTM dictionary and dumps, for every case and variant, the whole
# lattice of the beam search (one hash per step), the best path as labels, unichar ids, certainties, ratings
# and xcoords, the character boundaries, the choice mode (timesteps, secondary beams, symbol choices). The same
# images then go through the native tesseract CLI of the oracle (--oem 1 --psm 13, -c dotproduct=generic),
# and its text is appended as CLI rows (id, exit code, hex of stdout, "-" when empty). The published directory
# has cases.tsv, images/, recodebeam-expected.txt and recodebeam-words-expected.txt (the words of the real
# RecognizeLine that fills WERD_RES, see the harness); the tests read it from TESS_RECODEBEAM_REFERENCE and
# TESS_RECODEBEAM_EXPECTED.
set -euo pipefail
source tools/reference/lib.sh

mkdir -p ci-logs
{
  upstream="$RUNNER_TEMP/tesseract"
  generated="$RUNNER_TEMP/tess-generated"
  recognize="$RUNNER_TEMP/recognize-reference"
  reference="$RUNNER_TEMP/recodebeam-reference"
  build="$RUNNER_TEMP/recodebeam-build"
  test "$(git -C "$upstream" rev-parse HEAD)" = 4292f6890aa86ef64eba32090358f40f69dd6d28
  test -s "$recognize/cases.tsv"
  rm -rf "$reference" "$build"
  mkdir -p "$reference" "$build"
  cp "$recognize/cases.tsv" "$reference/cases.tsv"
  cp -r "$recognize/images" "$reference/images"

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
  done < tests/native/recodebeam/sources.txt > "$build/compile.txt"
  echo "g++ $flags $includes -c tests/native/recodebeam/harness.cpp -o $build/harness.o" >> "$build/compile.txt"
  xargs -P "$(nproc)" -I{} bash -c "{}" < "$build/compile.txt"
  g++ -Wl,--gc-sections "$build/harness.o" $objects \
      -L "$TESS_ORACLE_DIR/lib" -Wl,-rpath,"$TESS_ORACLE_DIR/lib" -lleptonica \
      -o "$build/recodebeam-harness"

  "$build/recodebeam-harness" "$TESS_CORPUS_DIR/models" "$reference/cases.tsv" "$reference/images" \
      "$reference/recodebeam-expected.txt" "$reference/recodebeam-words-expected.txt"
  test -s "$reference/recodebeam-expected.txt"
  test -s "$reference/recodebeam-words-expected.txt"
  grep -c "^WS" "$reference/recodebeam-words-expected.txt"
  tail -n 1 "$reference/recodebeam-words-expected.txt"
  grep -c '^STEPS' "$reference/recodebeam-expected.txt"
  tail -n 1 "$reference/recodebeam-expected.txt"

  # The native CLI on the same images: text of --oem 1 --psm 13, generic dot products.
  cli="$TESS_ORACLE_DIR/bin/tesseract"
  "$cli" --version 2>&1 | head -n 2
  rows="$build/cli"
  mkdir -p "$rows"
  run_one() {
    id="$1"; quality="$2"; lang="$3"; image="$4"
    set +e
    "$cli" "$reference/images/$image" stdout --tessdata-dir "$TESS_CORPUS_DIR/models/tessdata_$quality" \
        -l "$lang" --oem 1 --psm 13 -c dotproduct=generic > "$rows/$id.out" 2> "$rows/$id.err"
    rc=$?
    set -e
    hex="$(od -An -v -tx1 "$rows/$id.out" | tr -d ' \n')"
    printf 'CLI\t%s\t%s\t%s\n' "$id" "$rc" "${hex:--}" > "$rows/$id.row"
  }
  export -f run_one
  export cli reference rows TESS_CORPUS_DIR
  tail -n +2 "$reference/cases.tsv" | tr '\t' ' ' | xargs -P "$(nproc)" -L 1 bash -c 'run_one "$@"' _
  tail -n +2 "$reference/cases.tsv" | cut -f1 | while read -r id; do
    cat "$rows/$id.row" >> "$reference/recodebeam-expected.txt"
  done
  grep -c '^CLI' "$reference/recodebeam-expected.txt"
  grep '^CLI' "$reference/recodebeam-expected.txt" | cut -f3 | sort | uniq -c
  du -sh "$reference"
} 2>&1 | tee ci-logs/recodebeam-reference.log

publish recodebeam-reference "$RUNNER_TEMP/recodebeam-reference"
