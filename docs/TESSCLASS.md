# The Tesseract class and recognition pass 1 (M2.10)

Files (namespace `Tesseract.CCMain`, internal, LSTM build only):

| File | Upstream | Content |
|---|---|---|
| `CCMain/TesseractClass.cs` | `ccmain/tesseractclass.h/.cpp` | members, constructor, accessors, `Clear`, `SetBlackAndWhitelist`, `PrepareForPageseg`, `PrepareForTessOCR`, `WordData`, `TesseractStats` |
| `CCMain/TessEdit.cs` | `ccmain/tessedit.cpp`, `ccutil/ccutil.cpp` (`main_setup`) | `init_tesseract`, `init_tesseract_internal`, `init_tesseract_lang_data`, `ParseLanguageString`, `read_config_file` |
| `CCMain/Control.cs` | `ccmain/control.cpp` | `recog_all_words`, `SetupAllWordsPassN`, `SetupWordPassN`, `RecogAllWordsPassN`, `classify_word_and_language`, `classify_word_pass1`, `SelectBestWords`, `fix_rep_char` |
| `CCMain/LineRec.cs` | `ccmain/linerec.cpp` | `GetRectImage`, `LSTMRecognizeWord`, `SearchWords` |
| `CCMain/PageWalk.cs` | `ccmain/pagewalk.cpp` | `process_selected_words` |
| `CCMain/OcrClass.cs`, `OcrEngineMode.cs` | `include/tesseract/ocrclass.h`, `publictypes.h` | `ETEXT_DESC`, `OcrEngineMode` |
| `Classify/Classify.cs`, `Wordrec/Wordrec.cs` | `classify/classify.*`, `wordrec/wordrec.*`, `wordrec/tface.cpp` | the parts of the base classes that the LSTM build compiles: the `Dict`, six parameters, `prev_word_best_choice_`, `program_editup`, `end_recog` |

Upstream `Tesseract` derives from `Wordrec`, `Classify`, `CCStruct` and `CCUtil`; the port keeps one class
(ARCHITECTURE section 5) and the parts of the base classes are partial-class files. All parameters of the LSTM build
are made by `LstmParams` with the names, defaults and order of upstream; the code finds the ones it reads by name.
The sub-languages (`tessedit_load_sublangs`, `+` in the language string) each get an engine with its own member
parameters and the shared global parameters (`LstmParams(LstmParams)`).

## Not ported

- Everything under `#ifndef DISABLED_LEGACY_ENGINE`: pass 2 and passes 3-9 of `recog_all_words`, `ReassignDiacritics`,
  the adaptive classifier, the budgets, `classify_word_pass2`, the fonts table and `SetupUniversalFontIds`, the
  equation detector. `docqual.cpp`, `fixspace.cpp`, `superscript.cpp`, `reject.cpp`, `output.cpp` are not compiled in
  the LSTM build either.
- Training: `TrainLineRecognizer`, `TrainFromBoxes`, `GetLineData`, the box and applybox members.
- Interactive: `recog_pseudo_word`, `recog_interactive`, `check_debug_pt`, the debug images.
- `font_style_pass` (`ccmain/fontstyle.cpp`, runs only with `lstm_font_attributes`): throws `NotImplementedException`.
- `ShiroRekhaSplitter` (M3.14): only its state and the `NO_SPLIT` behavior; another strategy throws
  `NotImplementedException`.
- `acceptable_word_string` and `check_abbreviation`: only the legacy code calls them.

## Tests

`tests/native/tessclass/harness.cpp` is built by `tools/reference/310-tessclass-reference.sh` from the real library
sources of the `DISABLED_LEGACY_ENGINE` build (the files of `cmake/SourceLists.cmake` minus `TESSERACT_SRC_LEGACY`,
generic arch files). It runs the real `TessBaseAPI` (`Init` with `OEM_LSTM_ONLY` and `dotproduct=generic`, PSM 13,
`SetImage`, `Recognize`) on the line images of the recognize reference and writes the parameters after `Init`
(once per model) and every `WERD_RES` of the page to `tessclass-expected.txt`.

`TessClassReferenceTests` runs the managed engine through the same steps (the test class `RawLineApi` is the minimal
`TessBaseAPI` for PSM 13; M2.12 replaces it) and compares everything bit for bit. The stages of `TextordPage` that are
not ported yet (`BaselineDetect`, `make_single_word`) are replaced in the test by the same page layout made from the
stages that exist; nothing that is dumped depends on the baseline. When the stages are ported the real `SegmentPage`
runs (the test prints which one was used).
