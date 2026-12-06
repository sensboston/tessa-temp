# Tesseract.Managed - Milestones

Scope, module map and rules are in `ARCHITECTURE.md`. This document cuts the work into
milestones and tasks with fixed boundaries and checkable results.

## 1. How tasks work

**Size.** One task ports at most about 1,500-2,000 lines of upstream code (counted as
non-blank, non-comment lines of the LSTM-only build, shown as "~N" below). Larger files are
split by function groups. One task = one branch = one pull request.

**Owners.** `A` - implementation task (assigned to an implementer). `L` - lead task:
infrastructure, oracle, contracts, integration, review. A task with owner `A` starts only
after its contract is in the repository.

**Contract first.** Before an `A` task starts, the lead commits:
1. the C# files of the task with all types and member signatures, bodies
   `throw new NotImplementedException()`, upstream file and line references in comments;
2. the acceptance tests, failing;
3. the oracle data the tests read (dumps from the native build), when the task needs it.

The implementer fills the bodies. Changing a signature or a test needs the lead's approval
in the pull request.

Exception: when the task text says so (for example, when the oracle is a system library and
the harness itself is the deliverable, as in M0.5), the implementer writes the acceptance tests
and the native harness from the specification in the task text. The lead reviews the harness
first: it must call the real native code, never a copy or a reimplementation.

**Definition of done** (every task):
- all acceptance tests of the task pass, on CI, on every commit of the branch;
- no test of an earlier task is broken or weakened;
- every ported function has the upstream reference comment; no behavior invented;
- mutation check by the reviewer: breaking one line of the port makes a test fail;
- the pull request is reviewed and merged by the lead; the implementer never merges.

**Stop rules** for the implementer: two red CI runs in a row on the same problem - stop and
report; a test seems wrong - stop and report, do not change it; upstream code unclear -
ask, do not guess.

**Oracle levels** used in acceptance criteria:
- **exact** - bit-exact or byte-exact against the native dump;
- **exact-generic** - bit-exact against native run with `dotproduct=generic`;
- **text** - same text, boxes and confidences in TSV against native.

**Corpus sets** (defined in M0): `models` - eng, deu, rus, ara, hin, chi_sim, jpn_vert in
fast and best; `lines` - single text line images; `blocks` - single-column text blocks;
`pages` - full pages (multi-column, tables, images, mixed scripts).

## 2. Overview

| Milestone | Result | Gate (all must be true) |
|---|---|---|
| M0 Foundation | repo, CI, native oracle, corpus, base containers, model file reading | all components of every `models` file read; unicharset and recoder dumps exact |
| M1 Network | line image to network output and greedy text, no dictionary | every layer output exact (fast) and exact-generic (best) on `lines` |
| M2 Line OCR | PSM 13 end to end through `TessBaseApi`, beam search with dictionary | TSV text-equal on `lines` for all `models` |
| M3 Block layout | PSM 5, 6, 7, 8, 10 (single block, line, word, char) | blobs, rows and words dumps exact; TSV text-equal on `blocks` |
| M4 Page layout | PSM 1, 2, 3, 4, 11, 12; paragraphs | blocks and partitions dumps exact; TSV and hOCR text-equal on `pages` |
| M5 API and output | full layer 1 API, all renderers, .NET facade, shared models | ported API tests pass; all renderers byte-equal to native |
| M6 Faster than native | SIMD kernels, batched and split LSTM, parallel lines, AOT and wasm | faster than native end to end on multi-core; M1-M5 gates still green |
| M7 Release 1.0 | fuzzing, packages, docs, samples | fuzzing clean; NuGet packages published |
| M8 Applications | Avalonia desktop app, in-browser web version | apps released; built only on the public facade |

Milestones are sequential. Inside a milestone, tasks without a dependency between them can
run in parallel.

## 3. Tasks

### M0 - Foundation

