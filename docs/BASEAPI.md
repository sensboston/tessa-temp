# TessBaseApi subset and the text / TSV renderers (M2.12)

Layer 1 of the public API (ARCHITECTURE section 8): `TessBaseAPI` as `TessBaseApi`, namespace `Tesseract`, public.

| File | Upstream | Content |
|---|---|---|
| `Api/BaseApi.cs` | `api/baseapi.cpp`, `include/tesseract/baseapi.h` | `TessBaseApi`: `Version`, `SetInputName`, `SetOutputName`, `SetVariable`, `GetIntVariable`, `GetBoolVariable`, `GetDoubleVariable`, `GetStringVariable`, `GetVariableAsString`, `Init`, `InitForAnalysePage`, `SetPageSegMode`, `GetPageSegMode`, `SetImage` (Pix and bytes), `SetSourceResolution`, `SetRectangle`, `GetThresholdedImage`, `GetThresholdedImageScaleFactor`, `Recognize`, `GetUTF8Text`, `GetTSVText`, `MeanTextConf`, `AllWordConfidences`, `Clear`, `End`, `IsValidWord`; internal: `InternalSetImage`, `Threshold`, `FindLines`, `ClearResults`, `GetIterator`, `GetMutableIterator`, `GetLTRIterator` |
| `Api/Renderer.cs` | `api/renderer.cpp`, `include/tesseract/renderer.h` | `TessResultRenderer` (list of renderers, document life cycle), `TessTextRenderer`, `TessTsvRenderer`; output to a file, a stream or memory |
| `Api/StdString.cs` | (C++ `std::to_string(float)`) | the `%f` text of a float with the rounding of glibc (ties to even) that `GetTSVText` needs for the word confidence |
| `CCMain/PageSegMode.cs`, `CCMain/OcrEngineMode.cs` | `include/tesseract/publictypes.h` | the enums, now public, namespace `Tesseract` |

The public signatures use only `Pix` of Leptonica.Managed, the two enums, and BCL types. `Init` takes the data path, the language,
the engine mode (every mode runs the LSTM engine), config files, an ordered list of variables and the `set_only_non_debug_params`
flag. `GetUTF8Text` and `GetTSVText` return a string; `GetUTF8TextBytes` and `GetTSVTextBytes` return the UTF-8 bytes of the
upstream `char *`. `AllWordConfidences` returns one entry per word (no -1 terminator).

The iterators (`GetIterator`, `GetMutableIterator`, `GetLTRIterator`) are internal: the iterator classes are internal, because
their members use internal types of the engine (`PAGE_RES`, `Pta`, `BlamerBundle`, ...). They become public with the facade (M5).

## Not ported

- hOCR, ALTO, PAGE, PDF, box, UNLV, WordStr and OSD output, `ProcessPages` and its helpers (multi-page documents, TIFF, file lists),
  `TesseractRect`, `AnalyseLayout`, `GetRegions` / `GetTextlines` / `GetStrips` / `GetWords` / `GetConnectedComponents` /
  `GetComponentImages`, `GetTextDirection`, `DetectOrientationScript`, `DetectOS`, `GetBlockTextOrientations`, the C API, the
  other renderers: M5.
- `Init` from a memory buffer or with a `FileReader`, `GetInitLanguagesAsString`, `GetLoadedLanguagesAsVector`,
  `GetAvailableLanguagesAsVector`, `ReadConfigFile`, `ReadDebugConfigFile`, `PrintVariables`, `PrintFontsTable`,
  `SetDebugVariable`: not needed for the line path (M5).
- `RecognizeMultiColumn` (`textord_auto_columns` with a column-finding mode): M4; `Recognize` throws `NotImplementedException`
  for that combination, which is off by default.
- `DetectParagraphs` (M4): `Recognize` does not run it, so the rows of the page have no `PARA` (see ITERATORS.md).
- The legacy engine: `AdaptToWordStr`, `ClearAdaptiveClassifier`, the equation detector, the OSD engine, `SetDictFunc`,
  `SetProbabilityInContextFunc`, `GetUnichar`, `GetDawg`, `NumDawgs`, the training members, `tessedit_resegment_*`. The training
  branch of `Recognize` (`tessedit_train_line_recognizer`) throws `NotImplementedException`.
- The alpha channel removal of PNG input in `SetImage(Pix)`: the `Pix` of Leptonica.Managed has no input format.
- The renderers `TessUnlvRenderer`, `TessBoxTextRenderer`, `TessOsdRenderer`.

Differences, all documented in the file headers: `Init` forgets the image and the results when it starts the engine again (upstream
keeps pointers into the deleted engine); `Init` resolves `dotproduct` as `SIMDDetect::Update()` does in `tesseract.cpp` (the
generic dot product only, until M6); the getters of variables return false without an engine (upstream dereferences null); the
non-Otsu thresholding methods go through `ImageThresholder.ThresholdToPix` (which keeps its own window sizes, see
`ImageThresholder.cs`).

## Tests

`tests/native/baseapi/harness.cpp` is built by `tools/reference/340-baseapi-reference.sh` from the real library sources of the
`DISABLED_LEGACY_ENGINE` build (the object files of the tessclass reference are reused). It runs the real `TessBaseAPI` and the
real text and TSV renderers on the line images of the tessclass reference in twelve variants (see the header of the harness):
the normal path, the implicit `Recognize` of the getters, `SetRectangle`, a rectangle outside of the image, raw bytes without a
resolution, `SetSourceResolution`, a whitelist, PSM 7, `Clear`, `Init` again and `End`. The Devanagari split strategies are
`NO_SPLIT` on both sides (the splitter is M3.14).

`BaseApiReferenceTests` runs the same steps on the managed API and compares every dumped line as text, the texts byte for byte.
The stand-in tests use the page layout of `IteratorsTestApi` (`LineLayoutStandIn`, tests only) for PSM 13 while `BaselineDetect`
(M3.10) and `make_single_word` (M3.13) are not ported; the tests with the real layout (`RealPageLayoutFact`) are skipped with a
message while `SegmentPage` throws `NotImplementedException` and run by themselves after that, for all variants including PSM 7.

`BaseApiTests` ports the parts of `unittest/baseapi_test.cc` that need only these methods (`SetRectangleIsClippedToImage`,
`RecognizeWithoutLanguage`, `TestMultipleTessInstanceVariables`, `EmptyPageOutputConsistency`) and tests `StdString` and the
renderer base class.
