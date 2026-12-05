#!/usr/bin/env bash
# Run the pinned corpus against the instrumented shared library.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
WORK="${ORACLE_WORK_DIR:-$ROOT/oracle-build}"
CORPUS="${TESS_CORPUS_DIR:?set TESS_CORPUS_DIR}"
OUT="${COVERAGE_OUT:-$ROOT/artifacts/coverage}"
MAX_SECONDS="${COVERAGE_MAX_SECONDS:-9000}"
PER_RUN="${COVERAGE_PER_RUN_SECONDS:-120}"
mkdir -p "$OUT/tmp" "$OUT/params"
OUT="$(cd "$OUT" && pwd)"
TESS="$WORK/prefix/bin/tesseract"
DUMP="$WORK/prefix/bin/tessdump"
CONFIG="$WORK/prefix/share/tessdata/configs"
[[ -x "$TESS" && -x "$DUMP" && -d "$CONFIG" ]]
start=$SECONDS
attempts=0; ok=0; failed=0; skipped=0
printf 'image\tmodel\tlanguage\tpsm\tvariant\tstatus\tseconds\n' > "$OUT/runs.tsv"
run() {
  local image="$1" model="$2" lang="$3" psm="$4" variant="$5"; shift 5
  local elapsed=$((SECONDS-start)) code before=$SECONDS status ext
  if (( elapsed >= MAX_SECONDS )); then
    printf '%s\t%s\t%s\t%s\t%s\tskipped-budget\t0\n' "$image" "$model" "$lang" "$psm" "$variant" >> "$OUT/runs.tsv"
    skipped=$((skipped+1)); return
  fi
  rm -f "$OUT/tmp"/*
  attempts=$((attempts+1))
  code=0
  printf "\n== %s %s %s psm=%s %s ==\n" "$image" "$model" "$lang" "$psm" "$variant" >> "$OUT/ocr.log"
  timeout --signal=TERM --kill-after=10s "$PER_RUN" "$TESS" "$CORPUS/$image" "$OUT/tmp/out" \
    --tessdata-dir "$CORPUS/models/tessdata_$model" -l "$lang" --oem 1 --psm "$psm" "$@" \
    >> "$OUT/ocr.log" 2>&1 || code=$?
  if (( code == 0 )); then
    ok=$((ok+1)); status=ok
    # Check each requested renderer, including a nonempty PDF. Empty box/text
    # outputs can be valid for an image with no recognized words.
    for ext in "${EXPECTED[@]}"; do
      if [[ ! -f "$OUT/tmp/out.$ext" ]]; then status="missing-$ext"; break; fi
    done
    if [[ "$status" != ok ]]; then ok=$((ok-1)); failed=$((failed+1)); fi
  else
    failed=$((failed+1)); status="exit-$code"
  fi
  printf '%s\t%s\t%s\t%s\t%s\t%s\t%s\n' "$image" "$model" "$lang" "$psm" "$variant" "$status" "$((SECONDS-before))" >> "$OUT/runs.tsv"
  echo "[$attempts] $image $model $lang psm=$psm $variant $status $((SECONDS-before))s"
}

# Keep parameter probes out of the shared-library coverage data: tessdump uses
# its own static build. Dump actual initialized values, not config text.
"$DUMP" params "$CORPUS/models/tessdata_fast" eng > "$OUT/params/default.txt"
for config in "$CONFIG"/*; do
  [[ -f "$config" ]] || continue
  "$DUMP" params "$CORPUS/models/tessdata_fast" eng "$config" \
    > "$OUT/params/$(basename "$config").txt" 2> "$OUT/params/$(basename "$config").err"
done

mapfile -t images < <(awk -F '\t' 'NR>1 && ($6=="pages" || $6=="blocks") {print $1}' "$ROOT/corpus/manifest.tsv")
[[ ${#images[@]} -gt 0 ]]
# Additional modes and switches are run first so that the time budget does not
# silently exclude them. PSM 1 and 12 are run once each without OSD.
EXPECTED=(txt)
for psm in 1 12; do run pages/phototest.tif fast eng "$psm" osd-fallback "$CONFIG/txt"; done
for method in 0 1 2; do run pages/phototest.tif fast eng 3 "threshold-$method" -c "thresholding_method=$method" "$CONFIG/txt"; done
run pages/phototest.tif fast eng 3 font-attributes -c lstm_font_attributes=1 "$CONFIG/txt"
run pages/phototest.tif fast eng 3 whitelist-blacklist -c tessedit_char_whitelist=ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 -c tessedit_char_blacklist=0123456789 "$CONFIG/txt"
# Each format is checked separately on one representative page. BOX renderers
# both write .box, so they cannot be safely combined into one process.
for format in txt tsv hocr alto page pdf lstmbox wordstrbox; do
  case "$format" in alto) ext=xml;; page) ext=page.xml;; lstmbox|wordstrbox) ext=box;; *) ext=$format;; esac
  EXPECTED=("$ext")
  run pages/phototest.tif fast eng 3 "renderer-$format" "$CONFIG/$format"
done
EXPECTED=(txt tsv hocr xml page.xml pdf box)
psms=(3 4 6 7 8 10 11 13)
# Rotate PSMs across images in each round. An exhausted budget then leaves
# a broader sample than running the whole corpus for one PSM at a time.
for round in "${!psms[@]}"; do
  for index in "${!images[@]}"; do
    image="${images[$index]}"
    psm="${psms[$(((round + index) % ${#psms[@]}))]}"
    case "$image" in
      */arabic.tif) langs=(eng ara) ;;
      */devatest.png|*/raaj.tif) langs=(eng hin) ;;
      *) langs=(eng deu) ;;
    esac
    for model in fast best; do
      for lang in "${langs[@]}"; do
        # Both box renderers write .box, so alternate them in the matrix.
        if (( (attempts + skipped) % 2 )); then box=lstmbox; else box=wordstrbox; fi
        run "$image" "$model" "$lang" "$psm" "matrix-$box" \
          "$CONFIG/txt" "$CONFIG/tsv" "$CONFIG/hocr" "$CONFIG/alto" "$CONFIG/page" "$CONFIG/pdf" "$CONFIG/$box"
      done
    done
  done
done
{
 echo "attempted: $attempts"; echo "successful: $ok"; echo "failed or timed out: $failed"
 echo "skipped due to time budget: $skipped"; echo "elapsed seconds: $((SECONDS-start))"
} | tee "$OUT/summary.txt"
if (( ok == 0 )); then
  echo "ERROR: no OCR run completed successfully" >&2
  exit 1
fi
