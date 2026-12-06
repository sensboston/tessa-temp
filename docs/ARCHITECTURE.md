# Tesseract.Managed - Architecture

A fully managed C# port of the Tesseract OCR engine for .NET 8 and .NET 10. No P/Invoke,
no native binaries. Image processing comes from the Leptonica.Managed package.

This document maps the upstream C++ code to the port, draws the scope boundary, and records
the design decisions that every task depends on. Milestones are in `MILESTONES.md`.

## 1. Upstream reference

| Item | Value |
|---|---|
| Tesseract | tag `5.5.5`, commit `4292f6890aa86ef64eba32090358f40f69dd6d28` (2026-11-26) |
| License | Apache-2.0 |
| Leptonica | 1.87.0 through Leptonica.Managed 1.0.x (upstream needs 1.80 or later) |
| Models | `.traineddata` from tessdata_fast (int8) and tessdata_best (float) |
| Unit tests | `unittest/*.cc` (googletest), test images in the `test` submodule |

The pinned commit is also recorded in `UPSTREAM.md`. Upgrading the pin is a separate task.

## 2. Scope: the LSTM-only build

Upstream already defines the boundary. CMake option `DISABLED_LEGACY_ENGINE` removes the
files in `TESSERACT_SRC_LEGACY` (`cmake/SourceLists.cmake`) and the code inside
`#ifndef DISABLED_LEGACY_ENGINE` blocks in the other files. **We port exactly that build**
(`--oem 1`), without ScrollView debug graphics (`GRAPHICS_DISABLED`).

Size of the LSTM-only build (non-blank, non-comment lines, after removing legacy and
graphics blocks):

| Directory | Lines | Notes |
|---|---:|---|
| `api` | 5,066 | `TessBaseAPI`, renderers (text, hOCR, ALTO, PAGE, TSV, PDF, box) |
| `arch` | 2,086 | dot products and int8 matrix kernels per CPU (SSE, AVX, AVX2, AVX-512, FMA, NEON) |
| `ccmain` | 8,037 | page flow, thresholding, line recognition, iterators, paragraphs |
| `ccstruct` | 15,375 | data model: blobs, outlines, words, rows, blocks, page results |
| `ccutil` | 7,900 | containers, params, serialization, unicharset, recoder (see note) |
| `cutil` | 161 | old list helper |
| `dict` | 3,192 | dawgs (word lists), dictionary state for beam search |
| `lstm` | 7,200 | network layers, recognizer, beam search (see note) |
| `textord` | 29,052 | layout analysis: lines, tabs, columns, tables, rows, words, pitch |
| `classify`, `wordrec` | 122 | only class shells and params remain |
| `viewer` | 241 | stubs only |
| **Total** | **about 78,000** | |

Notes: `ccutil/universalambigs.h` (19,000 lines of data) is used only by the legacy engine
and is excluded. `lstm/functions.cpp` (8,192 lines) is a table of tanh and logistic values;
we generate it at build time or load it as a resource, not translate it by hand.

Out of scope, with the consequence for users:

| Excluded | Consequence |
|---|---|
| Legacy classifier (`classify`, `wordrec`, `adaptions`, `tfacepp`, ...) | `--oem 0` and `--oem 2` are not supported |
| `osdetect.cpp` (needs the legacy classifier and `osd.traineddata`) | PSM 0 (OSD only) is not supported; PSM 1 and 12 run without OSD, like 3 and 11. This is what upstream does in its own LSTM-only build (`baseapi.cpp`, `FindLines`) |
| `equationdetect.cpp`, `fixspace.cpp`, `fixxht.cpp`, `superscript.cpp`, `docqual.cpp` | not used by the LSTM path |
| `training/` | no model training; `combine_tessdata` may come later |
| OpenCL, ScrollView, `capi`, CLI | not needed; a small CLI exists only for the oracle and samples |

