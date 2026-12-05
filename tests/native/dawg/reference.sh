#!/usr/bin/env bash
# Builds the native reference for the dictionary tests (M2.2) and writes it to $OUT:
#   wordlists/<set>_<lang>.<component>.txt   dawg2wordlist output for every dawg component
#   squished/<set>_<lang>.<component>.txt    harness.cpp "squished" output for the same dawgs
#   trie/<set>_<lang>.txt                    harness.cpp "trie" output, plus the .words.txt and
#                                            .patterns.txt files it generated from the model
#   roundtrip/                               wordlist2dawg and dawg2wordlist on the word list
#                                            of unittest/dawg_test.cc
# Run from the repository root. Environment:
#   TESS_SRC        upstream Tesseract 5.5.5 clone
#   TESS_GENERATED  directory with the generated tesseract/version.h
#   TESS_ORACLE_DIR native oracle (bin/combine_tessdata, bin/dawg2wordlist, bin/wordlist2dawg,
#                   include/leptonica)
#   TESS_CORPUS_DIR corpus with the 12 models
#   OUT             output directory
#   WORK            scratch directory (default: a new temporary directory)
set -euo pipefail

: "${TESS_SRC:?}" "${TESS_GENERATED:?}" "${TESS_ORACLE_DIR:?}" "${TESS_CORPUS_DIR:?}" "${OUT:?}"
WORK="${WORK:-$(mktemp -d)}"
SRC="$TESS_SRC/src"
HERE="tests/native/dawg"
TESTDATA="tests/Tesseract.Managed.Tests/Dict/testdata"

mkdir -p "$WORK" "$OUT/wordlists" "$OUT/squished" "$OUT/trie" "$OUT/roundtrip"

# The harness links the real dawg.cpp, trie.cpp and ratngs.cpp. ratngs.cpp refers to the blob
# classes in code that the harness never calls, so the unused sections are dropped by the linker.
g++ -DNDEBUG -DGRAPHICS_DISABLED -O2 -std=c++17 -ffunction-sections -fdata-sections -Wl,--gc-sections \
    -I "$TESS_GENERATED" -I "$SRC/ccutil" -I "$SRC/ccstruct" -I "$SRC/dict" -I "$SRC/lstm" \
    -I "$SRC/cutil" -I "$SRC/viewer" -I "$SRC/classify" -I "$SRC/textord" -I "$SRC/wordrec" \
    -I "$SRC/ccmain" -I "$SRC/arch" -I "$TESS_SRC/include" -I "${LEPTONICA_INCLUDE:-$TESS_ORACLE_DIR/include/leptonica}" \
    "$HERE/harness.cpp" \
    "$SRC/dict/dawg.cpp" "$SRC/dict/trie.cpp" "$SRC/ccstruct/ratngs.cpp" "$SRC/ccstruct/rect.cpp" \
    "$SRC/ccutil/unicharset.cpp" "$SRC/ccutil/unichar.cpp" "$SRC/ccutil/unicharmap.cpp" \
    "$SRC/ccutil/serialis.cpp" "$SRC/ccutil/errcode.cpp" "$SRC/ccutil/tprintf.cpp" \
    "$SRC/ccutil/params.cpp" \
    -o "$WORK/dawg-harness"
echo "Dawg harness built."

models=0
components=0
for model in $(find "$TESS_CORPUS_DIR/models" -type f -name '*.traineddata' | sort); do
  set_name="$(basename "$(dirname "$model")")"
  lang="$(basename "${model%.traineddata}")"
  tag="${set_name}_${lang}"
  prefix="$WORK/$tag."
  "$TESS_ORACLE_DIR/bin/combine_tessdata" -u "$model" "$prefix" > "$WORK/combine.log"
  for suffix in punc-dawg word-dawg number-dawg freq-dawg bigram-dawg unambig-dawg \
                lstm-punc-dawg lstm-word-dawg lstm-number-dawg; do
    dawg="$prefix$suffix"
    [ -f "$dawg" ] || continue
    case "$suffix" in
      lstm-*) unicharset="${prefix}lstm-unicharset" ;;
      *) unicharset="${prefix}unicharset" ;;
    esac
    case "$suffix" in
      *punc-dawg) kind=punc ;;
      *number-dawg) kind=number ;;
      *) kind=word ;;
    esac
    "$TESS_ORACLE_DIR/bin/dawg2wordlist" "$unicharset" "$dawg" "$OUT/wordlists/$tag.$suffix.txt" \
        > "$WORK/dawg2wordlist.log" 2>&1 || { cat "$WORK/dawg2wordlist.log"; exit 1; }
    "$WORK/dawg-harness" squished "$unicharset" "$dawg" "$kind" > "$OUT/squished/$tag.$suffix.txt" \
        2>> "$WORK/harness-stderr.log" || { tail -n 50 "$WORK/harness-stderr.log"; exit 1; }
    echo "$tag $suffix: $(wc -l < "$OUT/wordlists/$tag.$suffix.txt") words, $(wc -l < "$OUT/squished/$tag.$suffix.txt") harness lines"
    components=$((components + 1))
  done
  "$WORK/dawg-harness" trie "${prefix}lstm-unicharset" "$HERE/fixed_words.txt" "$HERE/fixed_patterns.txt" \
      "${prefix}lstm-word-dawg" word "$OUT/trie/$tag" > "$OUT/trie/$tag.txt" 2>> "$WORK/harness-stderr.log" \
      || { tail -n 50 "$WORK/harness-stderr.log"; exit 1; }
  echo "$tag trie: $(wc -l < "$OUT/trie/$tag.txt") harness lines"
  models=$((models + 1))
done
test "$models" -eq 12
test "$components" -ge 36

# unittest/dawg_test.cc: word list -> dawg -> word list with the native tools.
"$TESS_ORACLE_DIR/bin/wordlist2dawg" "$TESTDATA/eng.wordlist.clean.freq" \
    "$OUT/roundtrip/eng.wordlist.clean.freq.dawg" "$TESTDATA/eng.unicharset" > "$WORK/wordlist2dawg.log" 2>&1 \
    || { cat "$WORK/wordlist2dawg.log"; exit 1; }
"$TESS_ORACLE_DIR/bin/dawg2wordlist" "$TESTDATA/eng.unicharset" "$OUT/roundtrip/eng.wordlist.clean.freq.dawg" \
    "$OUT/roundtrip/eng.wordlist.clean.freq.roundtrip" > "$WORK/dawg2wordlist.log" 2>&1 \
    || { cat "$WORK/dawg2wordlist.log"; exit 1; }
test -s "$OUT/roundtrip/eng.wordlist.clean.freq.roundtrip"
echo "Dawg reference: $models models, $components dawg components, round trip $(wc -l < "$OUT/roundtrip/eng.wordlist.clean.freq.roundtrip") words."
