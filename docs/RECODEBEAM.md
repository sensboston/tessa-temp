# RecodeBeamSearch (M2.6)

`src/Tesseract.Managed/Lstm/RecodeBeam.cs` ports `lstm/recodebeam.h` and `recodebeam.cpp`. The header of the
file lists what is not ported: the debug printing. `ExtractBestPathAsWords` and `InitializeWord` are ported (they
build the `WERD_RES` of the words: fake blobs from the character boundaries, the ratings matrix with one
`BLOB_CHOICE` per character, `FakeWordFromRatings`); `ExtractBestPathAsWordsFront` is the part of
`ExtractBestPathAsWords` before the first `WERD_RES`, kept for the tests of the beam search alone. `LSTMRecognizer`
has `LoadDictionary`, `GetDict`, `search_`, `LabelsViaReEncode`, `RecognizeLineToBeam` (the first `RecognizeLine`
overload up to `ExtractBestPathAsWords`) and the complete `RecognizeLine(image_data, invert_threshold, debug,
worst_dict_cert, line_box, words, lstm_choice_mode, lstm_choice_amount)`, which fills a `PointerVector<WERD_RES>` and,
in the choice modes, the symbol choices and timesteps of the words. These functions have no right-to-left handling;
the words of a right-to-left model are in visual order, as upstream gives them.

Managed memory: `RecodeNode` is a class; the heaps hold references. Upstream moves the `DawgPositionVector` from
node to node (copy constructor and `operator=` of `RecodeNode`); here a pool of nodes and a pool of
`DawgPositionVector` give the same ownership, so a decode makes no allocations per time step when the pools are
warm. Nothing else differs: the order of operations, the types (float scores, double heap keys, `uint64` code
hash) and the heap sifting are the upstream ones.

## Tests

- `RecodeBeamTests` ports `unittest/recodebeam_test.cc` (synthetic outputs; `ExpectCorrect` without the words).
  Upstream builds each recoder with `ComputeEncoding` (training code) from unicharset files that are not in the
  repository; the tests use the real recoders of the corpus models (chi_sim: Han, hin: Indic, eng, deu, rus, ara,
  fast and best) and the pass-through recoder of the test unicharset. The three `DISABLED_` tests need
  eng_beam, zh_hans and vie.d data and are disabled upstream.
- `tests/native/recodebeam/harness.cpp` links the real `recodebeam.cpp`, `lstmrecognizer.cpp` and the files of the
  recognize harness (same `sources.txt`, `dotproduct=generic`). For every model it loads two recognizers, without
  and with the dictionary (`Load` with the language, as `--oem 1` does), and for every case of the recognize
  reference and two variants (B: invert threshold 0.7; E: image upside down, noise outputs) it runs the real
  `RecodeBeamSearch` and dumps: one hash per step of the whole lattice (all 60 heaps in heap order, every node
  field, the position of the prev node, the dawg positions), the best path as labels, as unichar ids with
  certainties and ratings (by bits) and xcoords, the character boundaries, the text, and the choice mode
  (timesteps, the five secondary beams, `ctc_choices`, `excludedUnichars`, `segmentedTimesteps`,
  `combineSegmentedTimesteps`). The search object lives from line to line, as `search_` does.
- `RecodeBeamReferenceTests` runs the managed pipeline from the line image (image preparation, network, beam
  search) for the same cases and compares everything above bit for bit.
- `tools/reference/250-recodebeam-reference.sh` also runs the oracle CLI
  (`--oem 1 --psm 13 -c dotproduct=generic`) on every image. The test compares its text with the managed text
  (variant B, dictionary, after the engine set-up of the model: the config of the model is read and
  `tessedit_char_blacklist` is applied to the unicharset, the config of hin blacklists `1`; sub-8-bit images are
  converted to 8 bit as `GetRectImage` does). Two things are outside of the beam search and handled in the test:
  right-to-left models are skipped (the CLI gives the text in logical order, `ResultIterator`/bidi, M5) and
  runs of spaces are collapsed (the words of the CLI are split at spaces).
- The words: the harness also calls the real `RecognizeLine` that fills the words, for every case, in two variants
  (B: invert threshold 0.7; R: the image rotated by 180 degrees before the call, threshold 0.0, noise outputs;
  the real function runs the network itself with `upside_down` false), with and without the dictionary and for
  `lstm_choice_mode` 0, 1 and 2, with a line box that moves with the index of the case. Every `WERD_RES` is dumped
  (word box, blank count, flags, fake blobs with outlines, `best_choice` and `raw_choice` with ratings and
  certainties by bits, states, permuter, script positions, the cooked choices, the ratings matrix with every
  `BLOB_CHOICE` list, reject map, flags, space certainty, `end`, and counts and hashes of the timesteps, the
  segmented timesteps and the symbol choices) into `recodebeam-words-expected.txt`.
  `RecodeBeamWordsReferenceTests` runs the full managed pipeline and compares every line.