| ID | Owner | Upstream | Deliverable | Acceptance |
|---|---|---|---|---|
| M0.1 | L | - | Repository, solution, `Directory.Build.props` like Leptonica.Managed, projects `src/Tesseract.Managed`, `tests/Tesseract.Managed.Tests`, `tests/Oracle`, `bench`; CI in two levels (branch: one OS; PR: ubuntu/windows/macos x net8/net10), timeouts, no apt | CI green on an empty test |
| M0.2 | L | CMake | Workflow (manual) that builds Leptonica 1.87.0 and Tesseract 5.5.5 with `DISABLED_LEGACY_ENGINE=ON`, `-ffp-contract=off`, and publishes it as a release asset; CI downloads the asset | native `tesseract --version` and one OCR run in CI from the asset |
| M0.3 | L | - | Dump patch for the native build: `TESS_DUMP_DIR` environment variable, dump writers, first dump points (tessdata directory, unicharset, recoder). Later milestones add dump points. Formats and the `tessdump` tool: `docs/DUMPS.md` | dumps written in CI for every `models` file |
| M0.4 | L | - | Corpus and models fetch script with pinned commits and SHA-256 (tessdata_fast, tessdata_best, `test` submodule, extra images with clear licenses); CI cache | hashes verified; corpus sets listed in `tests/corpus.md` |
| M0.5 | A | `std::sort`, `std::nth_element`, `std::stable_sort` (libstdc++ of GCC 13), `qsort` (glibc 2.39), the toolchain of the native oracle (ubuntu-24.04) | Exact ports of these algorithms in `CCUtil/StdAlgorithms`. 76 sort calls in the LSTM build; `std::sort` and `qsort` are not stable, so ties are ordered by the algorithm and must match the oracle | native C++ harness compiled in CI with the same toolchain; for many seeds, sizes 0..5000 and key ranges with many ties, the resulting permutations are identical |
| M0.6 | A | `ccutil/elst, elst2, clst` ~2,150 | Intrusive lists and iterators with upstream semantics | ported `list_test`; tests for every iterator operation, including mutation during iteration and `sort` |
| M0.7 | A | `ccutil/helpers` (IntCastRounded, ClipToRange, UpdateRange, TRand, ...), `kdpair` (KDPairInc and what the LSTM build uses), `genericheap`, `sorthelper`, `genericvector` (only what `PointerVector` needs) ~900 | Base containers and helpers. Not ported (legacy only, see M0.12): `BITVECTOR`, `QRSequenceGenerator`, `cutil/oldlist`, `choose_nth_item` | ported `heap` test and the `PointerVector` part of `genericvector` test; native harness compares heap pop order with equal keys, rounding helpers on edge values and the `TRand` sequence |
| M0.8 | A | `ccutil/serialis, tessdatamanager, errcode, tprintf, tesserrstream` ~1,000 | `TFile` reading (endianness, versions), `TessdataManager` | ported `tfile` test; component list, sizes and version string exact for every `models` file |
| M0.9 | A | `ccutil/params, scanutils, ccutil` ~1,000 | Parameter registry (int, bool, double, string; per instance), config file reading | ported `scanutils` test; reading every config in `tessdata/configs` gives the same values as a native dump |
| M0.10 | A | `ccutil/unichar, unicharmap, unicity_table, unicharset` ~2,000 | UTF-8 helpers, `UNICHARSET` load and properties | ported `unichar`, `unicharset_load` tests; property dump exact for every `models` file |
| M0.11 | A | `ccutil/unicharcompress` ~480 | Recoder (`UnicharCompress`) | ported `unicharcompress` test; code table dump exact for every `models` file |
| M0.12 | L | all | Coverage map: native build with gcov, run on the whole corpus in every supported PSM with fast and best models. Output: list of functions and branches never executed, and of parameters never read with a non-default value | `docs/COVERAGE.md`; every later task contract marks unreached code as not ported (see ARCHITECTURE 2.1) |

### M1 - Network forward pass