A managed orientation detector based on the LSTM model (try the four rotations, compare
confidence) is a possible extension after 1.0. It is not upstream behavior and must be
documented as ours.

### 2.1 New code, same behavior

The port is a new .NET library, not a line-by-line copy of C++ structure. What must stay
identical is **behavior**: the algorithms, their order of operations and their results,
because the native oracle is the only reliable check of 70,000 lines of heuristics, and
because "faster than native" means something only with the same output.

Old code is removed by evidence, not by impression:

- **Coverage map (M0.12).** Native Tesseract built with coverage runs the whole corpus in
  every supported page segmentation mode. Functions and branches that never run in the
  LSTM path are not ported: the contract has a stub that throws, with a note. If real input
  reaches a stub later, it is ported then, with a test from that input.
- **Parameters.** A parameter that only selects unreached code, or is never set to a
  non-default value by any upstream config, becomes a constant. Parameters used in real
  configs and documented options stay settable.
- **Structure is modern from the start**, independent of coverage: parameters, containers,
  serialization, error handling, logging and debug output follow .NET practice (section 5);
  debug drawing, `tprintf` noise, C API, UNLV formats and training hooks are not ported.

## 3. Data flow

```
TessBaseAPI.Init           TessdataManager -> LSTMRecognizer (network, unicharset, recoder)
                                           -> Dict (LSTM punc / word / number dawgs)
TessBaseAPI.SetImage       ImageThresholder holds the source Pix
TessBaseAPI.Recognize
 1. Threshold              thresholder.cpp: Otsu (Tesseract's own, otsuthr.cpp, default),
                           LeptonicaOtsu (pixOtsuAdaptiveThreshold), Sauvola (pixSauvolaBinarizeTiled)
 2. SegmentPage            pagesegmain.cpp
    PSM 2, 3, 4, 11    ->  AutoPageSeg: LineFinder (remove lines), ImageFind (photo mask),
                           ColumnFinder (strokewidth, tabfind, colpartition, tablefind)
    PSM 5..10, 13      ->  one block for the whole image
 3. TextordPage            textord: makerow (rows), baseline detection, tospace / wordseg
                           (words), topitch / pithsync / cjkpitch (fixed pitch)
 4. PAGE_RES               words of a row with similar height are merged into one WERD_RES
                           (pageres.cpp, ROW_RES), so LSTM mostly sees whole text lines
 5. recog_all_words        control.cpp, pass 1 only for LSTM
    LSTMRecognizeWord      linerec.cpp: cut the line image (GetRectImage), normalize height
    RecognizeLine          lstmrecognizer.cpp: input -> Network.Forward -> NetworkIO
    RecodeBeamSearch       recodebeam.cpp: CTC decoding with recoder and dawgs
    SearchWords            split the line result back into words with boxes and confidence
 6. Paragraphs, fonts      paragraphs.cpp; fontstyle.cpp when lstm_font_attributes is set
 7. Output                 PageIterator / LTRResultIterator / ResultIterator, renderers
```

Two consequences for the port order:

- LSTM recognition (steps 5 and the model loading) does not need layout analysis. With
  PSM 13 (raw line) the whole image is one line. This is the first end-to-end target.
- Layout analysis (steps 2 to 4) is the largest and most heuristic part (`textord`,
  29,000 lines). It is ported after recognition works, in stages: single block first
  (makerow, words), then full page segmentation (column finder, tables).

## 4. Module map

One assembly, `Tesseract.Managed`. The internal dependencies between upstream directories
are dense (textord uses ccstruct and ccmain types everywhere), so splitting into several
assemblies would only add public surface. Folders and namespaces follow upstream directories:

| Upstream | Folder / namespace | Content |
|---|---|---|
| `include/tesseract`, `api` | `Api` / `Tesseract` (public) | engine, iterators, renderers, enums |
| `ccmain` | `CCMain` (internal) | `Tesseract` class, control, linerec, thresholder, paragraphs |
| `ccstruct` | `CCStruct` (internal) | blobs, outlines, words, rows, blocks, page results, geometry |
| `ccutil` | `CCUtil` (internal) | lists, params, serialization, unicharset, recoder |
| `dict` | `Dict` (internal) | dawgs, trie, dictionary state |
| `lstm` | `Lstm` (internal) | layers, NetworkIO, weight matrices, recognizer, beam search |
| `arch` | `Arch` (internal) | dot products and int8 kernels on `System.Runtime.Intrinsics` |
| `textord` | `Textord` (internal) | layout analysis |

Each ported file starts with a header naming the upstream file and the pinned tag. One C#
file per upstream `.cpp`/`.h` pair where practical, so a reviewer can compare side by side.

Models are not in the main package. They load from a file, a stream or a byte array.
Separate model packages per language are a later decision.

## 5. Translation rules

These rules exist so that the port stays comparable with upstream line by line and the
oracle can demand exact results.

**Data structures**

- Intrusive lists `ELIST`, `ELIST2`, `CLIST` and their iterators (`mark_cycle_pt`,
  `cycled_list`, `add_before_then_move`, `extract`, `sort`, ...) are ported as generic
  classes with the same semantics, not replaced with `List<T>`. Textord mutates lists while
  iterating, and the iteration order decides the results. About 46 list types use them.
- `GENERIC_2D_ARRAY`, `GenericVector`, `PointerVector`, `GenericHeap`, `KDPair` get small
  managed equivalents with the same behavior (including stable or unstable sort order: if
  upstream uses `std::sort`, which is not stable, ties must be handled the same way; every
  such sort is listed and checked).
- `TBOX`, `ICOORD`, `FCOORD` and similar small types become structs.
- Ownership comments (`Owned pointer`, `delete`) disappear; where upstream relies on
  destruction order or reuse of a deleted object, the port keeps the same logic explicitly.

**Images**

- `Image` (ccstruct/image.h) is a thin wrapper over `Leptonica.Pix`.
- Raw pixel access (`pixGetData`, `GET_DATA_BIT/BYTE`, `SET_DATA_*`, about 35 places outside
  legacy) uses `Pix.Data` (`uint[]`) and `Pix.Wpl` with the same word layout as Leptonica,
  through `Span<uint>`. No copies of whole images where upstream works in place.

**Parameters**

- About 540 parameters exist upstream (416 members, 121 globals; some are legacy). The LSTM
  build keeps every parameter it reads, with the same name, type and default, so config
  files and `SetVariable("name", "value")` work unchanged. Parameters are per engine
  instance; upstream globals that are really per-process (for example `dotproduct`) become
  explicit engine options.

**Class hierarchy**

- Upstream: `Tesseract : Wordrec : Classify : CCStruct : CCUtil`. In the LSTM build
  `Classify` and `Wordrec` keep only params and the `Dict` member. The port flattens this:
  one `Tesseract` class (internal) that owns the params, the `Dict`, the `LSTMRecognizer`
  and the `Textord`. The member names stay the same.

**Errors and output**

- `ASSERT_HOST` becomes an internal exception type; public API turns failures into
  documented exceptions or `false` where upstream returns an error code.
- `tprintf` debug output goes to an optional `TextWriter`/logger; off by default.
- Debug images (`DebugPixa`) are kept behind an option because they help the oracle.

## 6. Numbers and determinism

This section decides what "same result as native" means.

- Upstream builds with `FAST_FLOAT=ON` by default: `TFloat` is `float`. tessdata_best models
  are stored as double and converted to float at load. The port uses `float` the same way.
- **int8 path (tessdata_fast).** Weights are int8, inputs are quantized to int8, products are
  summed in int32, then multiplied by a per-row float scale. The integer sums are exact on
  every CPU, but the native SIMD kernels (AVX2, AVX-512) scale and round to int8 differently
  from the generic code: M1.1 found int8 layer outputs that differ by one between
  `dotproduct=auto` and `dotproduct=generic` on the same machine. So native Tesseract is not
  deterministic across CPUs even with fast models. **The reference for every model, fast and
  best, is native run with `dotproduct=generic`**, and the port's generic path must be
  bit-exact with it. Our own SIMD kernels (M6) must keep the integer sums exact and reproduce
  the generic scaling and rounding, so that the port gives the same bits on every CPU.
