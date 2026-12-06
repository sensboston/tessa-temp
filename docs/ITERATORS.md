# Result iterators (M2.11)

Files (namespace `Tesseract.CCMain`, internal, LSTM build only):

| File | Upstream | Content |
|---|---|---|
| `CCMain/PageIterator.cs` | `ccmain/pageiterator.cpp`, `include/tesseract/pageiterator.h` | `PageIterator`: `Begin`, `RestartParagraph`, `RestartRow`, `Next`, `IsAtBeginningOf`, `IsAtFinalElement`, `Cmp`, `BoundingBox` / `BoundingBoxInternal` (scale, rectangle, padding), `Empty`, `BlockType`, `BlockPolygon`, `GetBinaryImage`, `GetImage`, `Baseline`, `RowAttributes`, `Orientation`, `ParagraphInfo`, `SetWordBlamerBundle`, `BeginWord` |
| `CCMain/LtrResultIterator.cs` | `ccmain/ltrresultiterator.cpp`, `include/tesseract/ltrresultiterator.h` | `LTRResultIterator` (text per level, `Confidence`, word and symbol attributes, blamer accessors) and `ChoiceIterator` (alternatives of a symbol for the LSTM choices and the ratings) |
| `CCMain/ResultIterator.cs` | `ccmain/resultiterator.cpp`, `include/tesseract/resultiterator.h`, `ccmain/mutableiterator.h/.cpp` | `ResultIterator` (reading order, `CalculateBlobOrder`, `CalculateTextlineOrder`, `Next`, the text with the bidi marks and separators, the raw LSTM choices) and `MutableIterator` |
| `CCMain/PageIteratorLevel.cs` | `include/tesseract/publictypes.h` | `PageIteratorLevel`, `Orientation`, `WritingDirection`, `TextlineOrder`, `kPointsPerInch` |
| `CCStruct/FontInfo.cs` | `ccstruct/fontinfo.h` | the properties of `FontInfo` that `WordFontAttributes` reads |

Where upstream uses `TessBaseAPI` the iterators take the numbers as constructor parameters, as upstream does
(`PAGE_RES`, `Tesseract`, `scale`, `scaled_yres`, `rect_left`, `rect_top`, `rect_width`, `rect_height`). The non-virtual
calls of upstream (`PageIterator::Next`, `PageIterator::IsAtBeginningOf`, `PageIterator::RestartRow`,
`LTRResultIterator::Begin`) are `PageIteratorNext`, `PageIteratorIsAtBeginningOf`, `PageIteratorRestartRow` and
`PageIteratorBegin`; the C++ copies that slice a `ResultIterator` to its base class are copy constructors of the base class.

## Not ported

- `GetParamsTrainingBundle` (only without `DISABLED_LEGACY_ENGINE`).
- `FontInfo`: the spacing vector, serialization and the font table. The LSTM build makes a `FontInfo` only in
  `font_style_pass` (`lstm_font_attributes`, see `FONTSTYLE.md`); without that parameter `WordFontAttributes` takes the
  "no font" branch.
- The destructors and the `delete` calls.

## Tests

`tests/native/iterators/harness.cpp` is built by `tools/reference/330-iterators-reference.sh` from the real library
sources of the `DISABLED_LEGACY_ENGINE` build (the object files of the tessclass reference are reused). It runs the real
`TessBaseAPI` (`Init` with `OEM_LSTM_ONLY` and `dotproduct=generic`, PSM 13, `SetImage`, `Recognize`) on the line images of
the tessclass reference (including the `eng+deu`, `deu+eng` and `ara+eng` cases and the edge cases) and walks the real
iterators: see the header of the harness for the rows and what is dumped at every position.

`IteratorsReferenceTests` runs the managed iterators through the same steps (`IteratorsTestApi` is the minimal
`TessBaseAPI` for PSM 13, a copy of the driver of `TessClassReferenceTests` with `GetIterator`; M2.12 replaces it) and
compares every dumped line as text. The page layout of PSM 13 comes from the stages that are ported and the numbers of the
native row (`BaselineDetect` and `make_single_word` are not ported, see `TESSCLASS.md`).

Known differences, all in the fields that depend on the bounding boxes of the words of the layout: for the Devanagari
model (`hin`) upstream splits the shiro rekha off the image and the blobs are made again from the original
(`ShiroRekhaSplitter`, M3.14), so the boxes of rows, words and symbols (`bb`, `bp`, `bi`, `bl`, `img`) of some of these
runs differ from the native ones. The test counts these differences per field and prints some of them; every other field
of these runs is compared. The paragraph detection (`DetectParagraphs`, M4) is not ported: the rows of the managed page
have no `PARA`, the native rows have one without a model; the paragraph information is the default in both.

`ResultIteratorTests` ports the PSM 13 relevant parts of `unittest/resultiterator_test.cc`.