| ID | Owner | Upstream | Deliverable | Acceptance |
|---|---|---|---|---|
| M1.1 | L | - | Dump points: per-layer outputs (`NetworkIO`) for one line, model spec, weights summary; `lines` set chosen | dumps in CI for `lines` x `models` |
| M1.2 | A | `lstm/functions` (tables), `arch/dotproduct` (generic), `arch/intsimdmatrix` (generic), `arch/simddetect` (selection only) ~600 + tables | Nonlinearity tables (generated or embedded, bit-exact), scalar dot products, generic int8 matrix product | ported `functions` test; tables bit-equal to upstream; `intsimdmatrix` test generic part |
| M1.3 | A | `lstm/weightmatrix` ~590 | Weight matrix: deserialize (int8 and float, old and new formats), `MatrixDotVector` both modes | ported `weightmatrix_*` and `matrix_deserializesize` tests; product on dumped vectors exact |
| M1.4 | A | `lstm/static_shape, stridemap, networkio, networkscratch` ~1,450 | `StrideMap`, `NetworkIO` (float and int8 storage), scratch buffers | ported `stridemap`, `networkio` tests |
| M1.5 | A | `lstm/network, plumbing, series, parallel, reversed, input, dropout, reconfig, maxpool, convolve, fullyconnected` (deserialization and spec only) ~900 | Load the network graph from `.traineddata` | `Spec()` string and weight counts equal to native for every `models` file; ported `plumbing_dimensions` test |
| M1.6 | A | same files, forward pass ~1,000 | `Forward` of every non-LSTM layer | outputs of all layers before the first LSTM exact on `lines` (fast) and exact-generic (best) |
| M1.7 | A | `lstm/lstm` ~790 | LSTM layer forward (1D, 2D, summary, softmax variants) | every layer output exact (fast), exact-generic (best) on `lines`; ported `lstm_layer` test |
| M1.8 | A | `ccstruct/imagedata` (recognition part), `lstm/input` (image preparation), `lstm/lstmrecognizer` (load, `RecognizeLine` to outputs, `LabelsFromOutputs`) ~1,300 | From a line image to network outputs and greedy text | full forward from image exact (fast) and exact-generic (best); greedy labels and text equal on `lines` x `models` |

### M2 - Line OCR (PSM 13)

| ID | Owner | Upstream | Deliverable | Acceptance |
|---|---|---|---|---|
| M2.1 | L | - | Dump points: beam search output per line, dictionary traces; `TessBaseApi` layer 1 contract (subset) | dumps in CI |
| M2.2 | A | `dict/dawg, dawg_cache, trie, matchdefs` ~1,750 | Dawgs (squished format), trie | ported `dawg` test; full word list of every dawg in `models` equal to native `dawg2wordlist` |
| M2.3 | A | `ccstruct/rect, points, quadratc, mod128` ~1,100 | Geometry types (`TBOX`, `ICOORD`, `FCOORD`, ...) | ported `rect`, `points` tests |
| M2.4 | A | `ccstruct/ratngs, matrix` ~1,700 | `BLOB_CHOICE`, `WERD_CHOICE`, ratings `MATRIX` | ported `ratngs`, `matrix` tests |
| M2.5 | A | `dict/dict, stopper, context` (LSTM part) ~1,400 | `Dict` as used by beam search and word acceptance | dictionary trace dumps exact on `lines` |
| M2.6 | A | `lstm/recodebeam` ~1,420 | `RecodeBeamSearch` | ported `recodebeam`, `lstm_recode` tests; beam output (labels, certainties) exact (fast), exact-generic (best) on `lines` |
| M2.7 | A | `ccstruct/werd, ocrrow, ocrblock, pdblock, polyblk, normalis` ~2,150 | Page structure: words, rows, blocks, `DENORM` | ported `denorm` test; unit tests from upstream comments |
| M2.8 | A | `ccstruct/pageres, boxword, rejctmap, seam, split, blamer` (non-debug part) ~2,000 | `PAGE_RES`, `WERD_RES`, iteration over results | ported `pageres` test |
| M2.9 | A | `ccmain/thresholder`, `ccstruct/otsuthr, image` ~600 | Thresholding: Otsu (Tesseract), Leptonica Otsu, Sauvola | thresholded image exact for all three methods on `pages` |
| M2.10 | A | `ccmain/tesseractclass, tessedit, control` (pass 1), `linerec`, `pagewalk`; `classify`, `wordrec` shells ~2,000 | `Tesseract` class, init from model, pass 1 recognition, `SearchWords` | word dump (text, box, certainty) exact for PSM 13 on `lines` |
| M2.11 | A | `ccmain/pageiterator, ltrresultiterator, resultiterator, mutableiterator` ~1,570 | Result iterators | ported `resultiterator` test (PSM 13 cases) |
| M2.12 | A | `api/baseapi` (subset), `api/renderer` (text, TSV) ~900 | `TessBaseApi`: `Init`, `SetImage`, `SetPageSegMode`, `SetVariable`, `Recognize`, `GetUTF8Text`, `GetTSVText`, `MeanTextConf` | text and TSV text-equal for PSM 13 on `lines` x `models`; ported `baseapi` test (PSM 13 cases) |
| M2.13 | L | - | Benchmark stand: native through P/Invoke vs managed, PSM 13, per stage | first numbers in `docs/benchmarks.md` |

