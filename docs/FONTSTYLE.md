# Font style estimation and output.cpp (M5.4)

| File | Upstream | Content |
|---|---|---|
| `CCMain/FontStyle.cs` | `ccmain/fontstyle.cpp`, `ccmain/fontstyle.h` | `TextShape`, `MeasureTextShape`, `WordStrokes`, `SetWordWeights`, `FindUnderlinedWords`, `NamelessFont`, `MarkUnderlinedWords`, `Tesseract.font_style_pass` |
| `CCMain/Output.cs` | `ccmain/output.cpp`, `ccmain/output.h` | `determine_newline_type`, `get_rep_char`, `count_alphas`, `count_alphanums`, `acceptable_number_string` |
| `CCStruct/FontInfo.cs` | `ccstruct/fontinfo.h` | `operator==` added (fonts without a name are equal only to themselves) |

`font_style_pass` runs at the end of `recog_all_words` when `lstm_font_attributes` is true: the words that LSTM recognized
have no font, so it sets `WERD_RES::fontinfo` to a nameless `FontInfo` (id -1) with the estimated bold and italic and
`WERD_RES::underlined`. `LTRResultIterator::WordFontAttributes` and the hOCR, ALTO and PAGE renderers then report them.

## Not ported

- The messages of `tessedit_debug_fonts` in `fontstyle.cpp` (log output only).
- `pix_removed_lines_` is declared and cleared, but only `SetupPageSegAndDetectOrientation` sets it, and that part of the
  layout analysis (column modes, M4) is not ported. The modes that run today never set it upstream either.
- `output_pass` and `write_results` (output.cpp): their only caller is inside `#ifndef DISABLED_LEGACY_ENGINE` in
  `recog_all_words`, so nothing in output.cpp runs for the LSTM engine. `set_unlv_suspects`: only `GetUNLVText` (not
  ported) calls it, and it needs `safe_dict_word` and `acceptable_word_string`, which are not ported.
- `unittest/fontstyle_test.cc`: the tests that run `PSM_AUTO` use `PSM_SINGLE_BLOCK`, and `FindsStylesInRotatedPage` (it
  needs the vertical lines of the column analysis) is not ported. `unittest/fontattributes_test.cc`: `PSM_SINGLE_BLOCK`.
  Neither uses pango or training code.

## Tests

`tests/native/fontstyle/harness.cpp` is built by `tools/reference/390-fontstyle-reference.sh` from the real library sources
(the object files of the baseapi reference are reused). It writes `fontstyle-expected.txt`: generated input for
`MeasureTextShape`, `SetWordWeights`, `FindUnderlinedWords`, `NamelessFont` and `determine_newline_type`, strings for
`acceptable_number_string`, and runs of the real `TessBaseAPI` with `lstm_font_attributes` on the line images of the tessclass
reference (PSM 7, 13 and 6, a page of three lines with a bold, a sheared and an underlined line, also inverted) and on
`phototest.tif` as the API tests change it. `FontStyleReferenceTests` makes the same input and compares every row as text.

`FontStyleTests` (the parts of `fontstyle_test.cc` without the API), `FontStyleApiTests` (`FontStyleApiTest` and
`FontAttributesTest` with `PSM_SINGLE_BLOCK`) and `OutputTests` need no reference; the API tests need the corpus models.