- **float path (tessdata_best).** `DotProduct` has generic, SSE, AVX, AVX-512, FMA and NEON
  versions with different summation order. Results differ in the last bits between them,
  even inside native Tesseract.
  - Our scalar reference path follows `DotProductGeneric` exactly and must be bit-exact with
    native run with `dotproduct=generic`.
  - Our SIMD paths may sum in another order. They are checked with a stated tolerance per
    layer, and the final text and word boxes must be identical on the corpus.
    The kernels, the selection by the parameter `dotproduct` (`generic` forces the exact sum),
    the stated tolerance and the speed numbers are in `docs/SIMD.md`.
- The native oracle is built with `-ffp-contract=off` so the compiler does not fuse
  multiply-add on its own. RyuJIT never contracts implicitly, so the managed side needs no
  setting; explicit `FusedMultiplyAdd` is used only where upstream uses FMA.
- Nonlinearities use the upstream tables (`functions.cpp`), not `Math.Tanh`.
- **Transcendental functions come from glibc, not from the platform runtime.** `SoftmaxInPlace`
  calls `std::exp`, which is glibc `expf` on the reference build. `MathF.Exp` is not a
  substitute: it is `expf` from the Microsoft CRT on Windows, from Apple libm on macOS and
  from the local glibc on Linux, and the three disagree in the last bit (for example one
  softmax step gives `0x3d5b89e7` on Linux and `0x3d5b89e6` on Windows).
  `CCUtil/GlibcMath.Expf` is therefore a line-by-line port of Arm optimized-routines
  `math/scalar/ha/expf.c` and `exp2f_data.c` (commit `414526d7a129`, MIT), which is the code of
  glibc 2.39 `e_expf.c` (checked: identical over all 2^32 floats, see `docs/GLIBC_MATH.md`):
  the 32-entry `exp2f` table,
  `invln2_scaled`, the three `poly_scaled` coefficients and the `shift = 0x1.8p+52` rounding
  trick, all in `double`, with `Math.FusedMultiplyAdd` at the five places where the
  `-mfma -mavx2` build of glibc fuses. Only bit-level integer and `double` operations are
  used, so the result is identical on every OS and CPU .NET supports. NaN is returned with
  the same quieted payload as `x + x` in C, not through `float` addition.
- `expf` has two glibc variants. x86_64 `ifunc` picks the FMA build when the CPU has FMA and
  AVX2 and the SSE2 build otherwise, and over `[-104, 89]` they disagree on exactly two
  floats: input `0x4202422f` (`32.5646`) and input `0xc27c65d9` (`-63.0995`), the second
  inside the range softmax feeds. The native harness calls `expf` on both of these inputs
  first and refuses to write a reference unless it is the FMA build, so the reference always
  comes from that build.
  The port follows the FMA build, which is what ubuntu-24.04 CI and every AVX2 x64 machine
  uses. A CPU without AVX2 that runs the native reference build would differ on those two
  floats, and only there.
- **Double `sin`, `cos` and `atan2` are CORE-MATH, not glibc.** `LLSQ::vector_fit` (and later the
  baseline detection and the PDF renderer) call them. glibc 2.39 is not correctly rounded
  (1 ulp errors on about 0.1% of the inputs) and its source is LGPL, so it is not ported.
  `CCUtil/CoreMath.Sin`, `Cos` and `Atan2` are ports of the CORE-MATH functions (MIT,
  correctly rounded, commit `e2e6db2d8dcb`), using only exact operations, so the result is
  the same on every OS and CPU. They differ from glibc by 1 ulp on rare inputs; the float
  results of `vector_fit` are compared with the glibc build in the fitting oracle. Details,
  licenses and numbers: `docs/GLIBC_MATH.md`.