### M3 - Single block layout (PSM 5, 6, 7, 8, 10)

| ID | Owner | Upstream | Deliverable | Acceptance |
|---|---|---|---|---|
| M3.1 | L | - | Dump points: outlines, blobs, rows (baseline, x-height), words before recognition; `blocks` set | dumps in CI |
| M3.2 | A | `ccstruct/crakedge, coutln`, `textord/scanedg, edgloop, edgblob` ~1,650 | Outline extraction from the binary image | outline dump (start point, step string) exact on `blocks` |
| M3.3 | A | `ccstruct/stepblob, blobs` ~1,800 | `C_BLOB`, `TBLOB`, `TWERD`, normalization | ported `blobs` test parts; blob dump exact |
| M3.4 | A | `ccstruct/blobbox, statistc` ~1,800 | `BLOBNBOX`, `TO_ROW`, `TO_BLOCK`, `STATS` | ported `stats` test |
| M3.5 | A | `ccstruct/linlsq, quadlsq, quspline, detlinefit, dppoint`; `textord/blkocc, underlin, sortflts` ~1,500 | Line and spline fitting, helpers | ported `linlsq` test; unit tests on dumped inputs |
| M3.6 | A | `textord/tordmain, textord, tovars`, `ccmain/pagesegmain` (non-auto path) ~1,400 | Textord driver for a single block | blob filtering dump exact |
| M3.7 | A | `textord/makerow` (part 1: row finding) ~1,100 | Row creation | row dump before baseline fitting exact |
| M3.8 | A | `textord/makerow` (part 2: baselines, x-height) ~1,100 | Row fitting | row dump (baseline, x-height) exact |
| M3.9 | A | `textord/oldbasel` ~1,400 | Old baseline fitting | row dump exact on blocks that use it |
| M3.10 | A | `textord/baselinedetect` ~760 | Baseline detection | baseline dump exact |
| M3.11 | A | `textord/topitch` ~1,520 | Pitch detection | pitch decision dump exact |
| M3.12 | A | `textord/pithsync, pitsync1, fpchop` ~1,730 | Fixed pitch segmentation | word dump exact on fixed-pitch samples |
| M3.13 | A | `textord/tospace, wordseg, gap_map` ~1,960 | Word segmentation | word dump (boxes, fuzzy spaces) exact on `blocks` |
| M3.14 | A | `textord/cjkpitch, devanagari_processing` ~1,300 | CJK pitch, shirorekha split | word dump exact on chi_sim, jpn, hin samples |
| M3.15 | L | - | Integration for PSM 5, 6, 7, 8, 10 | TSV text-equal on `blocks` x `models` |

