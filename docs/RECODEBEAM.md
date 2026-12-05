# RecodeBeamSearch (M2.6)

`src/Tesseract.Managed/Lstm/RecodeBeam.cs` ports `lstm/recodebeam.h` and `recodebeam.cpp`. The header of the
file lists what is not ported: `ExtractBestPathAsWords` and `InitializeWord` (they build `WERD_RES`, a parallel
task; `ExtractBestPathAsWordsFront` is the part of `ExtractBestPathAsWords` before the first `WERD_RES`) and the
debug printing. `LSTMRecognizer` has `LoadDictionary`, `GetDict`, `search_`, `LabelsViaReEncode` and
`RecognizeLineToBeam`, which is the first `RecognizeLine` overload up to `ExtractBestPathAsWords` (the overload
itself throws `NotImplementedException` after the beam search).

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