- `double` vs `float` in non-LSTM code (layout, statistics) follows upstream types exactly.
  C# evaluates float expressions in float (no x87 extended precision), same as the native
  x64 build.

## 7. Leptonica.Managed dependency

The LSTM build calls 132 Leptonica functions. A check against the `// leptonica: name`
markers in Leptonica.Managed (2026-12-04) finds all of them ported except:

- `pixDestroy`, `boxDestroy`, `boxaDestroy`, `pixaDestroy`, `numaDestroy`, `ptaDestroy`,
  `bmfDestroy`, `lept_free`: not needed in .NET.
- `pixSetXRes`, `pixSetYRes`, `pixSetSpp`: available as properties `XRes`, `YRes`, `Spp`.

So no new Leptonica work is expected for the port itself. If an oracle comparison exposes a
difference inside Leptonica.Managed, it is fixed there with its own regression test and
released as a Leptonica.Managed patch version.

## 8. Public API

Decided 2026-12-04: two layers.

**Layer 1 - `TessBaseAPI` mirror.** The same classes, methods and semantics as upstream,
so that existing knowledge, samples and Stack Overflow answers transfer directly, and the
oracle tests can drive both sides the same way. Only the casing follows .NET
(`GetUTF8Text` stays, `TessBaseAPI` becomes `TessBaseApi`).

- `TessBaseApi`: `Init`, `SetImage(Pix)`, `SetRectangle`, `SetPageSegMode`, `SetVariable`,
  `Recognize`, `GetUTF8Text`, `GetHOCRText`, `GetTSVText`, `GetAltoText`, `MeanTextConf`,
  `GetIterator`, `AllWordConfidences`, `GetComponentImages`, ...
- `PageIterator`, `LTRResultIterator`, `ResultIterator`, `ChoiceIterator` with
  `PageIteratorLevel` (block, paragraph, line, word, symbol).
- Renderers (`TessTextRenderer`, `TessHOcrRenderer`, ...) over a `Stream`/`TextWriter`.
- Enums from `publictypes.h` keep their names and values (`PageSegMode`, `OcrEngineMode`,
  `PageIteratorLevel`, `PolyBlockType`, `Orientation`, `WritingDirection`, `TextlineOrder`).

**Layer 2 - .NET facade**, built only on layer 1, no logic of its own:

- `OcrModel`: loaded `.traineddata` (one or several languages), immutable, thread safe,
  shared. `OcrModel.Load(path | Stream | byte[])`.
- `OcrEngine`: created from a model and `OcrOptions` (page segmentation mode, thresholding,
  variables). `Recognize(Pix | Stream | path)` returns `OcrPage`; async overloads with
  `CancellationToken` and `IProgress<int>` (mapped to upstream `ETEXT_DESC`).
- `OcrPage` -> `OcrBlock` -> `OcrParagraph` -> `OcrLine` -> `OcrWord` -> `OcrSymbol`:
  immutable records with text, bounding box, baseline, confidence, font attributes;
  `ToHocr()`, `ToTsv()`, `ToAlto()`.
- `IDisposable` only where a resource is really held; errors are exceptions.

The facade is designed after layer 1 works (milestone M5), so it reflects real behavior.

Thread safety: an engine instance is single-threaded like upstream. The loaded model
(network weights, unicharset, recoder, dawgs) is immutable after load and can be shared by
many engines, so a server keeps one model in memory and one engine per thread. This is an
improvement over upstream, where each `TessBaseAPI` loads its own copy.

## 9. Testing architecture

- **Native oracle.** Tesseract 5.5.5 built from the pinned commit with Leptonica 1.87.0,
  `-ffp-contract=off`, `dotproduct=generic` available. Used only by tests, never shipped.
  Prebuilt binaries are stored as release assets of our repository; CI does not build them
  or use apt on every commit.