### M4 - Page layout (PSM 1, 2, 3, 4, 11, 12)

| ID | Owner | Upstream | Deliverable | Acceptance |
|---|---|---|---|---|
| M4.1 | L | - | Dump points: line masks, image mask, tab vectors, column partitions, blocks; `pages` set | dumps in CI |
| M4.2 | A | `textord/bbgrid, blobgrid, alignedblob` ~1,230 | Spatial grids, aligned blob search | unit tests on dumped inputs |
| M4.3 | A | `textord/linefind, imagefind` ~1,490 | Line removal, image (photo) mask | masks exact on `pages` |
| M4.4 | A | `textord/tabvector` ~1,000 | Tab vectors | ported `tabvector` test |
| M4.5 | A | `textord/tabfind` ~1,160 | Tab stop finding | tab vector dump exact |
| M4.6 | A | `textord/strokewidth` ~1,580 | Stroke width, text/non-text, neighbors | blob classification dump exact |
| M4.7 | A | `textord/ccnontextdetect, textlineprojection, equationdetectbase` ~800 | Non-text detection, line projection | ported `textlineprojection` test |
| M4.8 | A | `textord/colpartition` (part 1) ~1,300 | Column partitions | ported `colpartition` test parts |
| M4.9 | A | `textord/colpartition` (part 2) ~1,300 | Column partitions, continued | ported `colpartition` test |
| M4.10 | A | `textord/colpartitiongrid` ~1,440 | Partition grid | partition dump exact |
| M4.11 | A | `textord/colpartitionset, workingpartset` ~700 | Column sets | unit tests on dumped inputs |
| M4.12 | A | `textord/colfind` ~1,330 | `ColumnFinder` | block dump exact on `pages` without tables |
| M4.13 | A | `textord/tablefind` ~1,400 | Table finding | ported `tablefind` test |
| M4.14 | A | `textord/tablerecog` ~810 | Table structure | ported `tablerecog` test; block dump exact on table pages |
| M4.15 | A | `ccmain/paragraphs` (part 1) ~1,060 | Paragraph detection | ported `paragraphs` test parts |
| M4.16 | A | `ccmain/paragraphs` (part 2) ~1,060 | Paragraph detection, continued | ported `paragraphs` test; paragraph boundaries equal to native hOCR |
| M4.17 | L | - | `AutoPageSeg` integration, PSM 1, 2, 3, 4, 11, 12 | TSV and hOCR text-equal on `pages` x `models`; ported `pagesegmode`, `layout` tests |

### M5 - API and output

| ID | Owner | Upstream | Deliverable | Acceptance |
|---|---|---|---|---|
| M5.1 | A | `api/baseapi` (rest) ~1,000 | Full `TessBaseApi` surface of the LSTM build | ported `baseapi` test |
| M5.2 | A | `api/hocrrenderer, altorenderer, pagerenderer, wordstrboxrenderer, lstmboxrenderer`, box output ~1,800 | Renderers | output byte-equal to native on `pages` |
| M5.3 | A | `api/pdfrenderer, pdf_ttf` ~790 | Searchable PDF | PDF text layer equal to native (structure compare, not bytes: timestamps) |
| M5.4 | A | `ccmain/fontstyle, output` ~1,140 | Font attributes (`lstm_font_attributes`), output helpers | ported `fontstyle`, `fontattributes` tests |
| M5.5 | L | - | Shared immutable model across engines (see ARCHITECTURE 8) | ported `baseapi_thread` test; results with shared model equal to separate models |
| M5.6 | L+A | - | .NET facade (`OcrModel`, `OcrEngine`, `OcrPage` tree, async, cancellation, progress); design by L, implementation by A | facade results equal to layer 1 on `pages`; samples compile and run |

### M6 - Faster than native

Goal and reasoning: ARCHITECTURE section 10. Every task reports benchmark numbers against
native (one thread and all cores) and keeps the M1-M5 gates green.

