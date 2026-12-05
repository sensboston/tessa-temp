# Dict (M2.5)

`src/Tesseract.Managed/Dict/Dict.cs` ports `dict/dict.h`, `dict.cpp`, `context.cpp`, `hyphen.cpp` and the
LSTM part of `stopper.cpp`. The header of the file lists what is not ported and why (`permdawg.cpp` and
`NoDangerousAmbig` are legacy only, debug printing, the process-wide `GlobalDawgCache`).
Parameters are the ones that `LstmParams` already creates; `Dict` finds its 41 by name.

## Tests

- `tests/native/dict/harness.cpp` links the real upstream `dict.cpp`, `context.cpp`, `stopper.cpp`,
  `hyphen.cpp`, `dawg.cpp`, `trie.cpp`, `dawg_cache.cpp`, `ratngs.cpp`, `matrix.cpp` and what they need.
  It loads the dictionary of each of the 12 models (eng, deu, ara, hin, rus, chi_sim, fast and best) in
  three modes and runs LCG queries (`DictDifferentialTests` repeats them and compares one hash per
  query, the setup lines and the text of the first 12 queries):
  - `lstm`: `Dict::LoadLSTM`, as the recognizer does it. 20000 queries.
  - `lstmuser`: `LoadLSTM` with a user words file and a user patterns file made from the model.
    20000 queries.
  - `legacy`: `Dict::Load` on a small traineddata made from the LSTM components (punc, word, number,
    freq, unambig and bigram dawgs; none of the 12 models has them). 10000 queries.
  - six synthetic unicharsets (`synthetic:N`, see below), 20000 queries each.
- Queries: walks of dawg words and mutated words through `LetterIsOkay` from `default_dawgs` and
  `init_active_dawgs` (with the active positions after every step), `valid_word`,
  `valid_word_or_number`, `valid_punctuation`, `case_ok`, `absolute_garbage`, the hyphen state
  (`reset_hyphen_vars`, `set_hyphen_word` with ties, `has_hyphen_end`, `copy_hyphen_info`), `valid_bigram`,
  the dawg accessors, `AcceptableChoice`, `AcceptableResult`, `UniformCertainties`,
  `LengthOfShortestAlphaRun`, `adjust_word`, `add_document_word` and `ReplaceAmbig`.
- `DictTests` has unit tests on small dawgs. Upstream has no unit test of `Dict` itself
  (`unittest/recodebeam_test.cc` uses it through the beam search, M2.6).

## The pattern trie of `initialize_patterns`

`Dict::LoadLSTM` (and `Load`) makes the trie of the user patterns with `getUnicharset().size()`, then
`Trie::initialize_patterns` inserts six unichars (the classes `\c \d \n \p \a \A`) into the unicharset
and sets `unicharset_size_` of the trie to the new size. `flag_start_bit_`, `letter_mask_` and the other
masks are not recomputed (`Dawg::init` ran in the constructor with the old size). An edge stores its
unichar id in `flag_start_bit_` bits (7 bits for 112..127 unichars); a class id that does not fit goes into
the flag bits (`link_edge` ORs the id in), and is read back as `id & letter_mask_`.

What the native build (gcc 11 and 13, x86-64, `-O2`) does, measured with the harness:

| model | size | size + 6 | bits | class ids that do not fit |
|---|---|---|---|---|
| eng, deu, ara | 112, 116, 85 | 118, 122, 91 | 7 | none |
| chi_sim | 4022 | 4028 | 12 | none |
| hin | 123 | 129 | 7 | `\A` (128) |
| rus | 125 | 131 | 7 | `\p` (128), `\a` (129), `\A` (130) |

- hin: the unicharset has no backslash, so `UNICHARSET::step` cannot read any escape and every pattern
  with a class is dropped ("empty word"); only literal patterns are inserted (like in ara, which does not
  overflow). The overflow of `\A` is never used by an edge. Lookups with the class ids of a letter
  (`unichar_id_to_patterns`) find nothing, as they should.
- rus: the unicharset has `\` and `*` but no Latin letters; escapes are read and the classes become edges.
  The patterns with `\p`, `\a` or `\A` (the ids that do not fit) are inserted with a wrong letter and wrong
  flags (the edge reads back as unichar `id & 127`, with the marker flag set by bit 7), the order of the root
  edges no longer matches the masked letters that the binary search of node 0 compares, and `word_in_dawg`
  fails after the insert:
  upstream prints "failed to insert pattern". In the reference 111 of 202 patterns (fast) and 105 (best)
  fail; a few literal patterns that follow the broken edges in the root fail too. The pattern dawg then
  answers with the permuter of the patterns that were inserted. All this is deterministic: the same
  results on every run, and the harness built with `-D_GLIBCXX_ASSERTIONS` (vector bounds checks) ran all 30
  model and mode combinations with 20000 queries without a failure.
- synthetic unicharsets with Latin letters, sizes 120 and 250 (no overflow: 0 of 42 patterns fail) and
  124, 126, 127 and 253 (24 to 31 of 42 fail).

Our rule: the native build is the reference, so the managed `Trie` (M2.2) keeps the stale masks exactly
like upstream and `Dict` does not correct anything. The reference sections (`lstmuser` of hin and rus, the
synthetic ones) compare the setup lines (edge masks, the pattern ids and which of them overflow, a hash
over all edges of the trie, the first 12 edges of the first 40 nodes) and every query; they all match.

Limit: one node of the pattern trie can hold at most `2^flag_start_bit_` forward edges, because an
`EDGE_REF` has `flag_start_bit_` bits for the edge index. The root gets one more edge for every pattern
that starts with a class id that does not fit (it is never found, so it is never shared). With enough such
patterns (the synthetic unicharset of 127 unichars and 200 patterns reaches 150 edges at the root) an
`EDGE_REF` points to another node and `deref_edge_ref` reads outside of `nodes_` or `forward_edges`:
undefined behavior upstream (it reads garbage and goes on; the harness built with `-D_GLIBCXX_ASSERTIONS`
aborts in that case), and an `ArgumentOutOfRangeException` here. That case has no defined native result, so the
reference keeps below the limit (the synthetic sections use 40 patterns, the real ones stay below it:
`maxedges` in the setup lines). The real hin and rus pattern files of the reference have at most 122
edges at one node.