- **Stage dumps.** A small patch adds dump points to the native build. Each stage has a
  text or binary dump format that both sides write, so a mismatch points to one stage:
  1. thresholded image
  2. line and image masks, column partitions, blocks
  3. rows (baseline, x-height), words (boxes)
  4. LSTM input image per line
  5. network outputs per layer
  6. beam search result per line (labels, certainties)
  7. final words, boxes, confidence; hOCR and TSV
- **Ported unit tests.** The relevant upstream `unittest/*.cc` (lstm, recodebeam,
  unicharcompress, stridemap, intsimdmatrix, dawg, linlsq, colpartition, tabvector,
  textlineprojection, paragraphs, pagesegmode, resultiterator, baseapi, layout) are ported
  to xUnit with the same expectations.
- **Corpus.** The pinned upstream `test` submodule images and models with clear licenses:
  synthetic and scanned pages, single and multiple columns, a page with a picture, and blocks
  in Latin, Arabic RTL and Devanagari. This pinned revision has no table, Cyrillic or Chinese
  page images; later additions need a clear license. Quality gate: text identical to native;
  CER/WER reported per page.
- **Mutation check.** For each oracle test, breaking one line of the port must make the
  test fail. A test that passes against a broken port is not a test.
- **Exhaustive transcendental checks.** `expf` is verified over its whole input range, not
  on samples: the native harness hashes all 2,239,889,410 float bit patterns in `[-104, 89]`
  in blocks of 2^20 (64-bit FNV-1a per block) and writes the 23 boundary and NaN/infinity
  cases as exact bits. The xUnit test recomputes the blocks and the special values and
  compares them, so any last-bit difference anywhere in the range fails with the block
  number. The native run takes about 8 seconds here; the managed check runs the 2,138 blocks
  in parallel and the test fails on the first block that does not match.

## 10. Performance: the goal is to be faster than native

The goal is not parity. Tesseract.Managed should be faster than native Tesseract 5.5.5 on
the same machine, with the same results. Correctness comes first in every task, but the
design must not block the speed work.

**Where native Tesseract leaves speed on the table** (checked in 5.5.5 code):