| ID | Owner | Upstream | Deliverable | Acceptance |
|---|---|---|---|---|
| M6.1 | A | `arch/intsimdmatrix*` | int8 kernels: AVX2, AVX-512 / AVX-512 VNNI, AVX-VNNI, ARM64 dot product, wasm `PackedSimd` | exact against generic on all sets |
| M6.2 | A | `arch/dotproduct*` | Float dot products with `Vector128/256/512` and `AdvSimd` | per-layer outputs within the stated tolerance; text-equal on all sets |
| M6.3 | A | `lstm/lstm`, `weightmatrix` | Split gates into `W_x X` for all time steps (matrix-matrix) and recurrent `W_h h` | exact (fast), tolerance + text-equal (best); LSTM time measured. Done as opt-in (`LSTM.BatchInputs`): no speed-up measured, see `docs/SIMD.md` |
| M6.4 | A | `lstm/*` | Batched recognition of several lines per forward pass | exact (fast) against one-by-one; throughput measured |
| M6.5 | A | `ccmain/control`, `linerec` | Parallel recognition of lines (and of pages in a multi-page input) | results identical to sequential; scaling curve 1..N cores |
| M6.6 | L | - | Profiling (perf on Linux), allocation and data layout work in textord and lstm; parallel layout stages where independent | measured gain; no result change |
| M6.7 | L | - | NativeAOT, trimming, browser-wasm (with SIMD) samples in CI | samples run and give the same text |
| M6.8 | L | - | Published benchmark report vs native: x64 and ARM64, fast and best, one thread and all cores | `docs/benchmarks.md`; goal - faster end to end on multi-core |

### M7 - Release 1.0

| ID | Owner | Deliverable | Acceptance |
|---|---|---|---|
| M7.1 | A | Fuzzing (SharpFuzz) of `.traineddata` reading and of images | no crash, no hang beyond limits, only documented exceptions |
| M7.2 | L | Limits (image size, model size, time) as options with safe defaults | tests for every limit |
| M7.3 | L | Packages: `Tesseract.Managed`; model packages decision; NuGet trusted publishing | packages install and run in a clean project |
| M7.4 | L | README, API docs, samples, `THIRD-PARTY-NOTICES`, clean public repository | owner review |

### M8 - Applications

Built only on the public .NET facade; they are also its best test. Can start once M3 works
(single block OCR is already useful) and grow with M4-M6.

| ID | Owner | Deliverable | Acceptance |
|---|---|---|---|
| M8.1 | L | App design: Avalonia, one codebase for desktop (Windows, Linux, macOS) and browser (`Avalonia.Browser`, wasm); decide after measuring download size and wasm speed against a lighter web page on Blazor or plain JS + wasm | decision recorded with numbers |
| M8.2 | A | Desktop app: open or drop images and PDFs, page view with boxes over words, lines and blocks, text and hOCR / TSV / searchable PDF export, model manager (download languages), batch mode | runs on three OSes from CI artifacts |
| M8.3 | A | Web version: OCR fully in the browser, nothing uploaded to a server; models fetched on demand and cached | works offline after first load; same text as desktop |
| M8.4 | L | Hosting of the web version and release packaging of the desktop app | public URLs |

## 4. Rough size

85 tasks, 65 of them with an implementer part. Milestone sizes in upstream lines:
M0 ~7,900, M1 ~6,600, M2 ~16,600, M3 ~19,000, M4 ~17,700, M5 ~4,700; about 72,500 in total,
plus tests and infrastructure. The rest of the LSTM-only build (debug, stubs, `capi`) is
not ported.

## 5. Open points

- Corpus contents and licenses (M0.4) - the pinned upstream set is documented in
  `tests/corpus.md`; extra images are not included without a clear license.
- Whether `jpn_vert` and vertical text (PSM 5) stay in M3 or move to after 1.0.
- Exact tolerance per layer for SIMD float paths (M6.1), decided from measurements.