1. **One thread.** OpenMP is off by default (`OPENMP_BUILD OFF`, issue #1662), so a page is
   recognized on one core. Lines are independent after layout; recognizing them in
   parallel gives near-linear gain on multi-core machines.
2. **Matrix-vector per time step.** `LSTM::Forward` computes each gate as one
   matrix-vector product over the concatenated `[x_t, h_t-1]` at every time step
   (`lstm.cpp`, `MatrixDotVector`). The input part `W_x * x_t` does not depend on the
   recurrence, so it can be computed for all time steps at once as a matrix-matrix product
   (cache-friendly, weights read once). Only `W_h * h_t-1` stays sequential.
3. **One line at a time.** Weights are read from memory for every line and every time
   step; matrix-vector products are memory-bound. Batching several lines (or both
   directions of a bidirectional layer) turns them into matrix-matrix products.
4. **A model per engine.** Each `TessBaseAPI` loads its own copy; we share one immutable
   model across threads (section 8), which also helps caches.

**Exactness is kept.** In the int8 path (tessdata_fast) the sums are integer, so splitting
`W_x x + W_h h` into two partial sums, batching lines, or changing the SIMD width gives
bit-identical sums; the float scaling and int8 rounding after the sums must follow the generic
code exactly (section 6). In the float path (tessdata_best) the summation order changes, so
these optimizations run under the tolerance rule of section 6, with the text-equal gate.

**Tools from current .NET:** `Vector128/256/512` and `System.Runtime.Intrinsics` (AVX2,
AVX-512, AVX-512 VNNI / AVX-VNNI for int8, `AdvSimd` dot product on ARM64, `PackedSimd` in
wasm); `TensorPrimitives` where it fits; `Parallel.For` / partitioned work; `Span<T>`,
`ArrayPool`, `stackalloc`, `SkipLocalsInit`; Dynamic PGO and NativeAOT. Leptonica.Managed
already has SIMD, multithreaded and GPU paths for thresholding and morphology.

**Honest expectations** (to be replaced by measurements):
- end-to-end on a multi-core machine: clearly faster than native (items 1 and 3);
- LSTM on one thread: native int8 kernels are already hand-written AVX2; we expect parity
  from the same kernels and a gain from item 2;
- layout analysis on one thread: pointer-heavy C++; parity is the target, gains come from
  profiling after M4, and from running stages in parallel where they are independent.

**Rules for the porting tasks (M0-M5), so speed can come later:**
- Keep the scalar reference path. Optimized paths are added beside it, selected by
  options, and tested against it.
- Layer and `NetworkIO` data layout must allow processing many time steps and many lines
  at once (contiguous rows, no per-step objects).
- No per-call allocations in `Forward`; scratch buffers like upstream `NetworkScratch`.
- Engine state per instance only; no static mutable state (it blocks parallelism).

**Measurement.** Benchmarks (BenchmarkDotNet) against native Tesseract through P/Invoke on
the same machine: per stage and end to end, one thread and all cores, x64 and ARM64. The
stand exists from M2 on, so every milestone reports its numbers. GPU (ILGPU) only if a
benchmark shows a gain for batch processing.

Targets that wrappers cannot reach: NativeAOT, trimming, browser-wasm, linux-arm64,
containers without native libraries.

**NativeAOT and trimming.** The library sets `IsAotCompatible`, so the trim, AOT and
single-file analyzers run on every build and give no warnings. The CLI sample can be
published with NativeAOT (needs the MSVC C++ build tools and `vswhere.exe` on `PATH`):

    dotnet publish samples/Tesseract.Managed.Cli -c Release -r win-x64 -p:PublishAot=true -f net10.0

The AOT option is off by default. The only warnings left come from the ILGPU assembly that
Leptonica.Managed depends on (IL2104, IL3053, IL3000, IL3002); the CLI keeps them as plain
warnings for AOT publish. The AOT build allows the x86-64-v3 instruction set (AVX2, FMA; the exe then needs a CPU that has them)
so that the float kernel is the same one the JIT picks; with the default baseline target
the confidence values of tessdata_best differ in the 7th digit. With that setting, text and
TSV output are byte for byte equal to the JIT build on the tested pages (tessdata_fast and
tessdata_best, `--psm 6`).

Measured on one Windows x64 machine (net10.0, wall clock of the whole process, five runs,
tessdata_fast, `--psm 6`; the machine was not idle, so read it as a rough guide):

| | JIT | NativeAOT |
|---|---:|---:|
| size of the publish output | 9.2 MB (with ILGPU and Leptonica.Managed dlls) | 11.7 MB (one exe) |
| one-word image (HelloGoogle) | 1.1 s | 0.2-0.3 s |
| one text paragraph (phototest) | 2.2-2.4 s | 0.5 s |
| one page block (eurotext) | 2.4-2.8 s | 0.8 s |

## 11. Open questions

1. Public API names: keep `TessBaseAPI`-like method names, or a more .NET-style surface
   with an advanced layer that mirrors upstream? (Proposal in section 8.)
2. `functions.cpp` tables: generate at build time from the upstream formula, or embed the
   upstream table as a resource? Generation must give the same bits; to be checked.
3. Model packages on NuGet: which languages, and fast vs best.
4. PDF renderer: upstream embeds a glyphless font (`pdf_ttf.h`); port as is (later milestone).
5. Sorting: `std::sort`, `std::nth_element` and `qsort` are not stable, so the order of equal
   elements depends on the C++ library. The oracle is built on ubuntu-24.04 (GCC 13, glibc 2.39);
   the port reproduces exactly these algorithms (M0.5). Native Tesseract built with another
   library (MSVC, libc++) may itself differ on ties.
