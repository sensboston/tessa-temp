# Native LSTM coverage map

This is a thin corpus: it has no table, Cyrillic, Chinese, or vertical-text pages. "Not executed on the corpus" is a candidate for exclusion, not proof of dead code. The lead decides for each file.

Tesseract 5.5.5, pinned oracle patch, LSTM only, GCC coverage. See `oracle/versions.env` and `tests/corpus.md`. This is evidence for the compiled Linux x64 build, not all CPUs or inputs. All engine code, including `arch/dotproduct.cpp`, is built with `--coverage -O0`.

## Runs and limitations

```
attempted: 495
successful: 495
failed or timed out: 0
skipped due to time budget: 0
elapsed seconds: 620
```

The matrix is pages and blocks x fast/best x eng plus deu for Latin, ara for Arabic, hin for Devanagari x PSM 3, 4, 6, 7, 8, 10, 11, 13. PSM 1 and 12, threshold methods, font attributes, and whitelist/blacklist use one English page. Each matrix run requests txt, tsv, hocr, alto, page, pdf and one box renderer. The box renderers both write .box, so they alternate in the matrix and each is also exercised separately on one English page. There are no Cyrillic or Chinese images, so rus and chi_sim models are not exercised. Timeout is 120 seconds per process and 9000 seconds overall. Killed processes do not flush coverage counters. See `runs.tsv` in the artifact for every attempt and budget skip.

Failed or timed-out runs: 0; budget-skipped runs: 0. No individual run failed.

## Directory summary

| Directory | Functions total | Hit | Unhit | Lines total | Hit | Unhit |
|---|---:|---:|---:|---:|---:|---:|
| include/tesseract | 35 | 22 | 13 | 90 | 50 | 40 |
| src/api | 318 | 117 | 201 | 3365 | 1833 | 1532 |
| src/arch | 45 | 24 | 21 | 667 | 299 | 368 |
| src/ccmain | 325 | 224 | 101 | 5019 | 3158 | 1861 |
| src/ccstruct | 1188 | 695 | 493 | 9414 | 4892 | 4522 |
| src/ccutil | 1166 | 888 | 278 | 8702 | 5198 | 3504 |
| src/classify | 4 | 3 | 1 | 9 | 9 | 0 |
| src/cutil | 12 | 0 | 12 | 65 | 0 | 65 |
| src/dict | 145 | 59 | 86 | 1834 | 513 | 1321 |
| src/lstm | 453 | 235 | 218 | 4289 | 1749 | 2540 |
| src/textord | 1140 | 877 | 263 | 18833 | 13202 | 5631 |
| src/wordrec | 7 | 5 | 2 | 18 | 16 | 2 |
| **Total** | **4838** | **3149** | **1689** | **52305** | **30919** | **21386** |

Function counts use GCC mangled names and source ranges, merging the same instantiation across objects. Line counts are gcovr executable lines, merged per source file. The suspicious-hit threshold is disabled because matrix kernels can exceed 32-bit hit counts across the corpus; other parse errors are not ignored. GCC function line ownership supplies the partial-function ratio; lines without function attribution do not enter that ratio. Function ranges are GCC source start and end lines, inclusive. Compiler-generated and template functions may share ranges. Unexecuted branch counts per source line are listed below; these include compiler-generated branches. Full branch data are retained in `gcovr.json`.

### Listed but not instrumented in this build

These files have no gcovr record; they are not counted as zero coverage (for example non-x64 kernels and unused headers).

`include/tesseract/capi.h`, `include/tesseract/export.h`, `include/tesseract/ltrresultiterator.h`, `include/tesseract/pageiterator.h`, `src/api/pdf_ttf.h`, `src/arch/dotproduct.h`, `src/arch/dotproductneon.cpp`, `src/arch/functionsneon.cpp`, `src/arch/intsimdmatrixneon.cpp`, `src/arch/simddetect.h`, `src/ccmain/control.h`, `src/ccmain/docqual.h`, `src/ccmain/equationdetect.h`, `src/ccmain/fixspace.h`, `src/ccmain/fontstyle.h`, `src/ccmain/output.h`, `src/ccmain/paragraphs.h`, `src/ccmain/paramsd.cpp`, `src/ccmain/paramsd.h`, `src/ccmain/pgedit.h`, `src/ccmain/reject.h`, `src/ccmain/tessvars.cpp`, `src/ccmain/tessvars.h`, `src/ccmain/werdit.h`, `src/ccstruct/blread.h`, `src/ccstruct/boxread.h`, `src/ccstruct/ccstruct.h`, `src/ccstruct/otsuthr.h`, `src/ccstruct/params_training_featdef.h`, `src/ccutil/ambigs.h`, `src/ccutil/bitvector.h`, `src/ccutil/indexmapbidi.h`, `src/ccutil/lsterr.h`, `src/ccutil/qrsequence.h`, `src/ccutil/scanutils.h`, `src/ccutil/tessdump.h`, `src/ccutil/tesstypes.h`, `src/ccutil/unicharmap.h`, `src/ccutil/unicity_table.h`, `src/ccutil/universalambigs.h`, `src/classify/adaptive.h`, `src/classify/cluster.h`, `src/classify/clusttool.h`, `src/classify/featdefs.h`, `src/classify/float2int.h`, `src/classify/fpoint.h`, `src/classify/intfeaturespace.h`, `src/classify/intfx.h`, `src/classify/intmatcher.h`, `src/classify/intproto.h`, `src/classify/kdtree.h`, `src/classify/mfdefs.h`, `src/classify/mfoutline.h`, `src/classify/mfx.h`, `src/classify/normfeat.h`, `src/classify/normmatch.h`, `src/classify/ocrfeatures.h`, `src/classify/outfeat.h`, `src/classify/picofeat.h`, `src/classify/protos.h`, `src/classify/shapeclassifier.h`, `src/classify/shapetable.h`, `src/classify/tessclassifier.h`, `src/classify/trainingsample.h`, `src/cutil/bitvec.h`, `src/dict/matchdefs.h`, `src/dict/stopper.h`, `src/lstm/functions.cpp`, `src/textord/alignedblob.h`, `src/textord/blkocc.h`, `src/textord/blobgrid.h`, `src/textord/ccnontextdetect.h`, `src/textord/cjkpitch.h`, `src/textord/colfind.h`, `src/textord/drawtord.cpp`, `src/textord/drawtord.h`, `src/textord/edgblob.h`, `src/textord/edgloop.h`, `src/textord/equationdetectbase.h`, `src/textord/imagefind.h`, `src/textord/linefind.h`, `src/textord/oldbasel.h`, `src/textord/scanedg.h`, `src/textord/textlineprojection.h`, `src/textord/topitch.h`, `src/textord/tordmain.h`, `src/textord/tovars.cpp`, `src/textord/tovars.h`, `src/textord/underlin.h`, `src/textord/wordseg.h`, `src/wordrec/associate.h`, `src/wordrec/chop.h`, `src/wordrec/drawfx.h`, `src/wordrec/findseam.h`, `src/wordrec/language_model.h`, `src/wordrec/lm_consistency.h`, `src/wordrec/lm_pain_points.h`, `src/wordrec/lm_state.h`, `src/wordrec/outlines.h`, `src/wordrec/params_model.h`, `src/wordrec/plotedges.h`, `src/wordrec/render.h`

## Top 20 unexecuted functions by source span

| File | Lines | Span | Function |
|---|---:|---:|---|
| `src/ccutil/scanutils.cpp` | 200-514 | 315 | `tvfscanf(_IO_FILE*, char const*, __va_list_tag*)` |
| `src/lstm/lstm.cpp` | 528-757 | 230 | `tesseract::LSTM::Backward(bool, tesseract::NetworkIO const&, tesseract::NetworkScratch*, tesseract::NetworkIO*)` |
| `src/api/baseapi.cpp` | 2605-2825 | 221 | `tesseract::TessBaseAPI::RecognizeMultiColumn(tesseract::ETEXT_DESC*)` |
| `src/api/baseapi.cpp` | 2277-2486 | 210 | `tesseract::(anonymous namespace)::DetectColumnGutters(Pix*)` |
| `src/textord/pitsync1.cpp` | 138-345 | 208 | `tesseract::check_pitch_sync(tesseract::BLOBNBOX_IT*, short, short, short, tesseract::STATS*, tesseract::FPSEGPT_LIST*)` |
| `src/textord/wordseg.cpp` | 167-311 | 145 | `tesseract::row_words(tesseract::TO_BLOCK*, tesseract::TO_ROW*, int, bool)` |
| `src/textord/wordseg.cpp` | 319-462 | 144 | `tesseract::row_words2(tesseract::TO_BLOCK*, tesseract::TO_ROW*, int, bool)` |
| `src/textord/tablerecog.cpp` | 908-1045 | 138 | `tesseract::TableRecognizer::RecognizeWhitespacedTable(tesseract::TBOX const&, tesseract::StructuredTable*)` |
| `src/textord/cjkpitch.cpp` | 736-864 | 129 | `tesseract::FPRow::Pass2Analyze()` |
| `src/ccutil/unicharcompress.cpp` | 109-226 | 118 | `tesseract::UnicharCompress::ComputeEncoding(tesseract::UNICHARSET const&, int, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >*)` |
| `src/textord/topitch.cpp` | 1517-1634 | 118 | `tesseract::print_pitch_sd(tesseract::TO_ROW*, tesseract::STATS*, int, int, float, float)` |
| `src/ccmain/output.cpp` | 99-203 | 105 | `tesseract::Tesseract::write_results(tesseract::PAGE_RES_IT&, char, bool)` |
| `src/lstm/recodebeam.cpp` | 418-522 | 105 | `tesseract::RecodeBeamSearch::extractSymbolChoices(tesseract::UNICHARSET const*)` |
| `src/dict/trie.cpp` | 175-278 | 104 | `tesseract::Trie::add_word_to_dawg(tesseract::WERD_CHOICE const&, std::vector<bool, std::allocator<bool> > const*)` |
| `src/textord/oldbasel.cpp` | 218-317 | 100 | `tesseract::Textord::correlate_with_stats(tesseract::TO_ROW**, int, tesseract::TO_BLOCK*)` |
| `src/ccmain/output.cpp` | 275-371 | 97 | `tesseract::Tesseract::set_unlv_suspects(tesseract::WERD_RES*)` |
| `src/textord/oldbasel.cpp` | 1548-1644 | 97 | `tesseract::pick_x_height(tesseract::TO_ROW*, int*, int*, int*, tesseract::STATS*, int)` |
| `src/api/baseapi.cpp` | 1604-1698 | 95 | `tesseract::TessBaseAPI::GetUNLVText()` |
| `src/textord/strokewidth.cpp` | 591-684 | 94 | `tesseract::StrokeWidth::FixBrokenCJK(tesseract::TO_BLOCK*)` |
| `src/textord/makerow.cpp` | 413-505 | 93 | `tesseract::dot_of_i(tesseract::BLOBNBOX*, tesseract::BLOBNBOX*, tesseract::TO_ROW*)` |

## Partially executed functions (less than 50% of attributed lines)

| File | Lines | Hit / attributed | Function |
|---|---:|---:|---|
| `src/api/baseapi.cpp` | 1253-1314 | 13/38 | `tesseract::TessBaseAPI::ProcessPage(Pix*, int, char const*, char const*, int, tesseract::TessResultRenderer*)` |
| `src/api/pagerenderer.cpp` | 632-651 | 3/13 | `tesseract::AddTextStyleToPAGE(tesseract::FontStyle const&, char const*, std::__cxx11::basic_stringstream<char, std::char_traits<char>, std::allocator<char> >&)` |
| `src/api/pdfrenderer.cpp` | 316-330 | 5/11 | `tesseract::CodepointToUtf16be(int, char*)` |
| `src/arch/simddetect.cpp` | 447-528 | 6/29 | `tesseract::SIMDDetect::Update()` |
| `src/ccmain/fontstyle.cpp` | 687-695 | 3/7 | `tesseract::MeasureTurnedText(tesseract::Image, int, tesseract::TextShape*)` |
| `src/ccmain/ltrresultiterator.cpp` | 44-94 | 14/39 | `tesseract::LTRResultIterator::GetUTF8Text(tesseract::PageIteratorLevel) const` |
| `src/ccmain/resultiterator.cpp` | 288-368 | 20/50 | `tesseract::ResultIterator::CalculateTextlineOrder(bool, std::vector<tesseract::StrongScriptDirection, std::allocator<tesseract::StrongScriptDirection> > const&, std::vector<int, std::allocator<int> >*)` |
| `src/ccmain/resultiterator.cpp` | 739-786 | 17/36 | `tesseract::ResultIterator::IterateAndAppendUTF8TextlineText(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >*)` |
| `src/ccmain/tesseractclass.h` | 303-313 | 3/7 | `tesseract::Tesseract::AnyLSTMLang() const` |
| `src/ccmain/thresholder.cpp` | 190-293 | 9/49 | `tesseract::ImageThresholder::Threshold(tesseract::TessBaseAPI*, tesseract::ThresholdMethod)` |
| `src/ccmain/thresholder.cpp` | 365-376 | 3/7 | `tesseract::ImageThresholder::GetPixRect()` |
| `src/ccstruct/blread.cpp` | 36-73 | 5/17 | `tesseract::read_unlv_file(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >&, int, int, tesseract::BLOCK_LIST*)` |
| `src/ccstruct/detlinefit.cpp` | 133-164 | 11/24 | `tesseract::DetLineFit::ConstrainedFit(tesseract::FCOORD const&, double, double, bool, tesseract::ICOORD*)` |
| `src/ccstruct/normalis.cpp` | 369-393 | 10/21 | `tesseract::DENORM::LocalDenormTransform(tesseract::FCOORD const&, tesseract::FCOORD*) const` |
| `src/ccstruct/pageres.cpp` | 632-722 | 15/56 | `tesseract::WERD_RES::LogNewCookedChoice(int, bool, tesseract::WERD_CHOICE*)` |
| `src/ccutil/clst.h` | 360-389 | 10/22 | `tesseract::ConsList<tesseract::BLOBNBOX>::Iterator::add_list_after(tesseract::ConsList<tesseract::BLOBNBOX>*)` |
| `src/ccutil/clst.h` | 360-389 | 10/22 | `tesseract::ConsList<tesseract::ColPartition>::Iterator::add_list_after(tesseract::ConsList<tesseract::ColPartition>*)` |
| `src/ccutil/clst.h` | 933-966 | 8/23 | `tesseract::ConsList<tesseract::ColSegment>::add_sorted(int (*)(tesseract::ColSegment const*, tesseract::ColSegment const*), bool, tesseract::ColSegment*)` |
| `src/ccutil/elst.h` | 257-295 | 7/18 | `tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::Iterator::add_after_then_move(tesseract::BLOB_CHOICE*)` |
| `src/ccutil/elst.h` | 257-295 | 7/18 | `tesseract::IntrusiveForwardList<tesseract::TO_BLOCK>::Iterator::add_after_then_move(tesseract::TO_BLOCK*)` |
| `src/ccutil/elst.h` | 302-342 | 8/20 | `tesseract::IntrusiveForwardList<tesseract::BLOCK_RES>::Iterator::add_after_stay_put(tesseract::BLOCK_RES*)` |
| `src/ccutil/elst.h` | 302-342 | 8/20 | `tesseract::IntrusiveForwardList<tesseract::C_BLOB>::Iterator::add_after_stay_put(tesseract::C_BLOB*)` |
| `src/ccutil/elst.h` | 302-342 | 8/20 | `tesseract::IntrusiveForwardList<tesseract::ICOORDELT>::Iterator::add_after_stay_put(tesseract::ICOORDELT*)` |
| `src/ccutil/elst.h` | 302-342 | 8/20 | `tesseract::IntrusiveForwardList<tesseract::ROW_RES>::Iterator::add_after_stay_put(tesseract::ROW_RES*)` |
| `src/ccutil/elst.h` | 302-342 | 8/20 | `tesseract::IntrusiveForwardList<tesseract::TabConstraint>::Iterator::add_after_stay_put(tesseract::TabConstraint*)` |
| `src/ccutil/elst.h` | 302-342 | 8/20 | `tesseract::IntrusiveForwardList<tesseract::WERD_CHOICE>::Iterator::add_after_stay_put(tesseract::WERD_CHOICE*)` |
| `src/ccutil/elst.h` | 302-342 | 8/20 | `tesseract::IntrusiveForwardList<tesseract::WERD_RES>::Iterator::add_after_stay_put(tesseract::WERD_RES*)` |
| `src/ccutil/elst.h` | 390-425 | 8/17 | `tesseract::IntrusiveForwardList<tesseract::BLOCK_RES>::Iterator::add_before_stay_put(tesseract::BLOCK_RES*)` |
| `src/ccutil/elst.h` | 390-425 | 8/17 | `tesseract::IntrusiveForwardList<tesseract::C_BLOB>::Iterator::add_before_stay_put(tesseract::C_BLOB*)` |
| `src/ccutil/elst.h` | 390-425 | 8/17 | `tesseract::IntrusiveForwardList<tesseract::C_OUTLINE_FRAG>::Iterator::add_before_stay_put(tesseract::C_OUTLINE_FRAG*)` |
| `src/ccutil/elst.h` | 390-425 | 8/17 | `tesseract::IntrusiveForwardList<tesseract::ROW_RES>::Iterator::add_before_stay_put(tesseract::ROW_RES*)` |
| `src/ccutil/elst.h` | 433-471 | 10/22 | `tesseract::IntrusiveForwardList<tesseract::ICOORDELT>::Iterator::add_list_after(tesseract::IntrusiveForwardList<tesseract::ICOORDELT>*)` |
| `src/ccutil/elst.h` | 433-471 | 10/22 | `tesseract::IntrusiveForwardList<tesseract::WERD_CHOICE>::Iterator::add_list_after(tesseract::IntrusiveForwardList<tesseract::WERD_CHOICE>*)` |
| `src/ccutil/elst.h` | 433-471 | 3/22 | `tesseract::IntrusiveForwardList<tesseract::WorkingPartSet>::Iterator::add_list_after(tesseract::IntrusiveForwardList<tesseract::WorkingPartSet>*)` |
| `src/ccutil/elst.h` | 779-805 | 4/10 | `tesseract::IntrusiveForwardList<tesseract::TabConstraint>::Iterator::add_to_end(tesseract::TabConstraint*)` |
| `src/ccutil/elst.h` | 779-805 | 4/10 | `tesseract::IntrusiveForwardList<tesseract::WERD_CHOICE>::Iterator::add_to_end(tesseract::WERD_CHOICE*)` |
| `src/ccutil/elst.h` | 966-980 | 3/10 | `tesseract::IntrusiveForwardList<tesseract::C_OUTLINE_FRAG>::internal_clear()` |
| `src/ccutil/elst.h` | 966-980 | 3/10 | `tesseract::IntrusiveForwardList<tesseract::WorkingPartSet>::internal_clear()` |
| `src/ccutil/elst2.h` | 231-273 | 8/22 | `tesseract::IntrusiveList<tesseract::TabVector>::Iterator::add_after_then_move(tesseract::TabVector*)` |
| `src/ccutil/elst2.h` | 280-324 | 9/24 | `tesseract::IntrusiveList<tesseract::TO_ROW>::Iterator::add_after_stay_put(tesseract::TO_ROW*)` |
| `src/ccutil/elst2.h` | 377-417 | 10/21 | `tesseract::IntrusiveList<tesseract::TO_ROW>::Iterator::add_before_stay_put(tesseract::TO_ROW*)` |
| `src/ccutil/elst2.h` | 425-467 | 10/26 | `tesseract::IntrusiveList<tesseract::ColPartition>::Iterator::add_list_after(tesseract::IntrusiveList<tesseract::ColPartition>*)` |
| `src/ccutil/elst2.h` | 425-467 | 10/26 | `tesseract::IntrusiveList<tesseract::TabVector>::Iterator::add_list_after(tesseract::IntrusiveList<tesseract::TabVector>*)` |
| `src/ccutil/elst2.h` | 425-467 | 10/26 | `tesseract::IntrusiveList<tesseract::WERD>::Iterator::add_list_after(tesseract::IntrusiveList<tesseract::WERD>*)` |
| `src/ccutil/tessdump.cpp` | 511-549 | 4/28 | `tesseract::DumpModelData(tesseract::TessdataManager const&, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&, tesseract::UNICHARSET const&, tesseract::UnicharCompress const&, char const*, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >*)` |
| `src/dict/dawg.cpp` | 354-475 | 35/80 | `tesseract::SquishedDawg::read_squished_dawg(tesseract::TFile*)` |
| `src/dict/dict.cpp` | 292-354 | 18/38 | `tesseract::Dict::LoadLSTM(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&, tesseract::TessdataManager*)` |
| `src/dict/dict.cpp` | 611-623 | 4/9 | `tesseract::Dict::init_active_dawgs(tesseract::DawgPositionVector*, bool) const` |
| `src/lstm/lstmrecognizer.cpp` | 279-323 | 11/31 | `tesseract::LSTMRecognizer::RecognizeLine(tesseract::ImageData const&, float, bool, double, tesseract::TBOX const&, tesseract::PointerVector<tesseract::WERD_RES>*, int, int)` |
| `src/lstm/networkio.cpp` | 86-120 | 11/25 | `tesseract::NetworkIO::ZeroInvalidElements()` |
| `src/textord/bbgrid.h` | 436-450 | 4/11 | `int tesseract::SortByBoxBottom<tesseract::BLOBNBOX>(tesseract::BLOBNBOX const*, tesseract::BLOBNBOX const*)` |
| `src/textord/colfind.cpp` | 864-917 | 14/31 | `tesseract::ColumnFinder::ExtendRangePastSmallGaps(int**, int const*, bool const*, int, int, int, int*)` |
| `src/textord/colfind.cpp` | 1310-1347 | 7/29 | `tesseract::ColumnFinder::GridInsertVLinePartitions()` |
| `src/textord/colfind.cpp` | 1546-1672 | 9/88 | `tesseract::ColumnFinder::AddSmallWordBlocks(tesseract::TO_BLOCK*, tesseract::BLOCK_LIST*, tesseract::TO_BLOCK_LIST*)` |
| `src/textord/colpartition.cpp` | 364-389 | 8/18 | `tesseract::ColPartition::IsLegal()` |
| `src/textord/colpartition.cpp` | 1138-1239 | 29/75 | `tesseract::ColPartition::MarkAsLeaderIfMonospaced()` |
| `src/textord/devanagari_processing.cpp` | 172-210 | 3/21 | `tesseract::ShiroRekhaSplitter::GetXheightForCC(Box*)` |
| `src/textord/devanagari_processing.cpp` | 342-381 | 9/27 | `tesseract::ShiroRekhaSplitter::RefreshSegmentationWithNewBlobs(tesseract::C_BLOB_LIST*)` |
| `src/textord/imagefind.cpp` | 1184-1203 | 3/12 | `tesseract::DeleteSmallImages(tesseract::ColPartitionGrid*)` |
| `src/textord/linefind.cpp` | 595-618 | 3/19 | `tesseract::FindAndRemoveVLines(tesseract::Image, int*, int*, tesseract::Image*, tesseract::Image, tesseract::Image, tesseract::TabVector_LIST*)` |
| `src/textord/makerow.cpp` | 158-180 | 6/13 | `tesseract::MakeRowFromSubBlobs(tesseract::TO_BLOCK*, tesseract::C_BLOB*, tesseract::TO_ROW_IT*)` |
| `src/textord/makerow.cpp` | 2574-2610 | 13/28 | `tesseract::mark_repeated_chars(tesseract::TO_ROW*)` |
| `src/textord/oldbasel.cpp` | 159-209 | 9/27 | `tesseract::Textord::correlate_neighbours(tesseract::TO_BLOCK*, tesseract::TO_ROW**, int)` |
| `src/textord/oldbasel.cpp` | 482-609 | 16/69 | `tesseract::make_first_baseline(tesseract::TBOX*, int, int*, int*, tesseract::QSPLINE*, tesseract::QSPLINE*, float)` |
| `src/textord/pithsync.cpp` | 291-471 | 20/103 | `tesseract::check_pitch_sync2(tesseract::BLOBNBOX_IT*, short, short, short, tesseract::STATS*, int, int, float, short&, tesseract::FPSEGPT_LIST*, short, short)` |
| `src/textord/scanedg.cpp` | 113-157 | 7/26 | `tesseract::make_margins(tesseract::PDBLK*, tesseract::BLOCK_LINE_IT*, unsigned char*, unsigned char, short, short, short)` |
| `src/textord/strokewidth.cpp` | 1344-1391 | 12/32 | `tesseract::StrokeWidth::DetectAndRemoveNoise(int, tesseract::TBOX const&, tesseract::TO_BLOCK*, tesseract::ColPartitionGrid*, tesseract::BLOBNBOX_LIST*)` |
| `src/textord/strokewidth.cpp` | 1545-1564 | 6/13 | `tesseract::StrokeWidth::SaveLetterOfSmallWord(tesseract::BlobGrid*, tesseract::BLOBNBOX const*, tesseract::TO_BLOCK*)` |
| `src/textord/tabfind.cpp` | 1212-1256 | 8/31 | `tesseract::TabFind::AddPartnerVector(tesseract::BLOBNBOX*, tesseract::BLOBNBOX*, tesseract::TabVector*, tesseract::TabVector*)` |
| `src/textord/tabvector.cpp` | 974-1005 | 5/21 | `tesseract::TabVector::Delete(tesseract::TabVector*)` |
| `src/textord/topitch.cpp` | 363-485 | 8/55 | `tesseract::try_doc_fixed(tesseract::TO_BLOCK_LIST*, float)` |
| `src/textord/topitch.cpp` | 906-972 | 21/45 | `tesseract::fixed_pitch_row(tesseract::TO_ROW*, tesseract::BLOCK*, int)` |
| `src/textord/topitch.cpp` | 1264-1418 | 14/83 | `tesseract::compute_pitch_sd(tesseract::TO_ROW*, tesseract::STATS*, int, int, float, float, float&, short&, tesseract::ICOORDELT_LIST*, bool, short, short)` |
| `src/textord/topitch.cpp` | 1642-1702 | 17/40 | `tesseract::find_repeated_chars(tesseract::TO_BLOCK*)` |
| `src/textord/tordmain.cpp` | 856-926 | 5/47 | `tesseract::Textord::TransferDiacriticsToWords(tesseract::BLOBNBOX_LIST*, tesseract::FCOORD const&, tesseract::BBGrid<tesseract::WordWithBox, tesseract::WordWithBox_CLIST, tesseract::ConsList<tesseract::WordWithBox>::Iterator>*)` |

## Files and unexecuted functions

### `include/tesseract/baseapi.h`

Lines: 0/12 (0.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 207-209 | `tesseract::TessBaseAPI::Init(char const*, char const*, tesseract::OcrEngineMode)` |
| 210-213 | `tesseract::TessBaseAPI::Init(char const*, char const*)` |
| 374-376 | `tesseract::TessBaseAPI::GetTextlines(Pixa**, int**)` |
| 421-425 | `tesseract::TessBaseAPI::GetComponentImages(tesseract::PageIteratorLevel, bool, Pixa**, int**)` |
| 733-735 | `tesseract::TessBaseAPI::oem() const` |

### `include/tesseract/ocrclass.h`

Lines: 0/19 (0.0%).

Unexecuted branches (line: unhit/total): 123: 2/2, 129: 2/2, 131: 2/2, 138: 2/2, 142: 2/2, 148: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 122-125 | `tesseract::ETEXT_DESC::ETEXT_DESC()` |
| 128-133 | `tesseract::ETEXT_DESC::set_deadline_msecs(int)` |
| 136-143 | `tesseract::ETEXT_DESC::deadline_exceeded() const` |
| 146-153 | `tesseract::ETEXT_DESC::default_progress_func(tesseract::ETEXT_DESC*, int, int, int, int)` |

### `include/tesseract/osdetect.h`

Lines: 8/8 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `include/tesseract/publictypes.h`

Lines: 27/27 (100.0%).

Unexecuted branches (line: unhit/total): 72: 1/4, 76: 1/6, 82: 1/4, 83: 1/6, 88: 2/4, 187: 2/4, 190: 1/4, 193: 1/4, 196: 1/4, 199: 1/4, 202: 1/4, 206: 2/4

Unexecuted functions:

None.

### `include/tesseract/renderer.h`

Lines: 7/11 (63.6%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 57-59 | `tesseract::TessResultRenderer::next()` |
| 84-86 | `tesseract::TessResultRenderer::file_extension() const` |

### `include/tesseract/resultiterator.h`

Lines: 1/1 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `include/tesseract/unichar.h`

Lines: 7/12 (58.3%).

Unexecuted branches (line: unhit/total): 77: 4/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 75-78 | `tesseract::UNICHAR::utf8_len() const` |
| 81-83 | `tesseract::UNICHAR::utf8() const` |

### `src/api/altorenderer.cpp`

Lines: 135/150 (90.0%).

Unexecuted branches (line: unhit/total): 37: 1/2, 44: 3/6, 45: 3/6, 46: 3/6, 47: 3/6, 50: 1/2, 54: 2/4, 55: 2/4, 57: 1/2, 62: 1/2, 66: 1/2, 67: 3/6, 69: 10/10, 72: 1/2, 88: 1/2, 89: 1/2, 99: 1/2, 100: 1/2, 101: 2/4, 103: 1/2, 111: 2/4, 112: 1/2, 122: 1/2, 123: 1/2, 127: 1/2, 152: 1/2, 155: 1/2, 156: 2/2, 158: 1/2, 159: 2/2, 161: 1/2, 162: 2/2, 164: 1/2, 165: 2/2, 167: 1/2, 186: 2/4, 187: 6/8, 193: 1/2, 194: 2/2, 197: 1/2, 199: 2/4, 200: 3/6, 201: 2/4, 202: 3/6, 204: 4/8, 205: 5/10, 207: 1/2, 208: 1/4, 209: 2/4, 210: 2/2, 215: 1/2, 217: 1/4, 223: 4/8, 224: 1/2, 225: 1/2, 226: 1/2, 232: 4/8, 233: 1/2, 234: 1/2, 235: 1/2, 238: 2/2, 239: 2/2, 244: 1/4, 245: 4/8, 246: 1/2, 247: 1/2, 250: 1/4, 251: 4/8, 252: 1/2, 253: 1/2, 256: 1/4, 257: 4/8, 258: 1/2, 259: 1/2, 262: 4/8, 263: 1/2, 264: 1/2, 265: 1/2, 267: 1/2, 268: 1/2, 269: 1/2, 271: 1/2, 274: 1/2, 275: 3/6, 276: 2/4, 278: 1/2, 279: 2/10, 281: 1/2, 282: 1/2, 283: 6/6, 285: 1/2, 290: 1/2, 295: 1/2, 297: 5/10, 298: 2/4, 302: 1/2, 307: 1/2, 313: 2/4, 315: 2/4

Unexecuted functions:

None.

### `src/api/baseapi.cpp`

Lines: 425/1320 (32.2%).

Unexecuted branches (line: unhit/total): 160: 8/8, 161: 4/4, 162: 6/6, 163: 8/8, 207: 1/2, 212: 1/2, 216: 1/2, 217: 4/4, 224: 2/2, 225: 4/4, 233: 1/2, 243: 1/2, 253: 1/2, 259: 2/2, 319: 1/2, 322: 1/2, 325: 2/4, 331: 4/6, 332: 4/4, 333: 10/10, 334: 2/2, 338: 1/2, 340: 4/6, 341: 1/2, 344: 1/2, 345: 1/2, 346: 2/2, 348: 3/6, 353: 1/2, 357: 4/6, 358: 2/2, 361: 1/2, 392: 2/2, 395: 2/2, 406: 2/2, 417: 2/2, 418: 4/4, 445: 1/2, 446: 4/4, 453: 1/2, 474: 6/6, 480: 2/2, 511: 2/2, 513: 4/4, 518: 2/2, 534: 1/2, 535: 2/6, 537: 2/2, 538: 2/2, 539: 2/2, 540: 2/2, 542: 1/2, 543: 2/4, 554: 2/2, 566: 4/4, 569: 10/10, 572: 2/2, 639: 2/2, 640: 2/2, 641: 2/2, 643: 2/2, 651: 2/2, 654: 6/6, 655: 6/6, 658: 4/4, 663: 6/6, 664: 6/6, 667: 4/4, 670: 2/2, 671: 2/2, 672: 2/2, 674: 2/2, 675: 4/4, 677: 2/2, 678: 4/4, 684: 2/2, 687: 2/2, 688: 2/2, 690: 2/2, 692: 10/10, 693: 2/2, 694: 2/2, 695: 2/2, 697: 2/2, 698: 4/4, 700: 2/2, 702: 2/2, 703: 2/2, 705: 2/2, 707: 4/4, 711: 2/2, 713: 4/4, 720: 4/4, 725: 2/2, 751: 2/2, 752: 2/2, 755: 2/2, 756: 4/4, 760: 4/4, 770: 1/2, 775: 3/6, 796: 2/2, 798: 3/4, 799: 2/2, 809: 1/2, 811: 2/2, 812: 2/2, 815: 1/2, 818: 1/2, 821: 3/4, 834: 2/2, 835: 1/2, 838: 1/2, 842: 1/2, 843: 2/2, 857: 1/2, 863: 2/2, 881: 1/2, 882: 1/2, 883: 2/2, 885: 2/4, 886: 1/2, 887: 1/2, 898: 1/2, 906: 1/2, 917: 1/2, 930: 4/4, 937: 2/2, 939: 2/2, 940: 2/2, 941: 2/2, 944: 2/2, 947: 2/2, 949: 2/2, 951: 2/2, 954: 2/2, 957: 2/2, 958: 2/2, 959: 4/4, 966: 8/8, 972: 2/2, 973: 4/4, 977: 2/2, 983: 2/2, 984: 2/2, 985: 2/2, 988: 2/2, 989: 2/2, 990: 2/2, 991: 2/2, 994: 2/2, 1001: 8/8, 1017: 1/2, 1019: 6/6, 1021: 3/4, 1022: 1/2, 1024: 1/2, 1027: 2/4, 1029: 2/2, 1032: 1/2, 1033: 1/2, 1034: 1/2, 1035: 1/2, 1038: 1/2, 1041: 1/2, 1046: 4/4, 1047: 2/2, 1050: 2/3, 1092: 2/4, 1100: 1/2, 1101: 2/2, 1110: 1/2, 1111: 2/2, 1113: 1/2, 1183: 2/2, 1188: 2/4, 1189: 1/2, 1191: 2/2, 1199: 4/6, 1202: 2/4, 1204: 2/2, 1205: 2/2, 1207: 2/2, 1208: 2/2, 1209: 2/2, 1211: 2/2, 1216: 2/4, 1217: 1/6, 1219: 1/4, 1226: 4/6, 1227: 1/2, 1233: 4/8, 1234: 2/2, 1239: 1/4, 1241: 1/2, 1244: 1/2, 1247: 5/10, 1260: 1/2, 1262: 4/4, 1265: 1/2, 1267: 1/2, 1269: 2/2, 1272: 2/2, 1275: 2/2, 1281: 1/2, 1282: 2/2, 1283: 2/2, 1284: 2/2, 1285: 2/2, 1287: 2/2, 1288: 2/2, 1289: 2/2, 1292: 5/6, 1295: 2/2, 1309: 2/4, 1321: 2/4, 1326: 3/4, 1338: 2/4, 1341: 2/4, 1355: 2/4, 1360: 3/4, 1365: 7/10, 1368: 1/2, 1369: 1/2, 1371: 1/4, 1374: 1/2, 1375: 1/3, 1384: 2/2, 1385: 2/2, 1390: 1/2, 1391: 1/2, 1392: 1/4, 1393: 1/2, 1398: 1/2, 1399: 2/4, 1400: 2/4, 1401: 2/4, 1402: 2/4, 1411: 2/4, 1412: 6/8, 1428: 2/4, 1429: 2/4, 1430: 2/4, 1431: 2/4, 1432: 2/4, 1433: 2/4, 1434: 2/4, 1435: 2/4, 1436: 2/4, 1437: 1/2, 1439: 1/2, 1440: 1/4, 1441: 2/4, 1442: 2/2, 1447: 1/4, 1452: 2/4, 1453: 2/4, 1454: 2/4, 1455: 2/4, 1456: 2/4, 1457: 1/2, 1458: 1/2, 1460: 1/4, 1464: 2/4, 1465: 2/4, 1466: 2/4, 1467: 2/4, 1468: 2/4, 1469: 1/2, 1470: 1/2, 1472: 1/4, 1475: 2/4, 1476: 2/4, 1477: 2/4, 1478: 2/4, 1479: 2/4, 1480: 1/2, 1481: 1/2, 1486: 1/2, 1488: 2/4, 1489: 2/4, 1490: 2/4, 1491: 2/4, 1492: 2/4, 1493: 2/4, 1494: 2/4, 1495: 2/4, 1496: 2/4, 1497: 4/8, 1498: 1/2, 1514: 2/4, 1515: 1/2, 1516: 2/10, 1517: 1/2, 1523: 1/2, 1556: 10/10, 1560: 2/2, 1562: 2/2, 1565: 2/2, 1568: 4/4, 1569: 2/2, 1572: 2/2, 1573: 2/2, 1581: 2/2, 1584: 2/2, 1585: 4/4, 1586: 2/2, 1605: 10/10, 1612: 2/2, 1613: 2/2, 1614: 2/2, 1616: 6/6, 1619: 2/2, 1620: 4/4, 1621: 2/2, 1622: 4/4, 1623: 8/8, 1624: 12/12, 1625: 4/4, 1630: 2/2, 1641: 2/2, 1642: 2/2, 1643: 2/2, 1648: 8/8, 1654: 4/4, 1655: 2/2, 1660: 2/2, 1661: 4/4, 1665: 6/6, 1668: 2/2, 1669: 2/2, 1670: 2/2, 1671: 2/2, 1676: 2/2, 1687: 8/8, 1779: 2/2, 1784: 2/2, 1787: 2/2, 1790: 2/2, 1796: 10/10, 1800: 2/2, 1801: 4/4, 1802: 2/2, 1805: 4/4, 1807: 4/4, 1812: 2/2, 1815: 2/2, 1818: 2/2, 1904: 1/2, 1908: 1/2, 1921: 1/2, 1923: 1/2, 1925: 1/2, 1927: 1/2, 1928: 2/2, 1929: 2/2, 1931: 2/2, 1943: 1/2, 1975: 2/2, 1976: 2/2, 1980: 2/2, 1982: 2/2, 1991: 4/4, 2010: 2/2, 2024: 2/2, 2028: 2/2, 2036: 1/2, 2040: 1/2, 2041: 3/4, 2054: 3/4, 2055: 1/2, 2056: 2/2, 2058: 1/2, 2060: 2/4, 2061: 2/2, 2066: 1/2, 2068: 5/6, 2069: 2/2, 2075: 1/2, 2077: 2/4, 2078: 2/2, 2080: 2/2, 2090: 2/4, 2096: 2/4, 2097: 2/4, 2099: 1/2, 2100: 1/2, 2103: 1/2, 2105: 1/2, 2110: 1/2, 2111: 1/2, 2120: 1/2, 2121: 2/2, 2135: 2/4, 2137: 4/4, 2138: 2/2, 2139: 4/4, 2140: 4/4, 2141: 6/6, 2143: 10/10, 2144: 8/8, 2145: 2/2, 2153: 4/8, 2154: 2/2, 2157: 1/2, 2158: 2/2, 2160: 1/2, 2163: 1/2, 2164: 6/6, 2169: 5/10, 2173: 1/2, 2221: 2/4, 2227: 1/2, 2279: 2/2, 2282: 2/2, 2283: 2/2, 2284: 4/4, 2289: 2/2, 2290: 2/2, 2291: 2/2, 2293: 2/2, 2294: 2/2, 2295: 2/2, 2296: 2/2, 2298: 2/2, 2300: 2/2, 2301: 2/2, 2302: 2/2, 2305: 2/2, 2306: 2/2, 2307: 2/2, 2308: 2/2, 2309: 2/2, 2310: 2/2, 2313: 2/2, 2314: 2/2, 2317: 2/2, 2318: 2/2, 2334: 2/2, 2335: 2/2, 2337: 4/4, 2338: 2/2, 2339: 2/2, 2343: 2/2, 2346: 2/2, 2347: 2/2, 2348: 4/4, 2349: 2/2, 2350: 2/2, 2352: 2/2, 2356: 2/2, 2357: 2/2, 2358: 2/2, 2362: 2/2, 2363: 2/2, 2365: 2/2, 2366: 2/2, 2369: 2/2, 2370: 2/2, 2371: 2/2, 2375: 2/2, 2379: 2/2, 2380: 2/2, 2387: 4/4, 2390: 2/2, 2391: 2/2, 2398: 6/6, 2399: 2/2, 2409: 2/2, 2413: 2/2, 2417: 2/2, 2421: 4/4, 2424: 2/2, 2429: 2/2, 2433: 2/2, 2438: 2/2, 2442: 2/2, 2444: 2/2, 2449: 2/2, 2453: 2/2, 2457: 2/2, 2459: 2/2, 2465: 2/2, 2468: 2/2, 2473: 2/2, 2474: 2/2, 2475: 2/2, 2476: 2/2, 2477: 2/2, 2478: 2/2, 2479: 2/2, 2480: 2/2, 2481: 2/2, 2482: 2/2, 2483: 2/2, 2484: 2/2, 2491: 2/2, 2492: 6/6, 2493: 2/2, 2509: 2/2, 2517: 2/2, 2520: 2/2, 2521: 2/2, 2523: 2/2, 2524: 2/2, 2525: 2/2, 2526: 2/2, 2528: 2/2, 2529: 6/6, 2532: 2/2, 2533: 2/2, 2534: 6/6, 2535: 2/2, 2539: 2/2, 2540: 6/6, 2541: 2/2, 2542: 2/2, 2543: 6/6, 2544: 2/2, 2545: 6/6, 2549: 4/4, 2550: 2/2, 2551: 2/2, 2557: 2/2, 2558: 2/2, 2561: 2/2, 2572: 2/2, 2573: 2/2, 2577: 2/2, 2606: 4/4, 2609: 4/4, 2610: 6/6, 2622: 2/2, 2624: 2/2, 2635: 2/2, 2636: 2/2, 2640: 2/2, 2641: 2/2, 2642: 4/4, 2643: 2/2, 2645: 2/2, 2646: 2/2, 2647: 2/2, 2657: 2/2, 2660: 2/2, 2667: 2/2, 2671: 2/2, 2672: 2/2, 2679: 4/4, 2680: 4/4, 2681: 4/4, 2682: 2/2, 2685: 2/2, 2686: 2/2, 2687: 2/2, 2688: 2/2, 2692: 4/4, 2694: 2/2, 2696: 2/2, 2697: 2/2, 2698: 2/2, 2700: 2/2, 2701: 2/2, 2702: 2/2, 2709: 2/2, 2711: 2/2, 2712: 2/2, 2713: 8/8, 2714: 4/4, 2718: 2/2, 2723: 6/6, 2724: 4/4, 2733: 2/2, 2735: 2/2, 2736: 2/2, 2737: 2/2, 2738: 4/4, 2741: 2/2, 2744: 2/2, 2745: 2/2, 2746: 2/2, 2748: 2/2, 2752: 2/2, 2758: 2/2, 2760: 2/2, 2761: 2/2, 2762: 6/6, 2765: 2/2, 2766: 2/2, 2768: 2/2, 2769: 2/2, 2771: 2/2, 2774: 2/2, 2777: 2/2, 2780: 2/2, 2781: 2/2, 2782: 2/2, 2787: 6/6, 2789: 2/2, 2791: 2/2, 2792: 2/2, 2793: 6/6, 2794: 4/4, 2799: 2/2, 2804: 2/2, 2805: 2/2, 2806: 2/2, 2807: 2/2, 2808: 4/4, 2810: 2/2, 2814: 2/2, 2822: 2/2, 2823: 2/2, 2836: 1/2, 2849: 1/2, 2851: 1/2, 2864: 4/4, 2868: 2/2, 2872: 6/6, 2875: 2/2, 2877: 2/2, 2878: 2/2, 2879: 6/6, 2885: 2/2, 2939: 2/2, 2941: 2/2, 2943: 2/2, 2945: 2/2, 2947: 2/2, 2948: 2/2, 2953: 2/2, 2954: 2/2, 2957: 4/4, 2958: 2/2, 2959: 2/2, 2961: 2/2, 2962: 2/2, 2970: 2/2, 2984: 1/2, 2985: 1/2, 2986: 1/2, 2988: 1/2, 2991: 1/2, 2992: 1/2, 2993: 1/4, 2994: 1/2, 3004: 6/6, 3012: 2/2, 3022: 1/2, 3025: 1/2, 3028: 1/2, 3031: 1/2, 3034: 1/2, 3037: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 155-166 | `tesseract::addAvailableLanguages(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&, std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > >*)` |
| 191-193 | `tesseract::TessBaseAPI::~TessBaseAPI()` |
| 223-228 | `tesseract::TessBaseAPI::SetDebugVariable(char const*, char const*)` |
| 256-264 | `tesseract::TessBaseAPI::GetDoubleVariable(char const*, double*) const` |
| 267-269 | `tesseract::TessBaseAPI::GetVariableAsString(char const*, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >*) const` |
| 292-294 | `tesseract::TessBaseAPI::PrintVariables(_IO_FILE*) const` |
| 381-383 | `tesseract::TessBaseAPI::GetInitLanguagesAsString() const` |
| 390-399 | `tesseract::TessBaseAPI::GetLoadedLanguagesAsVector(std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > >*) const` |
| 404-410 | `tesseract::TessBaseAPI::GetAvailableLanguagesAsVector(std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > >*) const` |
| 416-423 | `tesseract::TessBaseAPI::InitForAnalysePage()` |
| 430-432 | `tesseract::TessBaseAPI::ReadConfigFile(char const*)` |
| 435-437 | `tesseract::TessBaseAPI::ReadDebugConfigFile(char const*)` |
| 472-486 | `tesseract::TessBaseAPI::TesseractRect(unsigned char const*, int, int, int, int, int, int)` |
| 509-515 | `tesseract::TessBaseAPI::SetImage(unsigned char const*, int, int, int, int)` |
| 517-523 | `tesseract::TessBaseAPI::SetSourceResolution(int)` |
| 553-559 | `tesseract::TessBaseAPI::SetRectangle(int, int, int, int)` |
| 565-573 | `tesseract::TessBaseAPI::GetThresholdedImage()` |
| 580-582 | `tesseract::TessBaseAPI::GetRegions(Pixa**)` |
| 592-595 | `tesseract::TessBaseAPI::GetTextlines(bool, int, Pixa**, int**, int**)` |
| 605-607 | `tesseract::TessBaseAPI::GetStrips(Pixa**, int**)` |
| 614-616 | `tesseract::TessBaseAPI::GetWords(Pixa**)` |
| 624-626 | `tesseract::TessBaseAPI::GetConnectedComponents(Pixa**)` |
| 636-722 | `tesseract::TessBaseAPI::GetComponentImages(tesseract::PageIteratorLevel, bool, bool, int, Pixa**, int**, int**)` |
| 724-729 | `tesseract::TessBaseAPI::GetThresholdedImageScaleFactor() const` |
| 746-748 | `tesseract::TessBaseAPI::AnalyseLayout()` |
| 750-763 | `tesseract::TessBaseAPI::AnalyseLayout(bool)` |
| 927-1005 | `tesseract::TessBaseAPI::ProcessPagesFileList(_IO_FILE*, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >*, char const*, int, tesseract::TessResultRenderer*, int)` |
| 1555-1588 | `tesseract::TessBaseAPI::GetBoxText(int)` |
| 1604-1698 | `tesseract::TessBaseAPI::GetUNLVText()` |
| 1777-1792 | `tesseract::TessBaseAPI::MeanTextConf()` |
| 1795-1822 | `tesseract::TessBaseAPI::AllWordConfidences()` |
| 1956-1958 | `tesseract::TessBaseAPI::ClearPersistentCache()` |
| 1964-1966 | `tesseract::TessBaseAPI::IsValidWord(char const*) const` |
| 1968-1970 | `tesseract::TessBaseAPI::IsValidCharacter(char const*) const` |
| 1974-2006 | `tesseract::TessBaseAPI::GetTextDirection(int*, float*)` |
| 2009-2013 | `tesseract::TessBaseAPI::SetDictFunc(int (tesseract::Dict::*)(void*, tesseract::UNICHARSET const&, int, bool) const)` |
| 2023-2032 | `tesseract::TessBaseAPI::SetProbabilityInContextFunc(double (tesseract::Dict::*)(char const*, char const*, int, char const*, int))` |
| 2243-2245 | `tesseract::(anonymous namespace)::GutterX::XAtY(int, int) const` |
| 2277-2486 | `tesseract::(anonymous namespace)::DetectColumnGutters(Pix*)` |
| 2386-2388 | `tesseract::(anonymous namespace)::DetectColumnGutters(Pix*)::{lambda(int)#1}::operator()(int) const` |
| 2430-2430 | `tesseract::(anonymous namespace)::DetectColumnGutters(Pix*)::{lambda(tesseract::(anonymous namespace)::GutterX const&, tesseract::(anonymous namespace)::GutterX const&)#1}::operator()(tesseract::(anonymous namespace)::GutterX const&, tesseract::(anonymous namespace)::GutterX const&) const` |
| 2490-2495 | `tesseract::(anonymous namespace)::MoveRejectedBlobs(tesseract::WERD*, tesseract::ICOORD const&)` |
| 2508-2567 | `tesseract::(anonymous namespace)::ShiftColumnGeometry(tesseract::BLOCK_LIST*, tesseract::PAGE_RES*, int)` |
| 2514-2519 | `tesseract::(anonymous namespace)::ShiftColumnGeometry(tesseract::BLOCK_LIST*, tesseract::PAGE_RES*, int)::{lambda(tesseract::BLOCK const*)#1}::operator()(tesseract::BLOCK const*) const` |
| 2571-2581 | `tesseract::(anonymous namespace)::CountUpsideDownRows(tesseract::BLOCK_LIST*, int*, int*)` |
| 2605-2825 | `tesseract::TessBaseAPI::RecognizeMultiColumn(tesseract::ETEXT_DESC*)` |
| 2656-2664 | `tesseract::TessBaseAPI::RecognizeMultiColumn(tesseract::ETEXT_DESC*)::{lambda(int, int)#1}::operator()(int, int) const` |
| 2830-2832 | `tesseract::TessBaseAPI::GetGradient()` |
| 2863-2889 | `tesseract::TessBaseAPI::TextLength(int*) const` |
| 2920-2922 | `tesseract::TessBaseAPI::set_min_orientation_margin(double)` |
| 2938-2980 | `tesseract::TessBaseAPI::GetBlockTextOrientations(int**, bool**)` |
| 2998-3000 | `tesseract::TessBaseAPI::GetUnichar(int) const` |
| 3003-3008 | `tesseract::TessBaseAPI::GetDawg(int) const` |
| 3011-3013 | `tesseract::TessBaseAPI::NumDawgs() const` |

### `src/api/capi.cpp`

Lines: 0/369 (0.0%).

Unexecuted branches (line: unhit/total): 32: 2/2, 36: 2/2, 37: 2/2, 45: 2/2, 46: 2/2, 48: 2/2, 52: 2/2, 56: 4/4, 60: 4/4, 64: 4/4, 68: 4/4, 72: 4/4, 76: 4/4, 81: 4/4, 85: 4/4, 89: 4/4, 93: 4/4, 97: 4/4, 101: 2/2, 137: 4/4, 141: 2/2, 186: 2/2, 187: 2/2, 207: 2/2, 220: 4/4, 221: 2/2, 222: 2/2, 223: 2/2, 227: 2/2, 250: 4/4, 251: 2/2, 252: 2/2, 253: 2/2, 257: 2/2, 267: 2/2, 268: 2/2, 273: 2/2, 274: 2/2, 507: 2/2, 511: 4/4, 566: 2/2, 567: 2/2, 570: 2/2, 576: 2/2, 580: 4/4, 592: 4/4, 621: 2/2, 624: 2/2, 627: 2/2, 630: 2/2, 633: 2/2, 636: 2/2, 639: 2/2, 666: 2/2, 682: 4/4, 686: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 20-22 | `TessVersion` |
| 24-29 | `MakeText(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&)` |
| 31-33 | `TessDeleteText` |
| 35-42 | `MakeTextArray(std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > > const&)` |
| 44-49 | `TessDeleteTextArray` |
| 51-53 | `TessDeleteIntArray` |
| 55-57 | `TessTextRendererCreate` |
| 59-61 | `TessHOcrRendererCreate` |
| 63-65 | `TessHOcrRendererCreate2` |
| 67-69 | `TessAltoRendererCreate` |
| 71-73 | `TessPAGERendererCreate` |
| 75-77 | `TessTsvRendererCreate` |
| 79-82 | `TessPDFRendererCreate` |
| 84-86 | `TessUnlvRendererCreate` |
| 88-90 | `TessBoxTextRendererCreate` |
| 92-94 | `TessWordStrBoxRendererCreate` |
| 96-98 | `TessLSTMBoxRendererCreate` |
| 100-102 | `TessDeleteResultRenderer` |
| 104-106 | `TessResultRendererInsert` |
| 108-110 | `TessResultRendererNext` |
| 112-114 | `TessResultRendererBeginDocument` |
| 116-118 | `TessResultRendererAddImage` |
| 120-122 | `TessResultRendererEndDocument` |
| 124-126 | `TessResultRendererExtention` |
| 128-130 | `TessResultRendererTitle` |
| 132-134 | `TessResultRendererImageNum` |
| 136-138 | `TessBaseAPICreate` |
| 140-142 | `TessBaseAPIDelete` |
| 144-146 | `TessBaseAPISetInputName` |
| 148-150 | `TessBaseAPIGetInputName` |
| 152-154 | `TessBaseAPISetInputImage` |
| 156-158 | `TessBaseAPIGetInputImage` |
| 160-162 | `TessBaseAPIGetSourceYResolution` |
| 164-166 | `TessBaseAPIGetDatapath` |
| 168-170 | `TessBaseAPISetOutputName` |
| 172-174 | `TessBaseAPISetVariable` |
| 176-178 | `TessBaseAPISetDebugVariable` |
| 180-182 | `TessBaseAPIGetIntVariable` |
| 184-191 | `TessBaseAPIGetBoolVariable` |
| 193-195 | `TessBaseAPIGetDoubleVariable` |
| 197-199 | `TessBaseAPIGetStringVariable` |
| 201-203 | `TessBaseAPIPrintVariables` |
| 205-213 | `TessBaseAPIPrintVariablesToFile` |
| 215-229 | `TessBaseAPIInit4` |
| 231-234 | `TessBaseAPIInit1` |
| 236-239 | `TessBaseAPIInit2` |
| 241-243 | `TessBaseAPIInit3` |
| 245-259 | `TessBaseAPIInit5` |
| 261-263 | `TessBaseAPIGetInitLanguagesAsString` |
| 265-269 | `TessBaseAPIGetLoadedLanguagesAsVector` |
| 271-275 | `TessBaseAPIGetAvailableLanguagesAsVector` |
| 277-279 | `TessBaseAPIInitForAnalysePage` |
| 281-283 | `TessBaseAPIReadConfigFile` |
| 285-287 | `TessBaseAPIReadDebugConfigFile` |
| 289-291 | `TessBaseAPISetPageSegMode` |
| 293-295 | `TessBaseAPIGetPageSegMode` |
| 297-301 | `TessBaseAPIRect` |
| 309-312 | `TessBaseAPISetImage` |
| 314-316 | `TessBaseAPISetImage2` |
| 318-320 | `TessBaseAPISetSourceResolution` |
| 322-324 | `TessBaseAPISetRectangle` |
| 326-328 | `TessBaseAPIGetThresholdedImage` |
| 330-332 | `TessBaseAPIGetGradient` |
| 334-336 | `TessBaseAPIClearPersistentCache` |
| 348-350 | `TessBaseAPIGetRegions` |
| 352-354 | `TessBaseAPIGetTextlines` |
| 356-360 | `TessBaseAPIGetTextlines1` |
| 362-364 | `TessBaseAPIGetStrips` |
| 366-368 | `TessBaseAPIGetWords` |
| 370-372 | `TessBaseAPIGetConnectedComponents` |
| 374-377 | `TessBaseAPIGetComponentImages` |
| 379-385 | `TessBaseAPIGetComponentImages1` |
| 387-389 | `TessBaseAPIGetThresholdedImageScaleFactor` |
| 391-393 | `TessBaseAPIAnalyseLayout` |
| 395-397 | `TessBaseAPIRecognize` |
| 399-402 | `TessBaseAPIProcessPages` |
| 404-409 | `TessBaseAPIProcessPage` |
| 411-413 | `TessBaseAPIGetIterator` |
| 415-417 | `TessBaseAPIGetMutableIterator` |
| 419-421 | `TessBaseAPIGetUTF8Text` |
| 423-425 | `TessBaseAPIGetHOCRText` |
| 427-429 | `TessBaseAPIGetAltoText` |
| 431-433 | `TessBaseAPIGetPAGEText` |
| 435-437 | `TessBaseAPIGetTsvText` |
| 439-441 | `TessBaseAPIGetBoxText` |
| 443-445 | `TessBaseAPIGetWordStrBoxText` |
| 447-449 | `TessBaseAPIGetLSTMBoxText` |
| 451-453 | `TessBaseAPIGetUNLVText` |
| 455-457 | `TessBaseAPIMeanTextConf` |
| 459-461 | `TessBaseAPIAllWordConfidences` |
| 469-471 | `TessBaseAPIClear` |
| 473-475 | `TessBaseAPIEnd` |
| 477-479 | `TessBaseAPIIsValidWord` |
| 481-483 | `TessBaseAPIGetTextDirection` |
| 485-487 | `TessBaseAPIGetUnichar` |
| 489-491 | `TessBaseAPISetMinOrientationMargin` |
| 493-495 | `TessBaseAPINumDawgs` |
| 497-499 | `TessBaseAPIOem` |
| 501-504 | `TessBaseGetBlockTextOrientations` |
| 506-508 | `TessPageIteratorDelete` |
| 510-512 | `TessPageIteratorCopy` |
| 514-516 | `TessPageIteratorBegin` |
| 518-520 | `TessPageIteratorNext` |
| 522-524 | `TessPageIteratorIsAtBeginningOf` |
| 526-529 | `TessPageIteratorIsAtFinalElement` |
| 531-534 | `TessPageIteratorBoundingBox` |
| 536-538 | `TessPageIteratorBlockType` |
| 540-543 | `TessPageIteratorGetBinaryImage` |
| 545-548 | `TessPageIteratorGetImage` |
| 550-553 | `TessPageIteratorBaseline` |
| 555-559 | `TessPageIteratorOrientation` |
| 561-573 | `TessPageIteratorParagraphInfo` |
| 575-577 | `TessResultIteratorDelete` |
| 579-581 | `TessResultIteratorCopy` |
| 583-585 | `TessResultIteratorGetPageIterator` |
| 587-589 | `TessResultIteratorGetPageIteratorConst` |
| 591-593 | `TessResultIteratorGetChoiceIterator` |
| 595-597 | `TessResultIteratorNext` |
| 599-601 | `TessResultIteratorGetUTF8Text` |
| 603-605 | `TessResultIteratorConfidence` |
| 607-609 | `TessResultIteratorWordRecognitionLanguage` |
| 611-643 | `TessResultIteratorWordFontAttributes` |
| 645-647 | `TessResultIteratorWordIsFromDictionary` |
| 649-651 | `TessResultIteratorWordIsNumeric` |
| 653-655 | `TessResultIteratorSymbolIsSuperscript` |
| 657-659 | `TessResultIteratorSymbolIsSubscript` |
| 661-663 | `TessResultIteratorSymbolIsDropcap` |
| 665-667 | `TessChoiceIteratorDelete` |
| 669-671 | `TessChoiceIteratorNext` |
| 673-675 | `TessChoiceIteratorGetUTF8Text` |
| 677-679 | `TessChoiceIteratorConfidence` |
| 681-683 | `TessMonitorCreate` |
| 685-687 | `TessMonitorDelete` |
| 689-691 | `TessMonitorSetCancelFunc` |
| 693-695 | `TessMonitorSetCancelThis` |
| 697-699 | `TessMonitorGetCancelThis` |
| 701-703 | `TessMonitorSetProgressFunc` |
| 705-707 | `TessMonitorGetProgress` |
| 709-711 | `TessMonitorSetDeadlineMSecs` |

### `src/api/hocrrenderer.cpp`

Lines: 186/287 (64.8%).

Unexecuted branches (line: unhit/total): 38: 1/2, 54: 1/2, 55: 1/2, 56: 4/4, 61: 1/2, 65: 2/4, 85: 3/6, 86: 1/2, 92: 1/2, 95: 7/14, 96: 1/2, 99: 1/2, 102: 1/2, 104: 4/8, 105: 2/4, 107: 1/2, 133: 2/4, 134: 2/4, 135: 4/4, 145: 1/2, 146: 1/2, 148: 1/2, 149: 2/2, 152: 1/2, 154: 2/4, 159: 3/6, 160: 3/6, 161: 1/2, 162: 2/4, 164: 2/2, 167: 5/10, 168: 4/8, 169: 5/10, 170: 3/6, 172: 1/2, 173: 1/4, 175: 1/2, 176: 1/4, 181: 1/2, 182: 3/6, 183: 6/12, 184: 4/8, 185: 1/2, 191: 1/2, 192: 3/6, 193: 6/12, 194: 4/8, 195: 1/2, 198: 2/2, 199: 2/2, 204: 2/4, 205: 2/2, 210: 1/4, 214: 7/14, 215: 1/2, 217: 1/4, 218: 1/2, 219: 1/2, 221: 1/2, 224: 6/12, 225: 1/2, 226: 1/2, 227: 4/8, 229: 1/2, 231: 1/4, 232: 1/2, 233: 1/5, 235: 1/2, 238: 1/2, 241: 1/2, 246: 2/2, 249: 1/2, 252: 6/12, 253: 1/2, 261: 1/2, 262: 2/2, 263: 2/2, 267: 7/14, 270: 1/2, 272: 1/2, 274: 7/14, 275: 2/4, 276: 2/4, 277: 1/2, 278: 2/2, 279: 6/6, 281: 4/4, 283: 1/2, 284: 1/2, 285: 3/6, 286: 8/8, 288: 1/5, 291: 1/2, 292: 2/2, 296: 1/2, 297: 2/2, 305: 1/2, 306: 1/2, 307: 1/2, 308: 1/2, 309: 1/2, 310: 2/2, 312: 1/2, 313: 2/2, 315: 1/2, 316: 2/2, 320: 1/2, 321: 3/6, 322: 1/2, 323: 2/2, 324: 2/2, 325: 12/12, 326: 10/10, 328: 2/4, 329: 1/2, 330: 2/2, 331: 2/2, 332: 8/8, 334: 2/2, 337: 14/14, 338: 4/4, 339: 2/2, 342: 14/14, 343: 4/4, 344: 2/2, 347: 14/14, 349: 6/6, 350: 10/10, 353: 2/2, 356: 2/2, 358: 2/2, 361: 14/14, 362: 4/4, 364: 2/2, 365: 2/2, 366: 2/2, 369: 14/14, 371: 8/8, 372: 8/8, 375: 4/4, 376: 2/2, 381: 1/2, 382: 2/10, 383: 1/2, 384: 2/2, 386: 1/2, 387: 2/2, 389: 1/2, 390: 2/2, 393: 5/6, 394: 2/2, 397: 18/18, 398: 2/2, 401: 14/14, 402: 4/4, 403: 2/2, 406: 14/14, 408: 6/6, 409: 10/10, 412: 2/2, 415: 2/2, 418: 5/6, 419: 2/2, 420: 2/2, 423: 14/14, 424: 4/4, 425: 2/2, 427: 2/2, 430: 2/2, 435: 14/14, 437: 8/8, 438: 8/8, 441: 2/2, 447: 2/4, 448: 2/2, 450: 1/2, 456: 1/2, 460: 1/2, 465: 1/2, 469: 1/2, 471: 2/4, 494: 2/4, 503: 1/2, 521: 1/2, 522: 1/2, 526: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 477-480 | `tesseract::TessHOcrRenderer::TessHOcrRenderer(char const*)` |

### `src/api/lstmboxrenderer.cpp`

Lines: 48/52 (92.3%).

Unexecuted branches (line: unhit/total): 33: 2/4, 34: 2/4, 35: 2/4, 36: 2/4, 40: 2/4, 41: 6/8, 49: 1/2, 50: 1/4, 51: 2/4, 52: 2/2, 56: 1/4, 57: 1/4, 58: 2/4, 59: 1/2, 60: 1/2, 63: 2/4, 64: 2/4, 65: 1/2, 66: 1/2, 72: 1/2, 74: 2/4, 75: 1/2, 76: 4/10, 77: 2/4, 78: 1/2, 79: 1/2, 82: 2/4, 83: 1/2, 84: 1/2, 86: 1/2, 87: 1/2, 97: 1/2, 98: 1/2, 102: 1/2

Unexecuted functions:

None.

### `src/api/pagerenderer.cpp`

Lines: 491/570 (86.1%).

Unexecuted branches (line: unhit/total): 61: 1/2, 63: 1/2, 65: 3/6, 78: 1/2, 81: 1/2, 82: 1/2, 84: 1/2, 85: 1/2, 89: 1/2, 90: 1/2, 92: 1/2, 93: 1/2, 138: 1/2, 140: 1/2, 146: 1/2, 149: 1/2, 150: 1/2, 151: 1/2, 156: 1/2, 157: 1/2, 172: 1/2, 175: 1/2, 176: 1/2, 178: 1/2, 182: 1/2, 186: 1/2, 191: 1/2, 192: 1/2, 203: 2/2, 204: 2/2, 205: 2/2, 206: 2/2, 207: 2/2, 208: 2/2, 209: 2/2, 224: 1/2, 225: 1/2, 227: 1/2, 228: 1/2, 229: 1/2, 230: 1/2, 231: 1/2, 232: 1/2, 234: 1/2, 235: 1/2, 236: 1/2, 237: 1/2, 238: 1/2, 239: 1/2, 241: 1/2, 242: 1/2, 243: 1/2, 244: 1/2, 245: 1/2, 246: 1/2, 247: 1/2, 248: 1/2, 249: 1/2, 250: 1/2, 263: 1/2, 264: 1/2, 265: 1/2, 268: 1/2, 273: 1/2, 274: 1/2, 277: 1/2, 278: 1/2, 287: 1/2, 290: 1/2, 301: 1/2, 309: 1/2, 325: 1/2, 326: 7/14, 327: 8/16, 328: 2/4, 340: 1/2, 364: 1/2, 365: 1/2, 366: 1/2, 375: 1/2, 377: 1/2, 379: 1/2, 381: 3/6, 383: 1/2, 395: 1/2, 398: 1/2, 399: 1/2, 402: 1/2, 406: 1/2, 409: 1/2, 424: 1/2, 425: 1/2, 426: 1/2, 430: 1/2, 431: 1/2, 432: 2/2, 433: 2/2, 434: 2/2, 442: 1/2, 443: 8/8, 444: 2/2, 449: 2/2, 453: 1/2, 456: 1/2, 458: 1/2, 462: 1/2, 465: 1/2, 467: 1/2, 469: 2/2, 470: 2/2, 471: 2/2, 472: 2/2, 475: 1/2, 624: 1/2, 634: 4/8, 638: 2/2, 641: 2/2, 644: 2/2, 647: 2/2, 655: 2/4, 679: 1/2, 680: 1/2, 694: 1/2, 695: 1/2, 696: 7/12, 697: 2/2, 698: 4/4, 699: 2/2, 702: 1/2, 705: 1/2, 713: 1/2, 716: 1/2, 717: 1/2, 718: 1/2, 719: 1/2, 720: 1/2, 726: 1/2, 727: 1/2, 731: 1/2, 760: 2/4, 761: 2/4, 762: 4/4, 768: 1/2, 769: 2/2, 774: 1/2, 775: 1/2, 778: 1/2, 779: 1/2, 780: 1/2, 781: 1/2, 782: 1/2, 783: 1/2, 784: 1/2, 793: 1/2, 794: 1/2, 795: 1/2, 796: 1/2, 797: 1/2, 798: 1/2, 799: 1/2, 800: 1/2, 801: 1/2, 802: 1/2, 803: 1/2, 804: 1/2, 807: 1/2, 809: 1/2, 811: 3/4, 812: 2/2, 819: 2/4, 820: 2/4, 821: 1/2, 822: 1/2, 823: 2/4, 825: 2/4, 826: 5/10, 827: 2/4, 829: 3/6, 830: 1/2, 832: 1/2, 839: 1/4, 840: 2/4, 841: 2/2, 845: 1/2, 847: 1/4, 852: 3/6, 853: 1/2, 854: 1/2, 855: 1/2, 856: 1/2, 862: 3/6, 863: 1/2, 864: 1/2, 865: 1/2, 866: 1/2, 869: 2/2, 870: 2/2, 875: 1/4, 877: 2/4, 878: 5/10, 882: 1/2, 884: 1/2, 885: 1/2, 886: 6/12, 889: 3/6, 891: 3/6, 892: 1/2, 893: 2/4, 894: 2/2, 895: 2/2, 896: 2/2, 904: 1/5, 919: 1/2, 920: 2/2, 922: 1/4, 924: 1/2, 929: 1/2, 930: 1/2, 931: 1/2, 932: 1/2, 933: 1/2, 935: 2/4, 936: 5/10, 938: 1/2, 940: 6/6, 942: 4/8, 944: 3/6, 945: 2/2, 947: 2/2, 948: 2/2, 949: 2/2, 955: 1/2, 956: 1/2, 958: 1/2, 959: 1/2, 966: 1/2, 967: 10/10, 970: 16/16, 971: 6/6, 972: 2/2, 977: 3/8, 978: 1/2, 983: 1/2, 988: 1/2, 989: 3/6, 990: 2/4, 991: 2/6, 992: 1/2, 996: 1/2, 997: 2/10, 999: 3/6, 1001: 1/2, 1002: 1/2, 1005: 1/2, 1007: 1/2, 1011: 1/2, 1012: 1/2, 1017: 1/2, 1021: 1/2, 1022: 2/2, 1023: 2/2, 1024: 2/2, 1026: 2/2, 1029: 4/4, 1032: 12/12, 1033: 2/2, 1034: 2/2, 1036: 3/6, 1039: 1/2, 1041: 1/2, 1043: 1/2, 1046: 1/2, 1047: 1/2, 1068: 2/4, 1074: 1/4, 1075: 1/2, 1076: 1/2, 1078: 1/4, 1079: 1/2, 1080: 1/2, 1082: 4/6, 1084: 1/2, 1086: 1/2, 1089: 1/2, 1090: 1/2, 1093: 1/2, 1102: 1/2, 1106: 1/2, 1110: 1/2, 1111: 1/2, 1112: 1/2, 1114: 5/6, 1115: 2/2, 1119: 1/2, 1121: 1/2, 1123: 1/2, 1124: 1/2, 1127: 1/2, 1129: 1/2, 1131: 1/2, 1132: 1/2, 1135: 2/4, 1136: 2/4, 1139: 2/4, 1141: 6/12, 1142: 1/2, 1143: 1/2, 1144: 2/4, 1145: 2/4, 1147: 1/2, 1155: 4/6, 1156: 1/2, 1157: 1/2, 1158: 1/2, 1160: 1/2, 1162: 1/2, 1163: 4/8, 1164: 4/8, 1165: 4/8, 1166: 3/6, 1167: 1/2, 1168: 1/2, 1169: 1/2, 1171: 2/4, 1172: 2/4, 1173: 1/2, 1174: 1/2, 1176: 6/12, 1177: 1/2, 1178: 2/4, 1185: 1/2, 1186: 1/2, 1187: 1/2, 1188: 1/2, 1189: 1/2, 1190: 1/2, 1191: 1/2, 1192: 1/2, 1193: 1/2, 1194: 1/2, 1195: 1/2, 1196: 1/2, 1201: 1/2, 1202: 3/6, 1204: 3/6, 1206: 2/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 199-211 | `tesseract::PolygonToBoxCoords(Pta*)` |

### `src/api/pdfrenderer.cpp`

Lines: 418/450 (92.9%).

Unexecuted branches (line: unhit/total): 196: 1/2, 199: 1/2, 203: 1/2, 247: 1/2, 317: 4/6, 321: 1/2, 333: 1/2, 346: 1/2, 348: 2/4, 355: 5/10, 356: 1/2, 357: 1/2, 359: 1/2, 366: 1/2, 367: 1/4, 368: 1/4, 369: 1/2, 372: 1/2, 375: 1/2, 380: 1/4, 382: 1/2, 386: 2/4, 387: 2/2, 397: 1/2, 399: 1/5, 416: 1/2, 423: 2/4, 424: 2/4, 425: 2/4, 426: 2/4, 427: 2/4, 428: 2/4, 429: 1/2, 434: 4/8, 435: 1/2, 448: 1/2, 451: 1/2, 455: 3/6, 463: 1/2, 464: 1/2, 468: 1/2, 469: 3/6, 470: 1/2, 473: 2/4, 474: 1/2, 479: 1/2, 480: 2/10, 481: 1/4, 482: 1/2, 484: 2/4, 486: 2/4, 489: 3/6, 495: 1/2, 498: 1/2, 501: 2/4, 505: 1/2, 508: 1/2, 518: 1/2, 521: 1/2, 534: 1/2, 536: 2/4, 550: 1/2, 554: 2/4, 555: 2/4, 559: 1/2, 565: 1/2, 567: 2/4, 570: 1/2, 578: 2/4, 580: 2/4, 581: 1/2, 583: 1/2, 589: 1/2, 591: 1/2, 592: 1/2, 593: 1/2, 601: 1/2, 603: 2/4, 617: 1/2, 622: 2/4, 626: 1/2, 628: 1/2, 633: 1/2, 634: 1/2, 637: 1/2, 639: 1/2, 643: 2/4, 645: 1/2, 652: 2/4, 653: 2/4, 654: 1/2, 656: 1/2, 657: 1/2, 662: 1/2, 663: 1/2, 664: 1/2, 667: 2/4, 674: 1/2, 683: 2/4, 684: 2/4, 686: 2/4, 687: 2/4, 689: 2/4, 690: 1/2, 692: 1/2, 703: 2/4, 706: 1/2, 707: 1/2, 709: 1/2, 710: 1/2, 713: 1/2, 714: 2/4, 715: 1/2, 716: 1/2, 718: 1/2, 719: 1/2, 720: 1/2, 727: 2/4, 732: 3/4, 737: 1/2, 739: 2/4, 740: 2/2, 746: 2/5, 761: 2/2, 768: 1/2, 770: 2/4, 772: 1/2, 773: 4/8, 775: 1/3, 777: 3/8, 778: 4/4, 782: 2/4, 786: 2/4, 789: 2/2, 797: 1/2, 799: 2/4, 800: 1/2, 803: 1/2, 804: 1/2, 806: 1/2, 808: 1/2, 810: 2/4, 811: 1/2, 813: 2/4, 816: 2/4, 824: 4/8, 827: 2/4, 829: 4/8, 831: 2/4, 836: 2/4, 842: 1/2, 843: 1/2, 845: 1/2, 848: 1/2, 851: 1/2, 853: 1/2, 855: 1/2, 860: 1/2, 868: 7/10, 871: 1/2, 872: 1/2, 873: 1/2, 874: 2/4, 877: 1/2, 878: 1/2, 880: 1/2, 882: 2/4, 883: 1/2, 884: 3/6, 888: 1/2, 890: 2/4, 892: 2/4, 897: 1/2, 898: 3/6, 900: 1/2, 901: 1/2, 911: 4/8, 912: 1/2, 913: 2/4, 916: 1/2, 920: 1/2, 922: 2/4, 923: 1/2, 926: 1/2, 934: 2/4, 936: 2/4, 937: 1/2, 939: 1/2, 945: 1/2, 947: 1/2, 948: 1/2, 949: 1/2, 951: 1/2, 954: 1/2, 955: 2/4, 958: 1/2, 959: 1/2, 960: 1/2, 975: 1/2, 977: 2/4, 978: 2/4, 979: 2/4, 980: 1/2, 982: 2/4, 983: 2/4, 984: 2/4, 985: 1/2, 987: 2/4, 988: 3/6, 989: 2/4, 990: 1/2, 994: 1/2, 995: 1/2, 997: 1/2, 998: 4/4, 999: 2/2, 1003: 1/2, 1004: 2/4, 1005: 1/2, 1018: 8/16, 1019: 1/2, 1020: 2/4, 1021: 2/4, 1022: 3/6, 1023: 2/4, 1025: 2/4, 1027: 1/2, 1028: 2/4, 1029: 2/4, 1031: 2/4, 1032: 2/4, 1035: 1/2, 1036: 1/2, 1038: 1/2, 1039: 2/4, 1040: 2/4

Unexecuted functions:

None.

### `src/api/renderer.cpp`

Lines: 83/116 (71.6%).

Unexecuted branches (line: unhit/total): 37: 1/2, 40: 2/4, 41: 3/6, 42: 1/2, 43: 1/2, 50: 1/2, 51: 1/2, 61: 1/2, 68: 1/2, 76: 1/2, 83: 2/4, 89: 1/2, 95: 2/4, 101: 1/2, 106: 2/4, 112: 1/2, 119: 1/2, 140: 1/2, 141: 1/2, 145: 1/2, 146: 4/8, 147: 2/2, 150: 1/2, 180: 1/2, 181: 1/2, 185: 1/2, 197: 2/2, 198: 2/2, 202: 2/2, 214: 2/2, 215: 2/2, 219: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 49-58 | `tesseract::TessResultRenderer::~TessResultRenderer()` |
| 158-160 | `tesseract::TessTsvRenderer::TessTsvRenderer(char const*)` |
| 193-194 | `tesseract::TessUnlvRenderer::TessUnlvRenderer(char const*)` |
| 196-205 | `tesseract::TessUnlvRenderer::AddImageHandler(tesseract::TessBaseAPI*)` |
| 210-211 | `tesseract::TessBoxTextRenderer::TessBoxTextRenderer(char const*)` |
| 213-222 | `tesseract::TessBoxTextRenderer::AddImageHandler(tesseract::TessBaseAPI*)` |

### `src/api/wordstrboxrenderer.cpp`

Lines: 47/51 (92.2%).

Unexecuted branches (line: unhit/total): 33: 2/4, 34: 6/8, 43: 1/2, 44: 1/4, 45: 2/4, 46: 2/2, 50: 1/4, 52: 2/4, 53: 2/4, 54: 2/4, 55: 2/4, 56: 2/4, 57: 1/2, 62: 1/2, 63: 2/4, 64: 2/4, 65: 2/4, 66: 2/4, 67: 2/4, 68: 1/2, 71: 2/4, 72: 1/2, 73: 1/2, 74: 4/10, 78: 2/4, 79: 2/4, 80: 2/4, 81: 2/4, 82: 2/4, 83: 1/2, 85: 1/2, 86: 1/2, 96: 1/2, 97: 1/2, 101: 1/2

Unexecuted functions:

None.

### `src/arch/dotproduct.cpp`

Lines: 0/5 (0.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 22-31 | `tesseract::DotProductNative(float const*, float const*, int)` |

### `src/arch/dotproductavx.cpp`

Lines: 0/15 (0.0%).

Unexecuted branches (line: unhit/total): 37: 2/2, 48: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 33-52 | `tesseract::DotProductAVX(float const*, float const*, int)` |

### `src/arch/dotproductavx512.cpp`

Lines: 62/105 (59.0%).

Unexecuted branches (line: unhit/total): 46: 1/2, 67: 3/6, 68: 4/8, 162: 2/2, 172: 2/2, 183: 2/2, 186: 2/2, 195: 2/2, 198: 2/2, 206: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 159-210 | `tesseract::CrossDotProductsAVX512F(float const*, int, float const*, int, int, float*, int)` |

### `src/arch/dotproductfma.cpp`

Lines: 0/136 (0.0%).

Unexecuted branches (line: unhit/total): 39: 2/2, 41: 2/2, 46: 2/2, 55: 2/2, 76: 6/6, 77: 8/8, 87: 2/2, 96: 2/2, 108: 2/2, 116: 2/2, 127: 2/2, 140: 2/2, 150: 2/2, 157: 2/2, 173: 2/2, 198: 2/2, 201: 2/2, 209: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 34-59 | `tesseract::DotProductFMA(float const*, float const*, int)` |
| 63-68 | `tesseract::LoadTail(float const*, int)` |
| 72-79 | `tesseract::Sum4(float __vector(8), float __vector(8), float __vector(8), float __vector(8))` |
| 73-75 | `tesseract::Sum4(float __vector(8), float __vector(8), float __vector(8), float __vector(8))::{lambda(float __vector(8))#1}::operator()(float __vector(8)) const` |
| 84-130 | `tesseract::RowDotProductsFMA(float const*, int, int, float const*, int, float*)` |
| 137-213 | `tesseract::CrossDotProductsFMA(float const*, int, float const*, int, int, float*, int)` |

### `src/arch/dotproductsse.cpp`

Lines: 0/35 (0.0%).

Unexecuted branches (line: unhit/total): 40: 2/2, 43: 2/2, 44: 2/2, 50: 2/2, 63: 2/2, 86: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 34-91 | `tesseract::DotProductSSE(float const*, float const*, int)` |

### `src/arch/intsimdmatrix.cpp`

Lines: 25/53 (47.2%).

Unexecuted branches (line: unhit/total): 35: 1/2, 85: 2/2, 94: 2/2, 108: 2/2, 111: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 78-117 | `tesseract::IntSimdMatrix::MatrixDotVector(tesseract::GENERIC_2D_ARRAY<signed char> const&, std::vector<float, std::allocator<float> > const&, signed char const*, float*)` |

### `src/arch/intsimdmatrix.h`

Lines: 6/6 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/arch/intsimdmatrixavx2.cpp`

Lines: 155/155 (100.0%).

Unexecuted branches (line: unhit/total): 170: 2/4, 175: 1/2, 176: 1/2, 177: 1/2, 178: 1/2, 179: 1/2, 180: 1/2, 181: 1/2, 182: 1/2, 185: 1/2, 186: 1/2, 187: 1/2, 188: 1/2, 211: 2/4, 216: 1/2, 217: 1/2, 218: 1/2, 219: 1/2, 222: 1/2, 223: 1/2, 242: 1/4, 244: 2/4, 249: 1/2, 250: 1/2, 253: 1/2, 271: 1/4, 273: 2/4, 278: 1/2, 281: 1/2

Unexecuted functions:

None.

### `src/arch/intsimdmatrixsse.cpp`

Lines: 0/40 (0.0%).

Unexecuted branches (line: unhit/total): 40: 2/2, 50: 2/2, 64: 2/2, 85: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 34-69 | `tesseract::IntDotProductSSE(signed char const*, signed char const*, int)` |
| 72-77 | `tesseract::PartialMatrixDotVector1(signed char const*, float const*, signed char const*, int, float*)` |
| 79-91 | `tesseract::matrixDotVector(int, int, signed char const*, float const*, signed char const*, float*)` |

### `src/arch/simddetect.cpp`

Lines: 51/117 (43.6%).

Unexecuted branches (line: unhit/total): 120: 1/4, 134: 1/2, 135: 4/4, 182: 2/2, 196: 2/2, 205: 2/2, 208: 2/2, 216: 2/2, 223: 2/2, 230: 2/2, 266: 1/2, 295: 1/2, 307: 3/6, 314: 1/2, 408: 1/2, 414: 4/4, 418: 2/2, 423: 2/2, 428: 2/2, 453: 2/4, 455: 4/4, 459: 4/4, 464: 4/4, 470: 4/4, 476: 4/4, 482: 4/4, 499: 4/4, 527: 2/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 180-186 | `tesseract::DotProductGeneric(float const*, float const*, int)` |
| 189-191 | `tesseract::DotProductStdInnerProduct(float const*, float const*, int)` |
| 194-199 | `tesseract::RowDotProductsGeneric(float const*, int, int, float const*, int, float*)` |
| 202-212 | `tesseract::CrossDotProductsGeneric(float const*, int, float const*, int, int, float*, int)` |
| 215-219 | `tesseract::TanhVectorGeneric(int, float const*, float*)` |
| 222-226 | `tesseract::LogisticVectorGeneric(int, float const*, float*)` |
| 229-234 | `tesseract::FloatToInt8VectorGeneric(int, float const*, signed char*)` |

### `src/ccmain/applybox.cpp`

Lines: 0/13 (0.0%).

Unexecuted branches (line: unhit/total): 772: 2/2, 773: 4/4, 774: 6/6, 775: 2/2, 778: 2/2, 779: 2/2, 780: 2/2, 782: 2/2, 783: 2/2, 784: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 771-786 | `tesseract::Tesseract::CorrectClassifyWords(tesseract::PAGE_RES*)` |

### `src/ccmain/control.cpp`

Lines: 199/542 (36.7%).

Unexecuted branches (line: unhit/total): 69: 2/2, 72: 2/2, 82: 2/2, 83: 2/2, 85: 2/2, 90: 2/2, 125: 2/2, 126: 2/2, 127: 2/2, 130: 2/2, 139: 2/2, 144: 6/6, 154: 1/2, 155: 2/6, 156: 8/10, 158: 2/4, 163: 1/2, 172: 3/4, 173: 1/2, 177: 2/2, 180: 2/2, 187: 1/2, 188: 3/4, 192: 4/6, 216: 1/2, 218: 2/2, 223: 2/2, 224: 2/2, 225: 2/2, 227: 4/4, 228: 4/4, 230: 2/2, 238: 1/6, 241: 1/2, 246: 3/6, 249: 1/2, 259: 3/6, 260: 4/4, 261: 2/2, 328: 1/2, 335: 1/2, 340: 3/4, 341: 1/2, 368: 1/2, 386: 2/4, 390: 2/6, 391: 2/4, 392: 2/2, 397: 1/2, 403: 4/6, 405: 2/2, 408: 1/2, 410: 1/2, 466: 1/6, 467: 1/2, 484: 1/2, 487: 2/6, 490: 1/2, 492: 1/8, 494: 1/2, 498: 1/2, 736: 2/2, 739: 2/2, 740: 4/4, 742: 2/2, 743: 2/2, 745: 2/2, 746: 2/2, 747: 4/4, 750: 2/2, 751: 2/2, 752: 2/2, 753: 2/2, 760: 2/2, 761: 6/6, 763: 4/4, 764: 2/2, 769: 6/6, 779: 6/6, 780: 2/2, 784: 2/2, 785: 4/4, 787: 4/4, 791: 4/4, 795: 2/2, 804: 1/2, 806: 1/2, 821: 1/6, 823: 1/2, 832: 1/2, 857: 1/6, 860: 3/6, 863: 1/2, 866: 1/2, 872: 4/8, 888: 1/2, 889: 1/2, 890: 1/2, 892: 1/2, 895: 6/8, 896: 2/2, 897: 4/4, 898: 6/6, 899: 2/2, 902: 1/2, 907: 2/2, 909: 2/2, 910: 2/2, 915: 1/2, 919: 4/4, 927: 1/2, 929: 1/2, 939: 1/2, 940: 2/2, 944: 1/2, 945: 2/4, 949: 1/2, 952: 1/2, 953: 2/2, 954: 2/2, 959: 1/2, 965: 2/2, 966: 6/6, 1409: 1/2, 1414: 1/2, 1417: 2/4, 1418: 1/2, 1419: 4/4, 1421: 4/4, 1425: 1/2, 1431: 1/2, 1433: 6/6, 1439: 1/2, 1440: 1/2, 1441: 2/2, 1443: 1/2, 1444: 2/2, 1445: 2/2, 1471: 6/8, 1474: 1/2, 1476: 1/2, 1481: 1/2, 1484: 1/2, 1488: 1/2, 1490: 3/4, 1492: 2/2, 1494: 1/2, 1496: 2/2, 1497: 8/8, 1514: 1/2, 1519: 2/6, 1525: 1/2, 1573: 4/4, 1574: 2/2, 1576: 4/4, 1577: 2/2, 1579: 4/4, 1580: 4/4, 1673: 2/2, 1761: 2/2, 1763: 2/2, 1764: 6/6, 1777: 2/2, 1780: 2/2, 1781: 4/4, 1782: 8/8, 1786: 2/2, 1787: 2/2, 1805: 2/2, 1806: 2/2, 1807: 2/2, 1814: 2/2, 1815: 2/2, 1816: 2/2, 1817: 2/2, 1823: 2/2, 1824: 2/2, 1825: 2/2, 1836: 2/2, 1842: 6/6, 1848: 6/6, 1852: 2/2, 1856: 6/6, 1859: 2/2, 1866: 4/4, 1869: 2/2, 1870: 6/6, 1873: 2/2, 1879: 6/6, 1880: 2/2, 1885: 2/2, 1893: 8/8, 1896: 12/12, 1901: 2/2, 1911: 2/2, 1915: 6/6, 1917: 2/2, 1918: 8/8, 1922: 6/6, 1924: 2/2, 1925: 8/8, 1930: 2/2, 1938: 2/2, 1945: 4/4, 1946: 2/2, 1953: 14/14, 1997: 2/2, 2001: 2/2, 2003: 2/2, 2011: 2/2, 2012: 2/2, 2053: 2/2, 2056: 2/2, 2193: 2/2, 2194: 4/4, 2195: 2/2, 2200: 6/6, 2204: 2/2, 2205: 6/6, 2207: 6/6, 2209: 2/2, 2210: 2/2, 2211: 4/4, 2214: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 67-74 | `tesseract::Tesseract::recog_pseudo_word(tesseract::PAGE_RES*, tesseract::TBOX&)` |
| 81-106 | `tesseract::Tesseract::recog_interactive(tesseract::PAGE_RES_IT*)` |
| 123-148 | `tesseract::Tesseract::ProcessTargetWord(tesseract::TBOX const&, tesseract::TBOX const&, char const*, int)` |
| 735-756 | `tesseract::Tesseract::blamer_pass(tesseract::PAGE_RES*)` |
| 759-797 | `tesseract::Tesseract::script_pos_pass(tesseract::PAGE_RES*)` |
| 964-971 | `tesseract::WordsAcceptable(tesseract::PointerVector<tesseract::WERD_RES> const&)` |
| 1571-1582 | `tesseract::Tesseract::ReportXhtFixResult(bool, float, tesseract::WERD_RES*, tesseract::WERD_RES*)` |
| 1670-1716 | `tesseract::Tesseract::classify_word_pass2(tesseract::WordData const&, tesseract::WERD_RES**, tesseract::PointerVector<tesseract::WERD_RES>*)` |
| 1758-1770 | `tesseract::FindBestMatchingChoice(int, tesseract::WERD_RES*)` |
| 1775-1791 | `tesseract::CorrectRepcharChoices(tesseract::BLOB_CHOICE*, tesseract::WERD_RES*)` |
| 1800-1825 | `tesseract::Tesseract::fix_rep_char(tesseract::PAGE_RES_IT*)` |
| 1827-1906 | `tesseract::Tesseract::acceptable_word_string(tesseract::UNICHARSET const&, char const*, char const*)` |
| 1908-1935 | `tesseract::Tesseract::check_abbreviation(tesseract::UNICHARSET const&, char const*, char const*, ACCEPTABLE_WERD_TYPE)` |
| 1937-2017 | `tesseract::Tesseract::check_debug_pt(tesseract::WERD_RES*, int)` |
| 2050-2130 | `tesseract::Tesseract::set_word_fonts(tesseract::WERD_RES*)` |
| 2192-2219 | `tesseract::Tesseract::dictionary_correction_pass(tesseract::PAGE_RES*)` |

### `src/ccmain/fontstyle.cpp`

Lines: 489/558 (87.6%).

Unexecuted branches (line: unhit/total): 124: 4/8, 127: 1/2, 128: 1/2, 129: 2/4, 138: 1/2, 139: 1/2, 156: 2/4, 161: 1/2, 165: 1/2, 168: 1/2, 193: 1/2, 195: 1/2, 217: 1/2, 223: 1/2, 224: 2/4, 226: 1/2, 231: 1/2, 233: 1/2, 234: 1/4, 246: 1/2, 263: 1/4, 264: 2/4, 307: 2/2, 334: 1/2, 338: 1/2, 339: 3/4, 340: 1/2, 342: 1/2, 344: 1/2, 346: 2/2, 349: 2/4, 350: 2/2, 353: 1/2, 354: 2/2, 356: 1/2, 357: 2/2, 359: 1/2, 362: 1/2, 370: 3/4, 373: 1/2, 385: 1/4, 386: 2/4, 390: 3/6, 391: 4/4, 395: 4/6, 405: 2/4, 419: 1/4, 420: 2/6, 422: 1/2, 426: 1/2, 429: 1/2, 437: 1/2, 445: 1/2, 446: 6/12, 449: 1/2, 450: 1/2, 451: 4/8, 458: 1/2, 475: 1/2, 476: 1/2, 477: 1/2, 478: 1/2, 479: 1/2, 496: 2/4, 497: 1/2, 521: 1/6, 527: 1/6, 531: 1/6, 540: 1/6, 543: 1/6, 552: 1/2, 562: 1/4, 567: 1/4, 568: 2/4, 576: 1/4, 577: 1/4, 584: 2/4, 588: 1/2, 589: 1/2, 607: 2/8, 613: 2/6, 616: 2/4, 626: 1/2, 629: 1/2, 632: 1/2, 645: 1/6, 648: 2/4, 649: 3/6, 663: 2/2, 669: 2/2, 674: 2/2, 676: 2/2, 678: 6/6, 688: 1/2, 689: 1/2, 691: 2/2, 692: 2/2, 693: 2/2, 703: 2/4, 705: 1/2, 706: 1/2, 707: 2/4, 710: 1/2, 711: 2/4, 712: 1/2, 713: 1/2, 715: 3/6, 716: 2/2, 717: 2/2, 720: 1/2, 730: 1/2, 731: 1/2, 738: 1/2, 739: 1/2, 741: 4/8, 748: 1/2, 749: 2/4, 751: 2/6, 754: 4/8, 762: 1/2, 765: 1/2, 766: 1/2, 775: 1/2, 776: 1/2, 779: 1/2, 780: 1/2, 781: 1/2, 782: 1/2, 783: 1/2, 786: 2/4, 787: 1/4, 788: 1/2, 792: 1/2, 793: 1/2, 794: 1/2, 797: 1/2, 798: 1/2, 801: 1/2, 804: 1/2, 805: 2/4, 814: 3/10, 816: 7/8, 817: 3/4, 818: 4/4, 821: 1/2, 832: 1/2, 836: 1/2, 840: 1/2, 841: 2/6, 843: 3/6, 848: 4/8, 856: 2/4, 859: 1/2, 860: 1/2, 861: 1/2, 870: 1/2, 871: 1/2, 872: 2/4, 873: 3/8, 874: 2/4, 875: 2/2, 878: 2/4, 879: 2/2, 884: 3/6, 887: 1/2, 888: 1/4, 891: 1/2, 892: 2/4, 895: 1/2, 896: 2/4, 897: 1/2, 898: 1/2, 904: 3/6, 908: 1/2, 913: 1/2, 914: 3/6, 915: 1/2, 921: 1/2, 927: 2/10, 930: 1/6, 931: 1/6, 932: 1/4, 933: 2/4, 937: 3/6, 939: 1/4, 940: 2/4, 945: 1/2, 946: 1/2, 948: 1/2, 953: 1/2, 960: 1/2, 963: 1/2, 964: 2/2, 965: 2/2, 969: 1/2, 985: 1/2, 987: 1/2, 990: 2/2, 991: 2/2, 994: 2/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 305-309 | `tesseract::Median(std::vector<float, std::allocator<float> >*)` |
| 662-683 | `tesseract::HasLineLikeStrokes(tesseract::WERD_RES const&)` |

### `src/ccmain/linerec.cpp`

Lines: 77/167 (46.1%).

Unexecuted branches (line: unhit/total): 42: 2/2, 43: 2/2, 44: 2/2, 46: 4/4, 47: 2/2, 54: 8/8, 56: 2/2, 59: 2/2, 60: 2/2, 61: 2/2, 64: 2/2, 65: 4/4, 66: 2/2, 82: 6/6, 85: 2/2, 88: 2/2, 89: 8/8, 90: 2/2, 91: 2/2, 96: 2/2, 97: 6/6, 99: 6/6, 103: 2/2, 104: 4/4, 105: 2/2, 106: 4/4, 107: 2/2, 113: 2/2, 114: 2/2, 116: 2/2, 118: 2/2, 119: 2/2, 123: 8/8, 136: 2/2, 137: 2/2, 146: 2/2, 148: 2/2, 150: 2/2, 151: 2/2, 153: 2/2, 154: 2/2, 172: 1/2, 174: 1/2, 181: 1/4, 182: 1/2, 186: 1/2, 187: 1/2, 188: 1/2, 191: 1/2, 192: 2/4, 195: 1/2, 196: 2/4, 197: 1/2, 198: 1/2, 199: 1/2, 203: 1/2, 204: 1/2, 208: 1/2, 211: 1/2, 212: 1/2, 215: 1/2, 222: 1/2, 223: 1/2, 227: 4/6, 234: 1/2, 239: 2/4, 241: 1/2, 249: 1/2, 250: 1/2, 255: 1/2, 256: 1/2, 259: 1/2, 260: 1/2, 272: 1/2, 277: 1/2, 284: 1/2, 294: 1/2, 295: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 40-70 | `tesseract::Tesseract::TrainLineRecognizer(char const*, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&, tesseract::BLOCK_LIST*)` |
| 75-127 | `tesseract::Tesseract::TrainFromBoxes(std::vector<tesseract::TBOX, std::allocator<tesseract::TBOX> > const&, std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > > const&, tesseract::BLOCK_LIST*, tesseract::DocumentData*)` |
| 132-156 | `tesseract::Tesseract::GetLineData(tesseract::TBOX const&, std::vector<tesseract::TBOX, std::allocator<tesseract::TBOX> > const&, std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > > const&, int, int, tesseract::BLOCK const&)` |

### `src/ccmain/ltrresultiterator.cpp`

Lines: 82/280 (29.3%).

Unexecuted branches (line: unhit/total): 45: 1/2, 51: 2/6, 55: 1/2, 56: 1/2, 59: 1/2, 60: 1/2, 61: 2/4, 70: 2/2, 71: 2/2, 75: 4/4, 76: 2/2, 77: 2/2, 79: 2/2, 80: 2/2, 82: 2/2, 84: 2/2, 85: 4/4, 87: 4/4, 88: 2/2, 89: 2/2, 91: 6/6, 93: 1/2, 109: 1/2, 116: 3/6, 120: 1/2, 124: 1/2, 130: 2/2, 134: 2/2, 135: 6/6, 141: 1/2, 145: 1/2, 150: 1/2, 157: 2/2, 162: 1/2, 188: 1/2, 196: 1/2, 199: 1/2, 214: 1/2, 229: 3/6, 237: 1/2, 242: 1/4, 245: 1/4, 248: 2/4, 256: 6/6, 260: 6/6, 265: 2/2, 273: 6/6, 282: 6/6, 310: 2/2, 313: 6/6, 322: 4/4, 325: 4/4, 326: 2/2, 327: 2/2, 333: 2/2, 336: 4/4, 342: 2/2, 346: 2/2, 351: 2/2, 352: 2/2, 354: 2/2, 360: 2/2, 363: 2/2, 374: 8/8, 384: 8/8, 394: 8/8, 401: 2/2, 412: 6/6, 413: 4/4, 414: 2/2, 419: 2/2, 424: 6/6, 427: 6/6, 428: 4/4, 433: 6/6, 438: 2/2, 444: 8/8, 445: 4/4, 446: 2/2, 453: 2/2, 464: 8/8, 468: 2/2, 484: 8/8, 488: 2/2, 499: 6/6, 506: 2/2, 510: 2/2, 511: 2/2, 512: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 97-99 | `tesseract::LTRResultIterator::SetLineSeparator(char const*)` |
| 102-104 | `tesseract::LTRResultIterator::SetParagraphSeparator(char const*)` |
| 255-261 | `tesseract::LTRResultIterator::WordIsFromDictionary() const` |
| 264-269 | `tesseract::LTRResultIterator::BlanksBeforeWord() const` |
| 272-278 | `tesseract::LTRResultIterator::WordIsNumeric() const` |
| 281-284 | `tesseract::LTRResultIterator::HasBlamerInfo() const` |
| 298-300 | `tesseract::LTRResultIterator::GetBlamerDebug() const` |
| 304-306 | `tesseract::LTRResultIterator::GetBlamerMisadaptionDebug() const` |
| 309-317 | `tesseract::LTRResultIterator::HasTruthString() const` |
| 321-328 | `tesseract::LTRResultIterator::EquivalentToTruth(char const*) const` |
| 332-337 | `tesseract::LTRResultIterator::WordTruthUTF8Text() const` |
| 341-355 | `tesseract::LTRResultIterator::WordNormedUTF8Text() const` |
| 359-368 | `tesseract::LTRResultIterator::WordLattice(int*) const` |
| 373-378 | `tesseract::LTRResultIterator::SymbolIsSuperscript() const` |
| 383-388 | `tesseract::LTRResultIterator::SymbolIsSubscript() const` |
| 393-398 | `tesseract::LTRResultIterator::SymbolIsDropcap() const` |
| 400-436 | `tesseract::ChoiceIterator::ChoiceIterator(tesseract::LTRResultIterator const&)` |
| 437-439 | `tesseract::ChoiceIterator::~ChoiceIterator()` |
| 443-459 | `tesseract::ChoiceIterator::Next()` |
| 463-474 | `tesseract::ChoiceIterator::GetUTF8Text() const` |
| 482-494 | `tesseract::ChoiceIterator::Confidence() const` |
| 497-503 | `tesseract::ChoiceIterator::Timesteps() const` |
| 505-517 | `tesseract::ChoiceIterator::filterSpaces()` |

### `src/ccmain/mutableiterator.cpp`

Lines: 1/1 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/ccmain/mutableiterator.h`

Lines: 5/5 (100.0%).

Unexecuted branches (line: unhit/total): 49: 2/4

Unexecuted functions:

None.

### `src/ccmain/output.cpp`

Lines: 0/197 (0.0%).

Unexecuted branches (line: unhit/total): 48: 2/2, 51: 2/2, 52: 2/2, 55: 2/2, 56: 2/2, 60: 6/6, 65: 6/6, 68: 2/2, 73: 2/2, 107: 4/4, 109: 8/8, 111: 4/4, 112: 2/2, 113: 4/4, 114: 4/4, 115: 8/8, 116: 2/2, 121: 6/6, 122: 2/2, 130: 8/8, 136: 2/2, 145: 2/2, 152: 4/4, 153: 8/8, 154: 6/6, 160: 8/8, 163: 6/6, 164: 2/2, 169: 2/2, 175: 2/2, 176: 2/2, 181: 6/6, 182: 4/4, 185: 8/8, 186: 2/2, 188: 2/2, 189: 2/2, 194: 2/2, 196: 2/2, 197: 6/6, 224: 4/4, 227: 6/6, 230: 2/2, 233: 2/2, 234: 2/2, 244: 2/2, 254: 6/6, 258: 6/6, 276: 2/2, 285: 2/2, 286: 2/2, 287: 2/2, 294: 2/2, 300: 6/6, 302: 2/2, 303: 6/6, 311: 2/2, 315: 6/6, 317: 2/2, 318: 6/6, 324: 2/2, 325: 2/2, 326: 2/2, 329: 2/2, 332: 2/2, 338: 2/2, 342: 6/6, 343: 2/2, 344: 2/2, 345: 4/4, 346: 2/2, 350: 6/6, 358: 4/4, 359: 2/2, 360: 2/2, 361: 2/2, 362: 6/6, 363: 2/2, 364: 2/2, 365: 2/2, 375: 2/2, 376: 2/2, 385: 2/2, 386: 4/4, 387: 2/2, 397: 4/4, 401: 10/10, 405: 2/2, 406: 2/2, 408: 10/10, 410: 6/6, 411: 4/4, 413: 6/6, 414: 4/4, 415: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 39-85 | `tesseract::Tesseract::output_pass(tesseract::PAGE_RES_IT&, tesseract::TBOX const*)` |
| 99-203 | `tesseract::Tesseract::write_results(tesseract::PAGE_RES_IT&, char, bool)` |
| 212-245 | `tesseract::determine_newline_type(tesseract::WERD*, tesseract::BLOCK*, tesseract::WERD*, tesseract::BLOCK*)` |
| 252-263 | `tesseract::Tesseract::get_rep_char(tesseract::WERD_RES*)` |
| 275-371 | `tesseract::Tesseract::set_unlv_suspects(tesseract::WERD_RES*)` |
| 373-381 | `tesseract::Tesseract::count_alphas(tesseract::WERD_CHOICE const&)` |
| 383-392 | `tesseract::Tesseract::count_alphanums(tesseract::WERD_CHOICE const&)` |
| 394-422 | `tesseract::Tesseract::acceptable_number_string(char const*, char const*)` |

### `src/ccmain/pageiterator.cpp`

Lines: 247/398 (62.1%).

Unexecuted branches (line: unhit/total): 47: 3/4, 52: 1/2, 53: 1/2, 91: 1/2, 98: 4/6, 99: 1/4, 111: 1/2, 115: 1/2, 118: 1/2, 121: 2/6, 122: 1/2, 124: 1/2, 126: 1/2, 128: 1/2, 133: 2/2, 134: 2/2, 157: 1/2, 160: 1/2, 164: 1/6, 181: 1/2, 205: 1/2, 208: 2/6, 210: 4/4, 212: 1/4, 231: 4/4, 240: 2/2, 241: 2/2, 242: 4/4, 245: 2/2, 247: 4/4, 262: 2/2, 265: 2/2, 268: 2/2, 296: 2/4, 301: 1/6, 304: 1/2, 315: 1/2, 319: 1/2, 322: 1/2, 325: 2/2, 329: 1/2, 330: 1/2, 333: 1/4, 334: 2/8, 336: 1/2, 338: 1/4, 340: 1/4, 341: 1/2, 345: 1/2, 346: 1/2, 368: 1/2, 388: 4/6, 391: 1/4, 400: 3/6, 412: 6/6, 415: 2/2, 421: 2/2, 422: 2/2, 423: 2/2, 424: 2/2, 425: 4/4, 427: 6/6, 428: 2/2, 434: 2/2, 463: 4/4, 466: 6/6, 467: 4/4, 468: 2/2, 470: 2/2, 471: 2/2, 472: 2/2, 473: 4/4, 476: 2/2, 478: 2/2, 480: 6/6, 483: 2/2, 502: 4/4, 505: 2/2, 506: 2/2, 514: 2/2, 515: 2/2, 516: 2/2, 517: 4/4, 520: 2/2, 523: 2/2, 524: 2/2, 525: 2/2, 526: 2/2, 527: 2/2, 530: 2/2, 531: 2/2, 533: 2/2, 534: 2/2, 535: 2/2, 547: 1/2, 552: 2/6, 555: 1/2, 557: 1/2, 559: 1/2, 560: 1/2, 581: 1/2, 593: 1/2, 594: 1/2, 596: 1/2, 597: 1/2, 602: 2/2, 637: 8/8, 638: 2/2, 662: 1/2, 666: 1/2, 667: 1/2, 673: 1/2, 678: 1/2, 683: 2/2, 685: 2/2, 686: 4/4, 691: 1/2, 698: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 51-54 | `tesseract::PageIterator::~PageIterator()` |
| 132-136 | `tesseract::PageIterator::IsWithinFirstTextlineOfParagraph() const` |
| 229-252 | `tesseract::PageIterator::IsAtFinalElement(tesseract::PageIteratorLevel, tesseract::PageIteratorLevel) const` |
| 260-272 | `tesseract::PageIterator::Cmp(tesseract::PageIterator const&) const` |
| 411-437 | `tesseract::PageIterator::BlockPolygon() const` |
| 461-486 | `tesseract::PageIterator::GetBinaryImage(tesseract::PageIteratorLevel) const` |
| 499-538 | `tesseract::PageIterator::GetImage(tesseract::PageIteratorLevel, int, Pix*, int*, int*) const` |
| 628-647 | `tesseract::PageIterator::ParagraphInfo(tesseract::ParagraphJustification*, bool*, bool*, int*) const` |
| 697-704 | `tesseract::PageIterator::SetWordBlamerBundle(tesseract::BlamerBundle*)` |

### `src/ccmain/pagesegmain.cpp`

Lines: 101/157 (64.3%).

Unexecuted branches (line: unhit/total): 62: 2/2, 63: 2/2, 64: 2/2, 65: 2/2, 66: 2/2, 67: 2/2, 68: 2/2, 70: 2/2, 74: 2/2, 75: 2/2, 76: 2/2, 77: 2/2, 79: 2/2, 80: 4/4, 83: 2/2, 85: 2/2, 86: 2/2, 91: 2/2, 92: 2/2, 103: 3/4, 104: 1/2, 105: 1/2, 109: 2/8, 110: 1/2, 112: 1/2, 113: 1/2, 115: 1/2, 117: 1/2, 120: 1/2, 121: 4/6, 123: 1/2, 137: 1/8, 140: 2/4, 142: 1/2, 150: 1/2, 151: 2/2, 152: 2/2, 153: 2/2, 159: 1/2, 164: 1/2, 165: 2/2, 172: 1/2, 173: 1/4, 209: 2/4, 213: 1/2, 214: 1/2, 216: 1/2, 219: 2/2, 226: 1/2, 229: 1/2, 230: 1/2, 232: 1/2, 234: 1/2, 235: 1/2, 236: 1/2, 240: 1/2, 241: 1/2, 243: 1/2, 251: 2/2, 252: 2/2, 254: 4/4, 282: 3/4, 283: 1/2, 284: 2/2, 289: 1/4, 290: 1/2, 292: 1/2, 294: 1/2, 297: 1/2, 298: 2/2, 301: 1/2, 302: 1/2, 304: 2/2, 305: 2/2, 307: 2/2, 309: 2/2, 310: 2/2, 313: 1/2, 317: 1/2, 319: 1/2, 322: 3/4, 327: 1/2, 330: 4/4, 332: 2/2, 336: 1/2, 337: 2/2, 340: 2/4, 342: 1/2, 357: 2/4, 358: 2/8, 359: 1/2, 416: 1/2, 417: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 61-94 | `tesseract::RemoveEnclosingCircle(tesseract::Image)` |
| 249-257 | `tesseract::AddAllScriptsConverted(tesseract::UNICHARSET const&, tesseract::UNICHARSET const&, std::vector<int, std::allocator<int> >*)` |

### `src/ccmain/pagewalk.cpp`

Lines: 0/6 (0.0%).

Unexecuted branches (line: unhit/total): 33: 6/6, 35: 4/4, 36: 6/6

Unexecuted functions:

| Lines | Function |
|---:|---|
| 30-41 | `tesseract::Tesseract::process_selected_words(tesseract::PAGE_RES*, tesseract::TBOX&, bool (tesseract::Tesseract::*)(tesseract::PAGE_RES_IT*))` |

### `src/ccmain/paragraphs.cpp`

Lines: 1016/1375 (73.9%).

Unexecuted branches (line: unhit/total): 77: 4/8, 83: 1/2, 97: 2/2, 99: 2/2, 101: 2/2, 102: 2/2, 106: 2/2, 107: 2/2, 109: 2/2, 117: 2/2, 118: 2/2, 119: 8/8, 122: 2/2, 123: 2/2, 124: 2/2, 125: 2/2, 127: 2/2, 129: 2/2, 134: 2/2, 135: 8/8, 144: 2/2, 145: 4/4, 146: 4/4, 147: 4/4, 148: 4/4, 149: 4/4, 150: 2/2, 151: 4/4, 153: 2/2, 154: 2/2, 157: 2/2, 158: 2/2, 159: 4/4, 160: 12/12, 161: 4/4, 162: 4/4, 163: 4/4, 164: 12/12, 165: 4/4, 166: 4/4, 167: 4/4, 168: 2/2, 169: 4/4, 171: 2/2, 173: 2/2, 175: 2/2, 176: 4/4, 182: 1/2, 193: 2/2, 202: 8/8, 206: 1/8, 219: 4/4, 226: 6/6, 233: 4/4, 251: 4/4, 255: 2/2, 259: 2/2, 262: 2/2, 271: 2/2, 280: 1/4, 284: 4/4, 291: 4/8, 294: 3/6, 357: 1/2, 360: 1/2, 384: 2/10, 391: 1/6, 392: 1/2, 396: 1/2, 398: 1/2, 401: 1/2, 410: 1/2, 420: 1/4, 420: 1/4, 420: 2/4, 437: 4/8, 442: 2/4, 456: 2/2, 461: 2/2, 464: 2/2, 467: 4/4, 483: 4/8, 488: 2/4, 498: 2/2, 503: 6/6, 524: 2/2, 526: 4/4, 527: 2/2, 530: 2/2, 531: 2/2, 534: 2/2, 535: 2/2, 537: 2/2, 538: 4/4, 539: 2/2, 540: 2/2, 541: 2/2, 542: 2/2, 546: 2/2, 547: 2/2, 550: 2/2, 568: 1/3, 576: 2/2, 580: 1/4, 596: 1/3, 604: 2/2, 608: 1/4, 616: 3/4, 619: 3/4, 620: 1/2, 626: 3/4, 629: 3/4, 630: 1/2, 635: 1/2, 636: 1/2, 638: 1/2, 643: 1/2, 644: 1/2, 646: 1/2, 653: 1/2, 661: 1/2, 669: 1/2, 675: 1/6, 690: 2/2, 693: 2/2, 694: 2/2, 695: 2/2, 747: 1/2, 756: 2/4, 765: 1/2, 766: 1/2, 768: 1/2, 769: 1/2, 797: 1/2, 798: 1/2, 801: 1/2, 802: 1/2, 813: 1/4, 814: 1/2, 815: 2/2, 816: 2/2, 820: 1/2, 821: 1/2, 825: 2/6, 827: 2/2, 828: 6/6, 832: 6/6, 833: 2/2, 836: 2/6, 838: 2/2, 839: 6/6, 843: 6/6, 844: 2/2, 870: 1/2, 878: 1/4, 880: 2/4, 884: 1/2, 916: 1/2, 917: 1/2, 918: 1/2, 919: 6/6, 920: 4/4, 921: 4/4, 978: 1/2, 1069: 1/2, 1075: 1/2, 1079: 2/2, 1089: 1/2, 1101: 1/2, 1140: 1/4, 1143: 1/2, 1144: 2/2, 1145: 2/2, 1146: 2/2, 1148: 1/2, 1150: 1/2, 1152: 1/2, 1156: 1/2, 1160: 1/2, 1174: 1/2, 1176: 2/2, 1192: 1/4, 1201: 6/8, 1210: 1/6, 1213: 3/4, 1214: 1/2, 1219: 1/2, 1220: 2/2, 1221: 2/2, 1223: 2/2, 1225: 2/2, 1226: 2/2, 1236: 1/2, 1245: 1/2, 1246: 3/6, 1247: 1/2, 1257: 1/6, 1266: 1/2, 1273: 1/4, 1277: 1/2, 1278: 1/2, 1279: 1/2, 1287: 3/10, 1288: 1/2, 1290: 1/2, 1304: 2/2, 1305: 8/8, 1314: 1/2, 1315: 1/2, 1322: 2/2, 1323: 2/2, 1333: 1/2, 1336: 1/4, 1342: 1/2, 1345: 1/4, 1351: 2/4, 1357: 1/2, 1370: 2/4, 1375: 1/2, 1381: 1/2, 1384: 1/2, 1389: 1/2, 1390: 2/2, 1393: 1/2, 1398: 2/10, 1402: 1/2, 1419: 1/2, 1430: 1/3, 1448: 1/8, 1451: 1/2, 1465: 1/2, 1472: 1/2, 1473: 1/2, 1475: 2/2, 1478: 1/4, 1479: 1/2, 1491: 1/2, 1493: 1/4, 1494: 1/2, 1515: 1/2, 1517: 1/2, 1560: 1/10, 1570: 1/6, 1574: 2/8, 1575: 1/2, 1614: 2/4, 1624: 1/2, 1630: 1/2, 1631: 1/2, 1634: 1/2, 1637: 1/2, 1638: 1/2, 1640: 1/2, 1641: 1/2, 1655: 1/2, 1659: 2/4, 1661: 2/4, 1662: 1/2, 1665: 1/2, 1669: 1/2, 1672: 1/2, 1680: 2/4, 1684: 1/2, 1688: 1/2, 1695: 1/2, 1705: 2/4, 1715: 1/2, 1722: 1/2, 1725: 4/4, 1732: 1/2, 1751: 2/4, 1764: 3/6, 1765: 2/2, 1778: 1/2, 1802: 3/4, 1803: 1/4, 1809: 2/4, 1816: 2/4, 1830: 3/8, 1833: 7/8, 1850: 1/2, 1851: 4/6, 1852: 2/2, 1853: 2/2, 1861: 2/2, 1864: 2/2, 1867: 2/2, 1868: 2/2, 1893: 1/2, 1916: 1/2, 1917: 1/6, 1927: 1/2, 1937: 1/2, 1951: 1/2, 1956: 1/2, 1957: 1/8, 1975: 1/2, 1977: 1/4, 1983: 1/2, 1985: 1/4, 1986: 5/6, 1994: 1/4, 2001: 2/4, 2006: 1/2, 2016: 1/2, 2017: 2/2, 2020: 1/2, 2023: 1/2, 2025: 1/2, 2042: 1/4, 2046: 1/2, 2047: 2/2, 2048: 2/2, 2049: 2/2, 2052: 1/2, 2053: 1/2, 2055: 1/2, 2058: 1/2, 2060: 1/2, 2065: 1/2, 2066: 1/2, 2072: 4/6, 2073: 2/2, 2075: 2/2, 2094: 1/2, 2097: 1/4, 2103: 1/8, 2106: 4/8, 2114: 4/6, 2121: 1/2, 2122: 3/6, 2123: 5/6, 2130: 1/2, 2133: 1/2, 2135: 2/2, 2141: 1/2, 2144: 1/2, 2155: 1/2, 2156: 2/2, 2159: 2/2, 2188: 1/2, 2190: 1/2, 2191: 1/2, 2196: 1/2, 2197: 1/5, 2214: 1/2, 2215: 1/5, 2229: 5/6, 2250: 1/2, 2251: 1/2, 2257: 1/2, 2258: 1/2, 2267: 1/6, 2273: 1/2, 2280: 1/2, 2295: 1/2, 2296: 1/2, 2301: 4/6, 2309: 1/2, 2330: 1/2, 2333: 1/2, 2343: 1/2, 2345: 1/2, 2348: 1/2, 2355: 1/2, 2362: 1/2, 2365: 1/4, 2368: 1/2, 2373: 1/2, 2379: 1/2, 2381: 1/2, 2385: 1/2, 2387: 1/2, 2391: 1/2, 2398: 1/2, 2401: 1/2, 2403: 1/2, 2406: 1/2, 2414: 2/2, 2415: 4/4, 2418: 2/2, 2419: 2/2, 2420: 2/2, 2422: 2/2, 2423: 6/6, 2424: 4/4, 2425: 2/2, 2426: 2/2, 2429: 10/10, 2431: 2/2, 2436: 2/2, 2437: 2/2, 2439: 2/2, 2443: 2/2, 2450: 2/2, 2451: 2/2, 2454: 2/2, 2459: 2/2, 2460: 2/2, 2462: 2/2, 2463: 2/2, 2465: 2/2, 2466: 2/2, 2468: 4/4, 2473: 1/2, 2502: 1/2, 2503: 2/2, 2506: 1/2, 2507: 1/2, 2517: 1/2, 2520: 1/2, 2530: 1/2, 2536: 4/8, 2537: 1/2, 2538: 1/4, 2539: 1/4, 2540: 2/4, 2544: 1/2, 2549: 1/2, 2551: 2/4, 2552: 2/4, 2553: 1/2, 2554: 1/2, 2555: 1/2, 2558: 1/2, 2570: 1/4, 2574: 1/2, 2579: 1/2, 2580: 2/4, 2586: 1/2, 2590: 1/2, 2592: 1/2, 2593: 3/10, 2597: 1/2, 2619: 1/2, 2621: 1/2, 2622: 1/2, 2626: 1/2, 2628: 1/2, 2629: 2/2, 2632: 1/2, 2634: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 95-131 | `tesseract::PrintTable(std::vector<std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > >, std::allocator<std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > > > > const&, char const*)` |
| 133-138 | `tesseract::RtlEmbed(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&, bool)` |
| 141-178 | `tesseract::PrintDetectorState(tesseract::ParagraphTheory const&, std::vector<tesseract::RowScratchRegisters, std::allocator<tesseract::RowScratchRegisters> > const&)` |
| 190-197 | `tesseract::PrintRowRange(std::vector<tesseract::RowScratchRegisters, std::allocator<tesseract::RowScratchRegisters> > const&, int, int)` |
| 201-203 | `tesseract::IsLatinLetter(int)` |
| 209-211 | `tesseract::IsOpeningPunct(int)` |
| 213-215 | `tesseract::IsTerminalPunct(int)` |
| 218-223 | `tesseract::SkipChars(char const*, char const*)` |
| 225-230 | `tesseract::SkipChars(char const*, bool (*)(int))` |
| 232-237 | `tesseract::SkipOne(char const*, char const*)` |
| 242-276 | `tesseract::LikelyListNumeral(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&)` |
| 283-285 | `tesseract::AsciiLikelyListItem(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&)` |
| 511-514 | `tesseract::RowScratchRegisters::AppendDebugHeaderFields(std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > >&)` |
| 516-551 | `tesseract::RowScratchRegisters::AppendDebugInfo(tesseract::ParagraphTheory const&, std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > >&) const` |
| 689-698 | `tesseract::RowScratchRegisters::DiscardNonMatchingHypotheses(std::vector<tesseract::ParagraphModel const*, std::allocator<tesseract::ParagraphModel const*> > const&)` |
| 973-975 | `tesseract::GeometricClassifierState::PrintRows() const` |
| 1302-1310 | `tesseract::ParagraphTheory::Fits(std::vector<tesseract::RowScratchRegisters, std::allocator<tesseract::RowScratchRegisters> > const*, int, int) const` |
| 1320-1329 | `tesseract::ParagraphTheory::IndexOf(tesseract::ParagraphModel const*) const` |
| 1859-1873 | `tesseract::RowsFitModel(std::vector<tesseract::RowScratchRegisters, std::allocator<tesseract::RowScratchRegisters> > const*, int, int, tesseract::ParagraphModel const*)` |
| 2411-2468 | `tesseract::InitializeTextAndBoxesPreRecognition(tesseract::MutableIterator const&, tesseract::RowInfo*)` |

### `src/ccmain/paragraphs_internal.h`

Lines: 23/29 (79.3%).

Unexecuted branches (line: unhit/total): 82: 1/4, 144: 1/3, 150: 2/2, 156: 1/3, 162: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 199-201 | `tesseract::ParagraphTheory::models() const` |

### `src/ccmain/pgedit.cpp`

Lines: 0/13 (0.0%).

Unexecuted branches (line: unhit/total): 877: 2/2, 886: 8/8

Unexecuted functions:

| Lines | Function |
|---:|---|
| 876-891 | `tesseract::Tesseract::word_dumper(tesseract::PAGE_RES_IT*)` |

### `src/ccmain/reject.cpp`

Lines: 0/4 (0.0%).

Unexecuted branches (line: unhit/total): 33: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 30-34 | `tesseract::Tesseract::safe_dict_word(tesseract::WERD_RES const*)` |

### `src/ccmain/resultiterator.cpp`

Lines: 333/489 (68.1%).

Unexecuted branches (line: unhit/total): 42: 1/2, 43: 1/2, 47: 1/2, 48: 1/2, 52: 3/4, 63: 1/2, 64: 2/4, 65: 2/2, 89: 1/2, 90: 1/2, 93: 1/4, 94: 3/12, 96: 1/2, 99: 1/4, 108: 2/10, 110: 1/2, 111: 1/2, 113: 2/10, 125: 2/4, 128: 1/6, 131: 1/2, 149: 1/2, 151: 2/4, 155: 4/6, 156: 4/4, 163: 1/2, 165: 6/6, 168: 6/6, 170: 2/2, 175: 6/6, 178: 6/6, 180: 2/2, 191: 1/4, 194: 1/2, 196: 4/4, 198: 4/4, 218: 1/2, 223: 4/6, 227: 1/2, 232: 3/4, 236: 2/2, 237: 5/5, 239: 2/2, 242: 2/2, 245: 2/2, 248: 2/2, 251: 2/2, 261: 1/2, 269: 1/2, 273: 1/2, 274: 1/4, 275: 1/2, 277: 1/4, 281: 2/4, 282: 2/10, 285: 1/2, 292: 1/2, 314: 1/2, 316: 6/6, 319: 6/6, 323: 6/6, 324: 2/2, 329: 2/2, 330: 2/2, 331: 2/2, 341: 1/2, 343: 6/6, 346: 2/2, 349: 6/6, 353: 2/2, 354: 2/2, 355: 2/2, 357: 2/2, 358: 2/2, 361: 1/2, 362: 1/2, 363: 2/2, 372: 1/2, 373: 1/2, 374: 1/4, 376: 1/2, 382: 1/2, 383: 2/2, 387: 1/2, 388: 1/6, 391: 1/2, 395: 1/2, 399: 1/2, 400: 1/4, 404: 1/2, 408: 1/2, 409: 1/4, 413: 1/2, 423: 1/2, 424: 1/2, 426: 1/2, 432: 1/2, 437: 2/6, 440: 1/2, 441: 4/4, 442: 1/2, 443: 2/2, 444: 2/2, 446: 2/2, 449: 1/2, 453: 1/4, 454: 1/2, 456: 1/2, 459: 2/6, 460: 2/2, 462: 2/2, 466: 1/2, 474: 1/2, 476: 1/2, 491: 1/4, 508: 1/2, 510: 1/6, 516: 1/2, 525: 1/2, 526: 2/2, 529: 1/2, 530: 1/2, 532: 2/6, 538: 2/6, 539: 2/2, 542: 2/2, 548: 2/4, 549: 2/2, 551: 1/2, 553: 1/2, 555: 1/2, 559: 2/4, 560: 2/2, 563: 1/2, 574: 1/2, 577: 1/2, 581: 1/2, 586: 1/2, 588: 1/2, 590: 1/4, 596: 1/2, 606: 1/2, 610: 2/2, 620: 2/4, 629: 1/2, 630: 1/2, 631: 1/4, 636: 1/4, 645: 2/2, 648: 2/2, 656: 1/2, 660: 3/6, 662: 2/2, 664: 2/2, 665: 8/8, 668: 1/2, 671: 1/2, 672: 1/2, 673: 1/2, 676: 2/2, 679: 2/2, 682: 1/2, 686: 1/2, 687: 4/4, 689: 1/2, 690: 1/2, 693: 1/2, 694: 1/4, 695: 1/2, 699: 1/2, 703: 2/2, 712: 2/2, 720: 1/2, 723: 1/2, 727: 1/2, 728: 4/4, 732: 1/2, 734: 2/4, 736: 1/2, 740: 1/2, 744: 1/2, 747: 2/2, 748: 2/2, 750: 2/2, 751: 2/2, 752: 2/2, 754: 2/2, 755: 2/2, 756: 2/2, 758: 2/2, 764: 2/4, 768: 1/2, 774: 1/2, 778: 1/2, 789: 1/2, 790: 1/2, 791: 1/2, 792: 2/4, 796: 1/2, 797: 1/8, 798: 1/2, 804: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 235-256 | `tesseract::PrintScriptDirs(std::vector<tesseract::StrongScriptDirection, std::allocator<tesseract::StrongScriptDirection> > const&)` |
| 479-485 | `tesseract::ResultIterator::Begin()` |
| 644-649 | `tesseract::ResultIterator::BlanksBeforeWord() const` |
| 702-708 | `tesseract::ResultIterator::GetRawLSTMTimesteps() const` |
| 710-717 | `tesseract::ResultIterator::GetBestLSTMSymbolChoices() const` |

### `src/ccmain/tessedit.cpp`

Lines: 102/143 (71.3%).

Unexecuted branches (line: unhit/total): 48: 1/2, 49: 1/2, 50: 1/2, 52: 2/4, 53: 2/2, 55: 1/2, 56: 1/2, 57: 1/2, 58: 2/4, 59: 2/2, 61: 1/2, 64: 1/2, 83: 8/12, 84: 1/2, 85: 1/2, 86: 1/2, 89: 1/2, 90: 4/8, 91: 2/2, 92: 2/2, 114: 1/2, 115: 1/4, 116: 1/2, 120: 1/2, 125: 1/2, 130: 2/4, 132: 2/4, 134: 2/2, 139: 1/2, 140: 2/2, 141: 2/2, 142: 2/2, 143: 2/2, 145: 2/2, 158: 1/2, 166: 1/2, 171: 1/2, 172: 5/8, 173: 9/14, 174: 2/2, 176: 2/2, 184: 2/2, 197: 1/2, 199: 1/2, 210: 1/2, 211: 2/2, 214: 1/2, 225: 1/2, 226: 1/2, 270: 1/2, 271: 2/2, 285: 1/2, 290: 1/2, 292: 2/2, 297: 1/2, 301: 1/2, 308: 3/4, 311: 1/2, 312: 1/2, 313: 1/2, 315: 1/2, 317: 1/2, 318: 1/2, 338: 1/2, 340: 1/2, 341: 2/2, 345: 1/2, 356: 1/2, 359: 1/2, 362: 6/6, 363: 2/2, 366: 2/4, 370: 1/2, 372: 1/2, 373: 1/2, 374: 2/2, 376: 1/2, 381: 2/2, 382: 2/2, 383: 2/2, 385: 2/2, 387: 2/2, 393: 4/6, 394: 2/2, 440: 1/2, 444: 1/2, 450: 3/6

Unexecuted functions:

None.

### `src/ccmain/tesseractclass.cpp`

Lines: 282/302 (93.4%).

Unexecuted branches (line: unhit/total): 54: 1/2, 56: 1/2, 58: 1/2, 60: 1/2, 62: 1/2, 64: 1/2, 67: 1/2, 71: 1/2, 77: 1/2, 84: 1/2, 89: 1/2, 92: 1/2, 97: 1/2, 102: 1/2, 107: 1/2, 113: 1/2, 119: 1/2, 124: 1/2, 126: 1/2, 127: 1/2, 129: 1/2, 131: 1/2, 135: 1/2, 139: 1/2, 141: 1/2, 145: 1/2, 146: 1/2, 147: 1/2, 148: 1/2, 154: 1/2, 159: 1/2, 164: 1/2, 165: 1/2, 166: 1/2, 167: 1/2, 168: 1/2, 170: 1/2, 171: 1/2, 173: 1/2, 174: 1/2, 175: 1/2, 176: 1/2, 178: 1/2, 180: 1/2, 182: 1/2, 186: 1/2, 191: 1/2, 195: 1/2, 199: 1/2, 202: 1/2, 204: 1/2, 205: 1/2, 206: 1/2, 207: 1/2, 208: 1/2, 209: 1/2, 210: 1/2, 211: 1/2, 212: 1/2, 214: 1/2, 215: 1/2, 216: 1/2, 218: 1/2, 220: 1/2, 221: 1/2, 222: 1/2, 223: 1/2, 224: 1/2, 225: 1/2, 226: 1/2, 230: 1/2, 231: 1/2, 232: 1/2, 233: 1/2, 235: 1/2, 236: 1/2, 238: 1/2, 240: 1/2, 242: 1/2, 246: 1/2, 248: 1/2, 250: 1/2, 252: 1/2, 254: 1/2, 256: 1/2, 258: 1/2, 260: 1/2, 261: 1/2, 262: 1/2, 264: 1/2, 265: 1/2, 266: 1/2, 267: 1/2, 268: 1/2, 270: 1/2, 271: 1/2, 272: 1/2, 273: 1/2, 274: 1/2, 275: 1/2, 276: 1/2, 277: 1/2, 278: 1/2, 279: 1/2, 280: 1/2, 281: 1/2, 282: 1/2, 283: 1/2, 284: 1/2, 285: 1/2, 286: 1/2, 287: 1/2, 288: 1/2, 289: 1/2, 290: 1/2, 292: 1/2, 293: 1/2, 295: 1/2, 297: 1/2, 298: 1/2, 299: 1/2, 300: 1/2, 301: 1/2, 302: 1/2, 303: 1/2, 304: 1/2, 305: 1/2, 307: 1/2, 308: 1/2, 309: 1/2, 315: 1/2, 321: 1/2, 326: 1/2, 331: 1/2, 336: 1/2, 338: 1/2, 339: 1/2, 340: 1/2, 341: 1/2, 342: 1/2, 343: 1/2, 344: 1/2, 345: 1/2, 346: 1/2, 348: 1/2, 349: 1/2, 351: 1/2, 352: 1/2, 354: 1/2, 355: 1/2, 356: 1/2, 358: 1/2, 359: 1/2, 360: 1/2, 361: 1/2, 362: 1/2, 363: 1/2, 364: 1/2, 365: 1/2, 366: 1/2, 368: 1/2, 370: 1/2, 371: 1/2, 372: 1/2, 373: 1/2, 374: 1/2, 375: 1/2, 376: 1/2, 377: 1/2, 378: 1/2, 379: 1/2, 380: 1/2, 381: 1/2, 382: 1/2, 383: 1/2, 384: 1/2, 385: 1/2, 386: 1/2, 387: 1/2, 388: 1/2, 389: 1/2, 391: 1/2, 392: 1/2, 393: 1/2, 394: 1/2, 395: 1/2, 397: 1/2, 401: 1/2, 403: 1/2, 404: 1/2, 405: 1/2, 410: 1/2, 412: 1/2, 420: 1/2, 421: 1/2, 423: 1/2, 427: 1/2, 429: 1/2, 430: 1/2, 432: 1/2, 434: 1/2, 442: 1/2, 447: 1/2, 450: 1/2, 456: 1/2, 467: 1/2, 478: 2/4, 484: 1/2, 485: 2/2, 487: 1/2, 492: 3/6, 493: 3/6, 501: 1/2, 502: 1/2, 503: 1/2, 504: 1/2, 505: 1/2, 506: 1/2, 510: 1/2, 511: 1/2, 512: 2/2, 536: 2/2, 537: 4/4, 546: 1/2, 553: 1/2, 554: 2/2, 557: 2/2, 559: 2/2, 573: 1/2, 576: 2/2, 579: 2/2, 580: 2/2, 587: 3/4, 589: 1/2, 602: 1/2, 605: 2/2, 615: 3/4, 617: 1/2, 622: 3/6, 623: 1/2, 624: 1/2, 625: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 534-539 | `tesseract::Tesseract::ResetDocumentDictionary()` |

### `src/ccmain/tesseractclass.h`

Lines: 57/78 (73.1%).

Unexecuted branches (line: unhit/total): 229: 1/2, 230: 6/6, 242: 1/2, 244: 2/2, 292: 2/2, 295: 2/2, 296: 2/2, 304: 1/2, 307: 2/2, 308: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 202-204 | `tesseract::Tesseract::gradient() const` |
| 284-286 | `tesseract::Tesseract::num_sub_langs() const` |
| 287-289 | `tesseract::Tesseract::get_sub_lang(int) const` |
| 291-301 | `tesseract::Tesseract::AnyTessLang() const` |

### `src/ccmain/thresholder.cpp`

Lines: 131/223 (58.7%).

Unexecuted branches (line: unhit/total): 75: 2/2, 78: 4/4, 79: 2/2, 80: 2/2, 81: 5/5, 83: 2/2, 84: 2/2, 85: 2/2, 96: 2/2, 97: 2/2, 105: 2/2, 106: 2/2, 116: 2/2, 117: 2/2, 125: 2/2, 127: 2/2, 128: 2/2, 138: 1/2, 139: 1/2, 164: 1/2, 165: 2/2, 169: 1/2, 174: 1/2, 175: 1/2, 178: 2/2, 180: 1/2, 182: 1/2, 184: 1/2, 186: 1/2, 187: 1/2, 198: 2/4, 199: 2/2, 200: 4/4, 203: 1/2, 206: 1/2, 207: 1/2, 208: 1/2, 209: 2/4, 212: 2/2, 217: 2/2, 220: 2/2, 221: 2/2, 222: 2/2, 225: 6/6, 231: 2/2, 234: 2/2, 244: 2/2, 247: 2/2, 252: 2/2, 255: 2/2, 256: 2/2, 259: 2/2, 265: 2/2, 271: 2/2, 278: 2/2, 280: 2/2, 281: 2/2, 284: 2/2, 292: 2/2, 300: 2/4, 301: 2/2, 308: 1/2, 309: 1/2, 310: 1/2, 315: 1/4, 316: 1/2, 317: 1/2, 320: 2/2, 324: 1/2, 326: 1/2, 339: 1/2, 342: 1/2, 343: 1/2, 344: 1/2, 347: 1/2, 348: 1/2, 349: 1/2, 351: 1/2, 366: 1/2, 371: 2/2, 372: 2/2, 373: 2/2, 383: 1/2, 384: 1/2, 385: 1/8, 386: 1/2, 387: 2/2, 388: 2/2, 391: 1/2, 392: 1/2, 403: 1/2, 405: 1/2, 414: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 72-129 | `tesseract::ImageThresholder::SetImage(unsigned char const*, int, int, int, int)` |

### `src/ccmain/thresholder.h`

Lines: 13/17 (76.5%).

Unexecuted branches (line: unhit/total): 167: 3/6, 168: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 96-99 | `tesseract::ImageThresholder::SetSourceYResolution(int)` |

### `src/ccmain/werdit.cpp`

Lines: 0/22 (0.0%).

Unexecuted branches (line: unhit/total): 39: 2/2, 41: 2/2, 43: 4/4, 45: 4/4, 46: 2/2, 47: 6/6, 49: 4/4, 50: 4/4, 53: 2/2, 54: 6/6, 55: 2/2, 56: 6/6, 57: 6/6, 58: 2/2, 60: 4/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 38-66 | `tesseract::make_pseudo_word(tesseract::PAGE_RES*, tesseract::TBOX const&)` |

### `src/ccstruct/blamer.cpp`

Lines: 0/337 (0.0%).

Unexecuted branches (line: unhit/total): 68: 2/2, 73: 2/2, 75: 2/2, 76: 2/2, 77: 2/2, 79: 2/2, 80: 2/2, 82: 2/2, 90: 2/2, 91: 2/2, 92: 2/2, 93: 2/2, 94: 2/2, 99: 2/2, 100: 2/2, 101: 2/2, 103: 2/2, 117: 2/2, 122: 2/2, 123: 2/2, 125: 2/2, 131: 2/2, 132: 2/2, 134: 2/2, 137: 2/2, 138: 2/2, 140: 2/2, 141: 2/2, 143: 2/2, 158: 2/2, 164: 2/2, 165: 2/2, 167: 2/2, 179: 4/4, 180: 2/2, 181: 4/4, 182: 4/4, 183: 2/2, 184: 2/2, 185: 2/2, 186: 2/2, 187: 2/2, 188: 4/4, 189: 2/2, 191: 2/2, 195: 2/2, 200: 2/2, 206: 2/2, 207: 2/2, 210: 2/2, 211: 2/2, 212: 2/2, 214: 2/2, 218: 2/2, 219: 4/4, 220: 2/2, 221: 2/2, 230: 2/2, 231: 2/2, 233: 2/2, 234: 2/2, 235: 2/2, 236: 2/2, 237: 2/2, 240: 2/2, 241: 2/2, 242: 2/2, 243: 2/2, 244: 2/2, 245: 2/2, 247: 2/2, 252: 4/4, 253: 2/2, 262: 4/4, 266: 2/2, 271: 2/2, 278: 2/2, 279: 6/6, 281: 2/2, 284: 2/2, 289: 2/2, 290: 2/2, 291: 2/2, 292: 2/2, 293: 2/2, 294: 2/2, 295: 2/2, 296: 4/4, 297: 2/2, 298: 2/2, 299: 2/2, 310: 8/8, 318: 6/6, 321: 4/4, 324: 4/4, 331: 6/6, 333: 2/2, 334: 4/4, 335: 2/2, 337: 4/4, 338: 4/4, 340: 4/4, 341: 2/2, 343: 2/2, 344: 2/2, 346: 4/4, 347: 2/2, 349: 2/2, 350: 2/2, 351: 2/2, 352: 2/2, 354: 2/2, 365: 2/2, 368: 2/2, 369: 4/4, 370: 6/6, 372: 4/4, 373: 2/2, 374: 4/4, 379: 4/4, 380: 2/2, 387: 2/2, 388: 2/2, 389: 2/2, 390: 4/4, 392: 2/2, 394: 2/2, 395: 2/2, 403: 4/4, 407: 2/2, 411: 2/2, 415: 2/2, 416: 6/6, 420: 2/2, 421: 2/2, 424: 4/4, 425: 4/4, 426: 2/2, 427: 2/2, 429: 2/2, 430: 2/2, 431: 2/2, 432: 2/2, 433: 2/2, 435: 4/4, 436: 4/4, 437: 2/2, 441: 4/4, 442: 2/2, 445: 2/2, 446: 2/2, 447: 2/2, 448: 2/2, 450: 2/2, 451: 6/6, 452: 4/4, 453: 2/2, 454: 2/2, 458: 2/2, 462: 2/2, 463: 6/6, 514: 2/2, 516: 2/2, 521: 2/2, 525: 2/2, 528: 2/2, 529: 4/4, 530: 6/6, 540: 2/2, 541: 4/4, 542: 4/4, 543: 2/2, 544: 4/4, 548: 4/4, 549: 2/2, 550: 2/2, 551: 4/4, 552: 2/2, 564: 6/6, 568: 4/4, 569: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 56-58 | `tesseract::BlamerBundle::IncorrectReasonName(tesseract::IncorrectResultReason)` |
| 60-62 | `tesseract::BlamerBundle::IncorrectReason() const` |
| 66-84 | `tesseract::BlamerBundle::SetWordTruth(tesseract::UNICHARSET const&, char const*, tesseract::TBOX const&)` |
| 88-106 | `tesseract::BlamerBundle::SetSymbolTruth(tesseract::UNICHARSET const&, char const*, tesseract::TBOX const&)` |
| 110-113 | `tesseract::BlamerBundle::SetRejectedTruth()` |
| 116-127 | `tesseract::BlamerBundle::ChoiceIsCorrect(tesseract::WERD_CHOICE const*) const` |
| 129-148 | `tesseract::BlamerBundle::FillDebugString(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&, tesseract::WERD_CHOICE const*, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >&)` |
| 151-169 | `tesseract::BlamerBundle::SetupNormTruthWord(tesseract::DENORM const&)` |
| 174-223 | `tesseract::BlamerBundle::SplitBundle(int, int, bool, tesseract::BlamerBundle*, tesseract::BlamerBundle*) const` |
| 226-255 | `tesseract::BlamerBundle::JoinBlames(tesseract::BlamerBundle const&, tesseract::BlamerBundle const&, bool)` |
| 260-304 | `tesseract::BlamerBundle::BlameClassifier(tesseract::UNICHARSET const&, tesseract::TBOX const&, tesseract::BLOB_CHOICE_LIST const&, bool)` |
| 309-356 | `tesseract::BlamerBundle::SetChopperBlame(tesseract::WERD_RES const*, bool)` |
| 363-396 | `tesseract::BlamerBundle::BlameClassifierOrLangModel(tesseract::WERD_RES const*, tesseract::UNICHARSET const&, bool, bool)` |
| 399-458 | `tesseract::BlamerBundle::SetupCorrectSegmentation(tesseract::TWERD const*, bool)` |
| 461-464 | `tesseract::BlamerBundle::GuidedSegsearchNeeded(tesseract::WERD_CHOICE const*) const` |
| 497-499 | `tesseract::BlamerBundle::GuidedSegsearchStillGoing() const` |
| 502-535 | `tesseract::BlamerBundle::FinishSegSearch(tesseract::WERD_CHOICE const*, bool, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >&)` |
| 539-559 | `tesseract::BlamerBundle::LastChanceBlame(bool, tesseract::WERD_RES*)` |
| 563-573 | `tesseract::BlamerBundle::SetMisAdaptionDebug(tesseract::WERD_CHOICE const*, bool)` |

### `src/ccstruct/blamer.h`

Lines: 0/78 (0.0%).

Unexecuted branches (line: unhit/total): 112: 2/2, 113: 2/2, 115: 2/2, 116: 2/2, 117: 2/2, 120: 2/2, 126: 2/2, 127: 2/2, 135: 4/4, 138: 4/4, 201: 2/2, 210: 2/2, 218: 2/2, 229: 2/2, 302: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 109-114 | `tesseract::BlamerBundle::BlamerBundle()` |
| 115-118 | `tesseract::BlamerBundle::BlamerBundle(tesseract::BlamerBundle const&)` |
| 119-121 | `tesseract::BlamerBundle::~BlamerBundle()` |
| 124-130 | `tesseract::BlamerBundle::TruthString[abi:cxx11]() const` |
| 131-133 | `tesseract::BlamerBundle::incorrect_result_reason() const` |
| 134-136 | `tesseract::BlamerBundle::NoTruth() const` |
| 137-139 | `tesseract::BlamerBundle::HasDebugInfo() const` |
| 140-142 | `tesseract::BlamerBundle::debug[abi:cxx11]() const` |
| 143-145 | `tesseract::BlamerBundle::misadaption_debug[abi:cxx11]() const` |
| 163-165 | `tesseract::BlamerBundle::lattice_data() const` |
| 166-168 | `tesseract::BlamerBundle::lattice_size() const` |
| 198-213 | `tesseract::BlamerBundle::ClearResults()` |
| 214-219 | `tesseract::BlamerBundle::CopyTruth(tesseract::BlamerBundle const&)` |
| 220-237 | `tesseract::BlamerBundle::CopyResults(tesseract::BlamerBundle const&)` |
| 296-305 | `tesseract::BlamerBundle::SetBlame(tesseract::IncorrectResultReason, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&, tesseract::WERD_CHOICE const*, bool)` |

### `src/ccstruct/blobbox.cpp`

Lines: 463/487 (95.1%).

Unexecuted branches (line: unhit/total): 72: 3/4, 75: 1/2, 77: 1/2, 79: 1/2, 102: 2/2, 103: 2/2, 104: 2/2, 132: 1/2, 135: 1/2, 138: 1/2, 146: 1/2, 148: 1/2, 151: 1/2, 159: 1/2, 161: 4/6, 163: 1/2, 167: 1/2, 196: 2/4, 198: 1/2, 241: 2/6, 253: 1/2, 264: 1/6, 280: 1/6, 306: 2/6, 330: 1/14, 339: 1/2, 340: 1/2, 350: 1/2, 351: 1/2, 352: 1/2, 360: 1/2, 368: 1/2, 369: 2/6, 370: 1/2, 376: 1/2, 377: 2/6, 379: 1/4, 380: 1/2, 381: 2/4, 392: 1/6, 393: 1/2, 394: 1/2, 397: 1/2, 398: 2/6, 400: 1/2, 403: 1/6, 404: 1/2, 407: 1/2, 410: 1/2, 514: 1/2, 521: 1/2, 527: 1/2, 528: 1/2, 552: 1/2, 564: 1/2, 588: 1/2, 600: 1/2, 618: 1/2, 620: 1/2, 623: 4/6, 625: 4/6, 645: 1/2, 649: 1/2, 674: 1/2, 700: 1/2, 702: 1/2, 740: 1/2, 742: 1/2, 774: 1/2, 776: 2/4, 777: 2/2, 780: 2/8, 781: 1/2, 783: 2/4, 784: 2/2, 786: 1/2, 801: 1/2, 803: 2/4, 807: 2/6, 808: 1/2, 811: 1/2, 814: 2/6, 817: 1/2, 874: 1/2, 877: 1/2, 896: 1/2, 901: 1/2, 903: 1/2, 905: 1/2, 911: 1/2, 924: 1/2, 971: 1/2, 972: 1/2, 973: 1/2, 974: 1/2, 975: 3/8, 976: 1/2, 977: 1/2, 978: 1/2, 979: 1/2, 981: 1/2, 983: 1/2, 985: 1/2, 987: 1/2, 1004: 1/2, 1006: 1/2, 1008: 1/2, 1010: 1/2, 1012: 1/2, 1013: 1/2, 1014: 1/2, 1015: 1/2, 1016: 1/2, 1017: 1/2, 1018: 1/2, 1019: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 54-58 | `tesseract::BLOBNBOX::rotate(tesseract::FCOORD)` |
| 101-107 | `tesseract::BLOBNBOX::really_merge(tesseract::BLOBNBOX*)` |
| 716-724 | `tesseract::TO_ROW::print() const` |

### `src/ccstruct/blobbox.h`

Lines: 254/287 (88.5%).

Unexecuted branches (line: unhit/total): 128: 1/2, 131: 1/2, 155: 1/2, 160: 1/2, 163: 2/6, 166: 1/2, 171: 4/4, 172: 4/4, 436: 1/4, 444: 2/4, 448: 1/4, 494: 2/10, 718: 2/2, 719: 2/2, 720: 6/6, 721: 2/2, 725: 4/4, 726: 2/2, 728: 4/4, 729: 4/4, 730: 2/2, 731: 6/6, 732: 4/4, 733: 4/4, 736: 4/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 170-173 | `tesseract::BLOBNBOX::RealBlob(tesseract::C_OUTLINE*)` |
| 271-273 | `tesseract::BLOBNBOX::repeated_set() const` |
| 304-306 | `tesseract::BLOBNBOX::special_text_type() const` |
| 376-378 | `tesseract::BLOBNBOX::set_leader_on_left(bool)` |
| 382-384 | `tesseract::BLOBNBOX::set_leader_on_right(bool)` |
| 715-737 | `tesseract::TO_BLOCK::rotate(tesseract::FCOORD const&)` |

### `src/ccstruct/blobs.cpp`

Lines: 453/840 (53.9%).

Unexecuted branches (line: unhit/total): 128: 1/2, 129: 2/2, 141: 3/4, 158: 1/2, 161: 2/2, 166: 1/2, 167: 1/2, 202: 1/2, 206: 1/2, 265: 4/6, 348: 1/4, 368: 1/2, 487: 1/4, 502: 1/6, 503: 1/2, 564: 2/6, 569: 1/2, 570: 6/8, 571: 2/2, 574: 1/2, 576: 1/2, 581: 1/2, 590: 1/2, 601: 1/2, 603: 1/2, 637: 10/10, 638: 6/6, 645: 1/2, 654: 2/2, 658: 2/2, 671: 2/2, 676: 4/4, 677: 2/2, 685: 2/2, 693: 1/2, 700: 1/2, 712: 2/2, 724: 2/2, 773: 4/6, 806: 6/6, 811: 2/2, 847: 2/2, 850: 6/6, 853: 2/2, 857: 2/2, 866: 1/2, 869: 1/2, 870: 1/2, 876: 1/2, 887: 3/4, 894: 4/4, 908: 6/6, 909: 2/2, 912: 6/6, 917: 2/2, 918: 2/2, 928: 2/2, 929: 4/4, 930: 2/2, 944: 1/2, 976: 2/2, 997: 2/2, 1005: 2/2, 1018: 1/2, 1024: 1/2, 1032: 2/2, 1034: 2/2, 1041: 6/6, 1045: 2/2, 1057: 2/2, 1058: 2/2, 1059: 2/2, 1078: 2/2, 1079: 2/2, 1081: 2/2, 1082: 2/2, 1086: 2/2, 1089: 2/2, 1100: 2/2, 1102: 2/2, 1123: 2/2, 1124: 2/2, 1126: 2/2, 1127: 2/2, 1140: 4/4, 1145: 2/2, 1147: 2/2, 1150: 2/2, 1152: 2/2, 1168: 2/2, 1170: 2/2, 1174: 2/2, 1176: 2/2, 1188: 2/2, 1192: 2/2, 1196: 2/2, 1200: 2/2, 1221: 2/2, 1226: 2/2, 1236: 2/2, 1240: 2/2, 1244: 2/2, 1249: 2/2, 1251: 2/2, 1252: 2/2, 1260: 2/2, 1261: 2/2, 1263: 2/2, 1266: 2/2, 1267: 2/2, 1269: 2/2, 1270: 2/2, 1272: 4/4, 1273: 2/2, 1286: 2/2, 1287: 2/2, 1289: 2/2, 1290: 2/2, 1292: 4/4, 1293: 2/2, 1295: 2/2, 1308: 2/2, 1312: 2/2, 1316: 2/2, 1323: 6/6, 1324: 2/2, 1328: 2/2, 1335: 1/2, 1336: 1/2, 1337: 1/2, 1338: 2/6, 1340: 1/2, 1341: 1/2, 1351: 1/2, 1352: 1/2, 1359: 1/2, 1364: 1/2, 1367: 1/2, 1371: 1/2, 1373: 2/2, 1374: 1/2, 1375: 1/2, 1383: 1/2, 1386: 1/2, 1387: 1/2, 1398: 2/2, 1399: 6/6, 1400: 2/2, 1407: 1/2, 1414: 2/2, 1422: 1/2, 1423: 1/2, 1431: 2/2, 1434: 2/2, 1438: 2/2, 1441: 2/2, 1445: 2/2, 1452: 2/2, 1457: 6/6, 1458: 2/2, 1480: 4/4, 1484: 2/2, 1485: 2/2, 1486: 2/2, 1493: 2/2, 1494: 2/2, 1495: 2/2, 1502: 2/2, 1505: 2/2, 1527: 2/2, 1535: 2/2, 1539: 2/2, 1541: 2/2, 1549: 2/2, 1559: 2/2, 1562: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 616-639 | `tesseract::TPOINT::IsCrossed(tesseract::TPOINT const&, tesseract::TPOINT const&, tesseract::TPOINT const&, tesseract::TPOINT const&)` |
| 665-689 | `tesseract::TESSLINE::CopyFrom(tesseract::TESSLINE const&)` |
| 707-714 | `tesseract::TESSLINE::Normalize(tesseract::DENORM const&)` |
| 717-726 | `tesseract::TESSLINE::Rotate(tesseract::FCOORD)` |
| 801-812 | `tesseract::TESSLINE::MinMaxCrossProduct(tesseract::TPOINT, int*, int*) const` |
| 841-859 | `tesseract::TESSLINE::FindBestStartPt() const` |
| 893-897 | `tesseract::TBLOB::ShallowCopy(tesseract::TBLOB const&)` |
| 904-922 | `tesseract::TBLOB::ClassifyNormalizeIfNeeded() const` |
| 925-938 | `tesseract::TBLOB::CopyFrom(tesseract::TBLOB const&)` |
| 975-979 | `tesseract::TBLOB::Rotate(tesseract::FCOORD)` |
| 996-1000 | `tesseract::TBLOB::ComputeBoundingBoxes()` |
| 1003-1009 | `tesseract::TBLOB::NumOutlines() const` |
| 1031-1052 | `tesseract::TBLOB::EliminateDuplicateOutlines()` |
| 1056-1062 | `tesseract::TBLOB::CorrectBlobOrder(tesseract::TBLOB*)` |
| 1076-1095 | `tesseract::TBLOB::ComputeMoments(tesseract::FCOORD*, tesseract::FCOORD*) const` |
| 1099-1104 | `tesseract::TBLOB::GetPreciseBoundingBox(tesseract::TBOX*) const` |
| 1115-1129 | `tesseract::TBLOB::GetEdgeCoords(tesseract::TBOX const&, std::vector<std::vector<int, std::allocator<int> >, std::allocator<std::vector<int, std::allocator<int> > > >&, std::vector<std::vector<int, std::allocator<int> >, std::allocator<std::vector<int, std::allocator<int> > > >&) const` |
| 1133-1154 | `tesseract::SegmentLLSQ(tesseract::FCOORD const&, tesseract::FCOORD const&, tesseract::LLSQ*)` |
| 1161-1178 | `tesseract::SegmentCoords(tesseract::FCOORD const&, tesseract::FCOORD const&, int, int, std::vector<std::vector<int, std::allocator<int> >, std::allocator<std::vector<int, std::allocator<int> > > >*, std::vector<std::vector<int, std::allocator<int> >, std::allocator<std::vector<int, std::allocator<int> > > >*)` |
| 1183-1202 | `tesseract::SegmentBBox(tesseract::FCOORD const&, tesseract::FCOORD const&, tesseract::TBOX*)` |
| 1214-1297 | `tesseract::CollectEdgesOfRun(tesseract::EDGEPT const*, tesseract::EDGEPT const*, tesseract::DENORM const&, tesseract::TBOX const&, tesseract::TBOX*, tesseract::LLSQ*, std::vector<std::vector<int, std::allocator<int> >, std::allocator<std::vector<int, std::allocator<int> > > >*, std::vector<std::vector<int, std::allocator<int> >, std::allocator<std::vector<int, std::allocator<int> > > >*)` |
| 1304-1330 | `tesseract::TBLOB::CollectEdges(tesseract::TBOX const&, tesseract::TBOX*, tesseract::LLSQ*, std::vector<std::vector<int, std::allocator<int> >, std::allocator<std::vector<int, std::allocator<int> > > >*, std::vector<std::vector<int, std::allocator<int> >, std::allocator<std::vector<int, std::allocator<int> > > >*) const` |
| 1395-1402 | `tesseract::TWERD::CopyFrom(tesseract::TWERD const&)` |
| 1413-1417 | `tesseract::TWERD::ComputeBoundingBoxes()` |
| 1430-1460 | `tesseract::TWERD::MergeBlobs(unsigned int, unsigned int)` |
| 1479-1516 | `tesseract::divisible_blob(tesseract::TBLOB*, bool, tesseract::TPOINT*)` |
| 1526-1565 | `tesseract::divide_blobs(tesseract::TBLOB*, tesseract::TBLOB*, bool, tesseract::TPOINT const&)` |

### `src/ccstruct/blobs.h`

Lines: 30/133 (22.6%).

Unexecuted branches (line: unhit/total): 62: 4/4, 134: 2/2, 137: 2/2, 140: 2/2, 143: 2/2, 146: 4/4, 158: 4/4, 168: 2/2, 173: 4/4, 251: 4/4, 260: 4/4, 265: 2/2, 269: 2/2, 274: 6/6, 277: 2/2, 281: 2/2, 287: 8/8, 313: 2/2, 362: 2/2, 363: 2/2, 371: 2/2, 372: 2/2, 443: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 53-56 | `tesseract::TPOINT::operator+=(tesseract::TPOINT const&)` |
| 57-60 | `tesseract::TPOINT::operator/=(int)` |
| 61-63 | `tesseract::TPOINT::operator==(tesseract::TPOINT const&) const` |
| 97-99 | `tesseract::EDGEPT::EDGEPT(tesseract::EDGEPT const&)` |
| 105-115 | `tesseract::EDGEPT::CopyFrom(tesseract::EDGEPT const&)` |
| 124-126 | `tesseract::EDGEPT::EqualPos(tesseract::EDGEPT const&) const` |
| 129-148 | `tesseract::EDGEPT::SegmentBox(tesseract::EDGEPT const*) const` |
| 151-160 | `tesseract::EDGEPT::SegmentArea(tesseract::EDGEPT const*) const` |
| 164-175 | `tesseract::EDGEPT::ShortNonCircularSegment(int, tesseract::EDGEPT const*) const` |
| 178-180 | `tesseract::EDGEPT::Hide()` |
| 181-183 | `tesseract::EDGEPT::Reveal()` |
| 213-215 | `tesseract::TESSLINE::TESSLINE(tesseract::TESSLINE const&)` |
| 250-252 | `tesseract::TESSLINE::SameBox(tesseract::TESSLINE const&) const` |
| 259-271 | `tesseract::TESSLINE::SameOutlineCycle(tesseract::TESSLINE const&) const` |
| 273-284 | `tesseract::TESSLINE::SegmentCrosses(tesseract::TPOINT const&, tesseract::TPOINT const&) const` |
| 286-288 | `tesseract::TESSLINE::Contains(tesseract::TPOINT const&) const` |
| 312-314 | `tesseract::TBLOB::TBLOB(tesseract::TBLOB const&)` |
| 361-368 | `tesseract::TBLOB::SegmentCrossesOutline(tesseract::TPOINT const&, tesseract::TPOINT const&) const` |
| 370-377 | `tesseract::TBLOB::Contains(tesseract::TPOINT const&) const` |
| 442-444 | `tesseract::TWERD::TWERD(tesseract::TWERD const&)` |

### `src/ccstruct/blread.cpp`

Lines: 5/22 (22.7%).

Unexecuted branches (line: unhit/total): 48: 1/2, 50: 1/2, 51: 2/4, 54: 4/4, 56: 10/10, 57: 2/2, 58: 2/2, 63: 2/2, 65: 4/4, 67: 2/2, 69: 2/2, 71: 2/2, 76: 2/2, 77: 6/6, 78: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 75-79 | `tesseract::FullPageBlock(int, int, tesseract::BLOCK_LIST*)` |

### `src/ccstruct/boxread.cpp`

Lines: 0/150 (0.0%).

Unexecuted branches (line: unhit/total): 45: 2/2, 47: 10/10, 48: 14/14, 49: 2/2, 52: 2/2, 53: 2/2, 56: 2/2, 62: 2/2, 64: 4/4, 65: 2/2, 66: 2/2, 81: 4/4, 82: 4/4, 83: 4/4, 84: 2/2, 87: 2/2, 88: 2/2, 89: 4/4, 93: 2/2, 94: 2/2, 102: 2/2, 103: 2/2, 104: 2/2, 108: 2/2, 112: 4/4, 113: 2/2, 119: 12/12, 122: 4/4, 125: 2/2, 126: 2/2, 128: 2/2, 129: 2/2, 131: 2/2, 133: 2/2, 134: 2/2, 136: 2/2, 137: 2/2, 140: 3/3, 168: 4/4, 173: 6/6, 177: 4/4, 181: 4/4, 184: 2/2, 185: 4/4, 186: 2/2, 189: 4/4, 195: 2/2, 210: 2/2, 220: 6/6, 225: 2/2, 230: 8/8, 233: 2/2, 241: 4/4, 242: 4/4, 243: 2/2, 244: 2/2, 245: 2/2, 246: 2/2, 247: 2/2, 248: 4/4, 249: 2/2, 253: 6/6, 261: 2/2, 262: 2/2, 264: 2/2, 265: 2/2, 270: 2/2, 271: 2/2, 274: 2/2, 284: 4/4, 285: 4/4, 286: 4/4, 287: 4/4, 288: 4/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 44-58 | `tesseract::BoxFileName(char const*)` |
| 61-69 | `tesseract::OpenBoxFile(char const*)` |
| 78-96 | `tesseract::ReadAllBoxes(int, bool, char const*, std::vector<tesseract::TBOX, std::allocator<tesseract::TBOX> >*, std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > >*, std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > >*, std::vector<int, std::allocator<int> >*)` |
| 99-142 | `tesseract::ReadMemBoxes(int, bool, char const*, bool, std::vector<tesseract::TBOX, std::allocator<tesseract::TBOX> >*, std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > >*, std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > >*, std::vector<int, std::allocator<int> >*)` |
| 155-157 | `tesseract::ReadNextBox(int*, _IO_FILE*, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >&, tesseract::TBOX*)` |
| 162-197 | `tesseract::ReadNextBox(int, int*, _IO_FILE*, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >&, tesseract::TBOX*)` |
| 207-279 | `tesseract::ParseBoxFileStr(char const*, int*, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >&, tesseract::TBOX*)` |
| 282-289 | `tesseract::MakeBoxFileStr(char const*, tesseract::TBOX const&, int, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >&)` |

### `src/ccstruct/boxword.cpp`

Lines: 35/111 (31.5%).

Unexecuted branches (line: unhit/total): 36: 2/2, 49: 2/2, 71: 4/6, 74: 1/2, 77: 1/2, 78: 1/2, 83: 1/2, 93: 2/2, 100: 2/2, 101: 6/6, 102: 2/2, 103: 2/2, 104: 2/2, 106: 4/4, 107: 2/2, 110: 4/4, 111: 2/2, 115: 2/2, 119: 2/2, 122: 2/2, 127: 2/2, 128: 2/2, 129: 2/2, 131: 2/2, 141: 2/2, 144: 2/2, 149: 2/2, 158: 1/2, 159: 2/2, 177: 2/2, 178: 2/2, 203: 6/6, 204: 2/2, 205: 2/2, 206: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 35-37 | `tesseract::BoxWord::BoxWord(tesseract::BoxWord const&)` |
| 39-42 | `tesseract::BoxWord::operator=(tesseract::BoxWord const&)` |
| 44-52 | `tesseract::BoxWord::CopyFrom(tesseract::BoxWord const&)` |
| 92-134 | `tesseract::BoxWord::ClipToOriginalWord(tesseract::BLOCK const*, tesseract::WERD*)` |
| 138-153 | `tesseract::BoxWord::MergeBoxes(unsigned int, unsigned int)` |
| 169-172 | `tesseract::BoxWord::ChangeBox(unsigned int, tesseract::TBOX const&)` |
| 176-181 | `tesseract::BoxWord::DeleteBox(unsigned int)` |
| 184-188 | `tesseract::BoxWord::DeleteAllBoxes()` |
| 201-209 | `tesseract::BoxWord::ProcessMatchedBlobs(tesseract::TWERD const&, std::function<void (int)> const&) const` |

### `src/ccstruct/boxword.h`

Lines: 5/7 (71.4%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 78-80 | `tesseract::BoxWord::bounding_box() const` |

### `src/ccstruct/coutln.cpp`

Lines: 450/496 (90.7%).

Unexecuted branches (line: unhit/total): 65: 1/2, 98: 3/4, 99: 1/2, 104: 1/2, 105: 1/2, 110: 1/2, 111: 4/6, 113: 2/2, 118: 4/6, 121: 2/4, 122: 2/2, 124: 2/2, 128: 3/6, 130: 3/4, 154: 1/2, 156: 2/2, 160: 1/2, 162: 1/2, 163: 1/2, 164: 1/2, 167: 1/2, 169: 1/2, 172: 1/2, 174: 1/2, 177: 1/2, 183: 1/2, 188: 1/2, 190: 1/2, 192: 1/2, 194: 1/2, 198: 1/2, 203: 1/2, 204: 1/2, 209: 1/2, 210: 1/2, 213: 4/6, 214: 1/2, 216: 1/4, 219: 1/2, 225: 1/2, 229: 3/4, 233: 1/2, 235: 4/6, 240: 1/2, 245: 4/6, 246: 1/2, 263: 1/2, 270: 1/2, 278: 1/4, 279: 2/4, 295: 1/2, 298: 1/4, 299: 1/2, 320: 1/2, 321: 2/2, 326: 1/2, 376: 1/2, 437: 1/2, 443: 1/2, 449: 1/4, 450: 2/2, 456: 1/2, 481: 1/2, 486: 2/8, 488: 1/2, 490: 1/2, 494: 8/8, 497: 2/2, 499: 4/4, 521: 1/2, 564: 3/8, 568: 3/6, 602: 2/2, 607: 6/6, 608: 2/2, 622: 1/2, 625: 1/2, 626: 2/6, 628: 5/10, 646: 1/2, 647: 1/2, 650: 1/2, 651: 2/6, 653: 1/2, 670: 2/4, 671: 2/4, 672: 2/4, 673: 2/4, 685: 2/4, 707: 2/4, 737: 2/4, 740: 1/2, 741: 1/2, 742: 1/2, 743: 1/2, 744: 1/2, 745: 1/2, 746: 2/4, 751: 1/2, 790: 1/2, 814: 1/2, 849: 1/2, 850: 2/4, 862: 1/2, 863: 1/2, 869: 1/2, 871: 1/4, 873: 1/2, 875: 1/2, 881: 1/4, 895: 1/2, 896: 1/2, 906: 2/2, 907: 2/2, 908: 2/2, 909: 2/2, 910: 2/2, 911: 2/2, 927: 1/2, 929: 1/2, 931: 1/2, 933: 1/2, 934: 1/2, 935: 1/2, 1018: 1/2, 1022: 1/2, 1029: 1/2, 1047: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 601-610 | `tesseract::C_OUTLINE::move(tesseract::ICOORD)` |
| 904-915 | `tesseract::C_OUTLINE::render(int, int, tesseract::Image) const` |

### `src/ccstruct/coutln.h`

Lines: 42/61 (68.9%).

Unexecuted branches (line: unhit/total): 155: 2/2, 156: 2/2, 165: 2/2, 167: 4/4, 170: 2/2, 190: 2/2, 263: 3/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 153-159 | `tesseract::C_OUTLINE::position_at_index(int) const` |
| 164-177 | `tesseract::C_OUTLINE::sub_pixel_pos_at_index(tesseract::ICOORD const&, int) const` |
| 189-194 | `tesseract::C_OUTLINE::edge_strength_at_index(int) const` |

### `src/ccstruct/crakedge.h`

Lines: 1/1 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/ccstruct/debugpixa.h`

Lines: 11/19 (57.9%).

Unexecuted branches (line: unhit/total): 31: 2/2, 32: 4/4, 34: 2/2, 35: 2/2, 41: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 30-36 | `tesseract::DebugPixa::AddPix(tesseract::Image, char const*)` |

### `src/ccstruct/detlinefit.cpp`

Lines: 128/150 (85.3%).

Unexecuted branches (line: unhit/total): 51: 1/2, 66: 1/2, 75: 1/2, 84: 1/2, 112: 1/2, 114: 1/2, 137: 3/6, 143: 1/2, 145: 1/2, 150: 2/2, 177: 1/2, 193: 1/2, 200: 1/2, 223: 1/2, 234: 1/2, 282: 1/2, 301: 1/2

Unexecuted functions:

None.

### `src/ccstruct/detlinefit.h`

Lines: 4/4 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/ccstruct/dppoint.cpp`

Lines: 0/46 (0.0%).

Unexecuted branches (line: unhit/total): 33: 6/6, 36: 2/2, 37: 2/2, 41: 2/2, 42: 2/2, 43: 2/2, 44: 2/2, 45: 4/4, 46: 2/2, 51: 2/2, 59: 2/2, 61: 2/2, 71: 4/4, 89: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 31-67 | `tesseract::DPPoint::Solve(int, int, bool, long (tesseract::DPPoint::*)(tesseract::DPPoint const*), int, tesseract::DPPoint*)` |
| 70-84 | `tesseract::DPPoint::CostWithVariance(tesseract::DPPoint const*)` |
| 87-97 | `tesseract::DPPoint::UpdateIfBetter(long, int, tesseract::DPPoint const*, int, int, long)` |

### `src/ccstruct/dppoint.h`

Lines: 0/13 (0.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 51-58 | `tesseract::DPPoint::DPPoint()` |
| 72-74 | `tesseract::DPPoint::total_cost() const` |
| 81-83 | `tesseract::DPPoint::AddLocalCost(int)` |

### `src/ccstruct/fontinfo.h`

Lines: 1/9 (11.1%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 122-124 | `tesseract::FontInfo::is_italic() const` |
| 125-127 | `tesseract::FontInfo::is_bold() const` |
| 128-130 | `tesseract::FontInfo::is_fixed_pitch() const` |
| 131-133 | `tesseract::FontInfo::is_serif() const` |

### `src/ccstruct/image.cpp`

Lines: 19/21 (90.5%).

Unexecuted branches (line: unhit/total): 23: 2/4, 27: 1/2, 36: 1/2, 41: 2/2, 50: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 40-42 | `tesseract::Image::operator\|(tesseract::Image) const` |

### `src/ccstruct/image.h`

Lines: 19/20 (95.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 46-46 | `tesseract::Image::operator Pix**()` |

### `src/ccstruct/imagedata.cpp`

Lines: 51/408 (12.5%).

Unexecuted branches (line: unhit/total): 49: 1/2, 62: 4/4, 70: 2/2, 71: 4/4, 74: 2/2, 82: 6/6, 83: 2/2, 92: 4/4, 95: 4/4, 98: 4/4, 101: 4/4, 104: 4/4, 107: 4/4, 110: 4/4, 114: 2/2, 119: 4/4, 122: 4/4, 125: 4/4, 128: 4/4, 131: 4/4, 134: 4/4, 137: 4/4, 141: 4/4, 150: 4/4, 154: 4/4, 157: 4/4, 160: 4/4, 163: 4/4, 166: 4/4, 170: 4/4, 173: 2/2, 174: 4/4, 179: 2/2, 221: 1/2, 222: 3/4, 223: 1/2, 224: 1/2, 225: 1/2, 229: 1/2, 232: 1/2, 236: 1/2, 237: 1/2, 238: 2/2, 240: 2/2, 243: 1/2, 244: 1/2, 246: 1/2, 247: 1/2, 249: 1/2, 250: 1/2, 253: 2/2, 255: 2/2, 257: 2/2, 260: 2/2, 263: 1/2, 320: 2/2, 321: 6/6, 338: 1/2, 339: 1/2, 340: 2/2, 342: 1/2, 343: 1/2, 350: 1/2, 352: 1/2, 358: 1/2, 362: 1/2, 371: 4/4, 375: 4/4, 378: 2/2, 381: 2/2, 384: 6/6, 397: 2/2, 402: 2/2, 403: 2/2, 419: 2/2, 420: 2/2, 421: 2/2, 429: 2/2, 430: 2/2, 431: 2/2, 432: 10/10, 433: 2/2, 441: 2/2, 442: 2/2, 443: 6/6, 450: 4/4, 454: 2/2, 455: 2/2, 459: 2/2, 460: 2/2, 463: 2/2, 464: 2/2, 465: 2/2, 469: 2/2, 476: 4/4, 478: 2/2, 481: 2/2, 482: 2/2, 495: 2/2, 496: 2/2, 497: 4/4, 501: 2/2, 503: 4/4, 504: 2/2, 515: 2/2, 516: 2/2, 517: 2/2, 518: 2/2, 522: 2/2, 523: 2/2, 524: 2/2, 538: 2/2, 539: 2/2, 540: 2/2, 548: 2/2, 550: 2/2, 551: 2/2, 553: 2/2, 554: 2/2, 559: 14/14, 561: 4/4, 562: 2/2, 564: 2/2, 565: 2/2, 566: 2/2, 567: 2/2, 568: 2/2, 569: 2/2, 572: 2/2, 573: 6/6, 582: 2/2, 583: 2/2, 584: 10/10, 585: 2/2, 592: 2/2, 594: 4/4, 597: 4/4, 598: 6/6, 599: 8/8, 604: 2/2, 605: 6/6, 606: 4/4, 607: 2/2, 611: 2/2, 612: 2/2, 613: 2/2, 616: 6/6, 619: 2/2, 620: 2/2, 622: 2/2, 623: 2/2, 626: 2/2, 628: 10/10, 629: 4/4, 630: 2/2, 631: 6/6, 633: 2/2, 641: 2/2, 642: 2/2, 656: 2/2, 659: 2/2, 660: 6/6, 661: 2/2, 662: 2/2, 664: 2/2, 666: 2/2, 683: 2/2, 684: 4/4, 694: 2/2, 697: 2/2, 703: 2/2, 705: 2/2, 706: 2/2, 718: 4/4, 731: 2/2, 732: 2/2, 736: 2/2, 738: 2/2, 741: 2/2, 751: 2/2, 752: 2/2, 754: 2/2, 762: 4/4, 770: 4/4, 777: 6/6, 787: 2/2, 789: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 45-45 | `tesseract::ImageData::ImageData()` |
| 59-88 | `tesseract::ImageData::Build(char const*, int, char const*, char const*, int, char const*, char const*)` |
| 91-115 | `tesseract::ImageData::Serialize(tesseract::TFile*) const` |
| 118-146 | `tesseract::ImageData::DeSerialize(tesseract::TFile*)` |
| 149-180 | `tesseract::ImageData::SkipDeSerialize(tesseract::TFile*)` |
| 269-271 | `tesseract::ImageData::MemoryUsed() const` |
| 316-328 | `tesseract::ImageData::AddBoxes(std::vector<tesseract::TBOX, std::allocator<tesseract::TBOX> > const&, std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > > const&, std::vector<int, std::allocator<int> > const&)` |
| 370-386 | `tesseract::ImageData::AddBoxes(char const*)` |
| 388-394 | `tesseract::DocumentData::DocumentData(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&)` |
| 396-405 | `tesseract::DocumentData::~DocumentData()` |
| 409-414 | `tesseract::DocumentData::LoadDocument(char const*, int, long, bool (*)(char const*, std::vector<char, std::allocator<char> >*))` |
| 417-425 | `tesseract::DocumentData::SetDocument(char const*, long, bool (*)(char const*, std::vector<char, std::allocator<char> >*))` |
| 428-437 | `tesseract::DocumentData::SaveDocument(char const*, bool (*)(std::vector<char, std::allocator<char> > const&, char const*))` |
| 440-444 | `tesseract::DocumentData::AddPageToDocument(tesseract::ImageData*)` |
| 448-470 | `tesseract::DocumentData::LoadPageInBackground(int)` |
| 474-489 | `tesseract::DocumentData::GetPage(int)` |
| 494-510 | `tesseract::DocumentData::IsPageAvailable(int, tesseract::ImageData**)` |
| 514-527 | `tesseract::DocumentData::UnCache()` |
| 530-543 | `tesseract::DocumentData::Shuffle()` |
| 547-635 | `tesseract::DocumentData::ReCachePages()` |
| 638-638 | `tesseract::DocumentCache::DocumentCache(long)` |
| 640-644 | `tesseract::DocumentCache::~DocumentCache()` |
| 648-672 | `tesseract::DocumentCache::LoadDocuments(std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > > const&, tesseract::CachingStrategy, bool (*)(char const*, std::vector<char, std::allocator<char> >*))` |
| 675-678 | `tesseract::DocumentCache::AddToCache(tesseract::DocumentData*)` |
| 681-689 | `tesseract::DocumentCache::FindDocument(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&) const` |
| 693-709 | `tesseract::DocumentCache::TotalPages()` |
| 714-724 | `tesseract::DocumentCache::GetPageRoundRobin(int)` |
| 729-781 | `tesseract::DocumentCache::GetPageSequential(int)` |
| 785-794 | `tesseract::DocumentCache::CountNeighbourDocs(int, int)` |

### `src/ccstruct/imagedata.h`

Lines: 0/36 (0.0%).

Unexecuted branches (line: unhit/total): 191: 2/2, 195: 2/2, 202: 2/2, 246: 2/2, 250: 2/2, 318: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 83-85 | `tesseract::ImageData::imagefilename[abi:cxx11]() const` |
| 86-88 | `tesseract::ImageData::set_imagefilename(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&)` |
| 92-94 | `tesseract::ImageData::set_page_number(int)` |
| 190-193 | `tesseract::DocumentData::document_name[abi:cxx11]() const` |
| 194-197 | `tesseract::DocumentData::NumPages() const` |
| 198-200 | `tesseract::DocumentData::PagesSize() const` |
| 201-204 | `tesseract::DocumentData::memory_used() const` |
| 234-236 | `tesseract::DocumentData::IsCached() const` |
| 245-248 | `tesseract::DocumentData::set_total_pages(int)` |
| 249-252 | `tesseract::DocumentData::set_memory_used(long)` |
| 317-323 | `tesseract::DocumentCache::GetPageBySerial(int)` |

### `src/ccstruct/linlsq.cpp`

Lines: 35/84 (41.7%).

Unexecuted branches (line: unhit/total): 83: 2/2, 117: 1/2, 133: 1/2, 156: 2/2, 158: 2/2, 167: 1/2, 197: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 58-65 | `tesseract::LLSQ::add(double, double, double)` |
| 67-74 | `tesseract::LLSQ::add(tesseract::LLSQ const&)` |
| 82-92 | `tesseract::LLSQ::remove(double, double)` |
| 152-163 | `tesseract::LLSQ::pearson() const` |
| 195-200 | `tesseract::LLSQ::rms_orth(tesseract::FCOORD const&) const` |
| 250-257 | `tesseract::LLSQ::vector_fit() const` |

### `src/ccstruct/linlsq.h`

Lines: 28/33 (84.8%).

Unexecuted branches (line: unhit/total): 77: 1/2, 84: 1/2, 91: 1/2, 118: 1/2, 122: 1/2, 131: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 44-46 | `tesseract::LLSQ::count() const` |

### `src/ccstruct/matrix.cpp`

Lines: 1/87 (1.1%).

Unexecuted branches (line: unhit/total): 37: 4/4, 40: 4/4, 41: 6/6, 43: 2/2, 65: 4/4, 66: 2/2, 71: 4/4, 73: 2/2, 74: 6/6, 76: 2/2, 77: 2/2, 78: 2/2, 80: 2/2, 81: 6/6, 85: 6/6, 86: 2/2, 90: 2/2, 100: 4/4, 101: 2/2, 102: 4/4, 104: 2/2, 105: 2/2, 106: 2/2, 107: 2/2, 120: 2/2, 121: 4/4, 122: 2/2, 123: 2/2, 126: 2/2, 127: 2/2, 128: 6/6, 129: 4/4, 132: 2/2, 137: 2/2, 141: 2/2, 142: 2/2, 143: 2/2, 146: 2/2, 151: 2/2, 152: 2/2, 154: 6/6, 155: 4/4, 157: 2/2, 161: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 36-48 | `tesseract::MATRIX::Classified(int, int) const` |
| 52-54 | `tesseract::MATRIX::IncreaseBandSize(int)` |
| 61-92 | `tesseract::MATRIX::ConsumeAndMakeBigger(int)` |
| 97-112 | `tesseract::MATRIX::DeepCopy() const` |
| 115-168 | `tesseract::MATRIX::print(tesseract::UNICHARSET const&) const` |

### `src/ccstruct/matrix.h`

Lines: 204/368 (55.4%).

Unexecuted branches (line: unhit/total): 65: 2/2, 65: 1/2, 67: 2/2, 90: 1/2, 90: 1/2, 97: 1/2, 97: 1/2, 102: 1/2, 102: 1/2, 103: 1/2, 103: 1/2, 141: 4/8, 141: 4/8, 141: 4/8, 141: 4/8, 145: 1/2, 146: 1/2, 147: 1/2, 147: 1/2, 147: 1/2, 154: 1/2, 154: 1/2, 154: 1/2, 168: 4/4, 170: 2/2, 171: 2/2, 172: 2/2, 175: 4/4, 182: 2/2, 194: 2/2, 213: 2/2, 213: 2/2, 216: 2/2, 216: 2/2, 249: 2/4, 249: 2/4, 250: 1/2, 250: 1/2, 343: 2/2, 345: 4/4, 346: 2/2, 350: 2/2, 351: 2/2, 359: 2/2, 361: 4/4, 362: 2/2, 366: 2/2, 367: 2/2, 383: 2/2, 455: 2/2, 460: 2/2, 462: 2/2, 473: 2/2, 483: 2/2, 571: 1/2, 588: 4/4, 588: 4/4, 592: 2/2, 592: 2/2, 704: 1/2, 705: 1/2, 740: 1/2, 778: 10/10, 789: 2/2, 790: 2/2, 793: 2/2, 796: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 63-70 | `tesseract::GENERIC_2D_ARRAY<int>::GENERIC_2D_ARRAY(int, int, int const&)` |
| 74-77 | `tesseract::GENERIC_2D_ARRAY<float>::GENERIC_2D_ARRAY(tesseract::GENERIC_2D_ARRAY<float> const&)` |
| 88-90 | `tesseract::GENERIC_2D_ARRAY<double>::~GENERIC_2D_ARRAY()` |
| 88-90 | `tesseract::GENERIC_2D_ARRAY<float>::~GENERIC_2D_ARRAY()` |
| 88-90 | `tesseract::GENERIC_2D_ARRAY<int>::~GENERIC_2D_ARRAY()` |
| 88-90 | `tesseract::GENERIC_2D_ARRAY<signed char>::~GENERIC_2D_ARRAY()` |
| 88-90 | `tesseract::GENERIC_2D_ARRAY<tesseract::BLOB_CHOICE_LIST*>::~GENERIC_2D_ARRAY()` |
| 160-164 | `tesseract::GENERIC_2D_ARRAY<float>::Resize(int, int, float const&)` |
| 167-189 | `tesseract::GENERIC_2D_ARRAY<tesseract::BLOB_CHOICE_LIST*>::ResizeWithCopy(int, int)` |
| 192-197 | `tesseract::GENERIC_2D_ARRAY<float>::Clear()` |
| 212-221 | `tesseract::GENERIC_2D_ARRAY<double>::Serialize(tesseract::TFile*) const` |
| 212-221 | `tesseract::GENERIC_2D_ARRAY<signed char>::Serialize(tesseract::TFile*) const` |
| 291-293 | `tesseract::GENERIC_2D_ARRAY<int>::dim1() const` |
| 294-296 | `tesseract::GENERIC_2D_ARRAY<int>::dim2() const` |
| 294-296 | `tesseract::GENERIC_2D_ARRAY<tesseract::BLOB_CHOICE_LIST*>::dim2() const` |
| 299-301 | `tesseract::GENERIC_2D_ARRAY<int>::num_elements() const` |
| 306-308 | `tesseract::GENERIC_2D_ARRAY<tesseract::BLOB_CHOICE_LIST*>::index(int, int) const` |
| 314-316 | `tesseract::GENERIC_2D_ARRAY<float>::put(int, int, float const&)` |
| 326-328 | `tesseract::GENERIC_2D_ARRAY<float>::operator()(int, int) const` |
| 326-328 | `tesseract::GENERIC_2D_ARRAY<int>::operator()(int, int) const` |
| 329-331 | `tesseract::GENERIC_2D_ARRAY<float>::operator()(int, int)` |
| 329-331 | `tesseract::GENERIC_2D_ARRAY<int>::operator()(int, int)` |
| 334-336 | `tesseract::GENERIC_2D_ARRAY<double>::operator[](int)` |
| 337-339 | `tesseract::GENERIC_2D_ARRAY<int>::operator[](int) const` |
| 342-356 | `tesseract::GENERIC_2D_ARRAY<float>::operator+=(tesseract::GENERIC_2D_ARRAY<float> const&)` |
| 358-372 | `tesseract::GENERIC_2D_ARRAY<float>::operator-=(tesseract::GENERIC_2D_ARRAY<float> const&)` |
| 381-386 | `tesseract::GENERIC_2D_ARRAY<float>::operator*=(float const&)` |
| 453-467 | `tesseract::GENERIC_2D_ARRAY<float>::MaxAbs() const` |
| 470-476 | `tesseract::GENERIC_2D_ARRAY<float>::SumSquares(tesseract::GENERIC_2D_ARRAY<float> const&, float const&)` |
| 480-486 | `tesseract::GENERIC_2D_ARRAY<float>::AdamUpdate(tesseract::GENERIC_2D_ARRAY<float> const&, tesseract::GENERIC_2D_ARRAY<float> const&, float const&)` |
| 586-593 | `tesseract::GENERIC_2D_ARRAY<double>::SerializeSize(tesseract::TFile*) const` |
| 586-593 | `tesseract::GENERIC_2D_ARRAY<signed char>::SerializeSize(tesseract::TFile*) const` |
| 696-698 | `tesseract::BandTriMatrix<tesseract::BLOB_CHOICE_LIST*>::bandwidth() const` |
| 774-774 | `tesseract::MATRIX_COORD::MATRIX_COORD(int, int)` |
| 777-780 | `tesseract::MATRIX_COORD::Valid(tesseract::MATRIX const&) const` |
| 788-797 | `tesseract::MATRIX_COORD::MapForSplit(int)` |

### `src/ccstruct/mod128.cpp`

Lines: 15/15 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/ccstruct/mod128.h`

Lines: 27/28 (96.4%).

Unexecuted branches (line: unhit/total): 37: 1/2

Unexecuted functions:

None.

### `src/ccstruct/normalis.cpp`

Lines: 93/304 (30.6%).

Unexecuted branches (line: unhit/total): 55: 1/2, 161: 2/2, 162: 2/2, 163: 4/4, 164: 4/4, 166: 2/2, 168: 2/2, 172: 2/2, 173: 2/2, 179: 2/2, 180: 2/2, 185: 2/2, 187: 2/2, 190: 2/2, 191: 4/4, 192: 2/2, 198: 2/2, 199: 4/4, 200: 2/2, 235: 2/2, 236: 2/2, 238: 2/2, 248: 2/2, 249: 2/2, 252: 2/2, 276: 2/2, 281: 2/2, 282: 2/2, 284: 2/2, 285: 2/2, 286: 2/2, 287: 2/2, 290: 2/2, 294: 2/2, 298: 2/2, 312: 2/2, 318: 4/4, 326: 2/2, 327: 2/2, 342: 2/2, 348: 2/2, 349: 2/2, 350: 2/2, 351: 2/2, 353: 2/2, 356: 2/2, 364: 2/2, 371: 3/4, 372: 2/2, 373: 2/2, 378: 2/2, 379: 2/2, 387: 1/2, 403: 1/2, 409: 1/2, 422: 1/2, 423: 1/2, 424: 1/2, 426: 1/2, 427: 2/2, 431: 1/2, 445: 2/2, 456: 2/2, 461: 2/2, 468: 2/2, 469: 2/2, 476: 2/2, 478: 2/2, 481: 2/2, 483: 2/2, 486: 8/8, 495: 4/4, 505: 4/4, 515: 2/2, 519: 2/2, 522: 6/6, 523: 2/2, 526: 4/4, 528: 2/2, 529: 2/2, 532: 2/2, 533: 2/2, 538: 2/2, 543: 2/2, 553: 1/2, 555: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 42-47 | `tesseract::DENORM::DENORM(tesseract::DENORM const&)` |
| 157-205 | `tesseract::ComputeRunlengthImage(tesseract::TBOX const&, std::vector<std::vector<int, std::allocator<int> >, std::allocator<std::vector<int, std::allocator<int> > > > const&, std::vector<std::vector<int, std::allocator<int> >, std::allocator<std::vector<int, std::allocator<int> > > > const&, tesseract::GENERIC_2D_ARRAY<int>*)` |
| 226-259 | `tesseract::ComputeEdgeDensityProfiles(tesseract::TBOX const&, tesseract::GENERIC_2D_ARRAY<int> const&, std::vector<float, std::allocator<float> >&, std::vector<float, std::allocator<float> >&)` |
| 272-305 | `tesseract::DENORM::SetupNonLinear(tesseract::DENORM const*, tesseract::TBOX const&, float, float, float, float, std::vector<std::vector<int, std::allocator<int> >, std::allocator<std::vector<int, std::allocator<int> > > > const&, std::vector<std::vector<int, std::allocator<int> >, std::allocator<std::vector<int, std::allocator<int> > > > const&)` |
| 309-315 | `tesseract::DENORM::LocalNormTransform(tesseract::TPOINT const&, tesseract::TPOINT*) const` |
| 316-332 | `tesseract::DENORM::LocalNormTransform(tesseract::FCOORD const&, tesseract::FCOORD*) const` |
| 339-345 | `tesseract::DENORM::NormTransform(tesseract::DENORM const*, tesseract::TPOINT const&, tesseract::TPOINT*) const` |
| 346-357 | `tesseract::DENORM::NormTransform(tesseract::DENORM const*, tesseract::FCOORD const&, tesseract::FCOORD*) const` |
| 361-367 | `tesseract::DENORM::LocalDenormTransform(tesseract::TPOINT const&, tesseract::TPOINT*) const` |
| 438-511 | `tesseract::DENORM::XHeightRange(int, tesseract::UNICHARSET const&, tesseract::TBOX const&, float*, float*, float*) const` |
| 514-547 | `tesseract::DENORM::Print() const` |

### `src/ccstruct/normalis.h`

Lines: 8/22 (36.4%).

Unexecuted branches (line: unhit/total): 250: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 237-239 | `tesseract::DENORM::pix() const` |
| 243-245 | `tesseract::DENORM::inverse() const` |
| 249-254 | `tesseract::DENORM::RootDenorm() const` |
| 259-261 | `tesseract::DENORM::x_scale() const` |
| 262-264 | `tesseract::DENORM::y_scale() const` |
| 265-267 | `tesseract::DENORM::block() const` |

### `src/ccstruct/ocrblock.cpp`

Lines: 123/237 (51.9%).

Unexecuted branches (line: unhit/total): 43: 1/2, 47: 1/2, 48: 1/2, 56: 1/2, 57: 1/2, 59: 5/8, 60: 5/8, 61: 5/8, 62: 5/8, 91: 1/2, 92: 1/4, 93: 3/6, 116: 2/2, 118: 2/2, 131: 2/2, 135: 2/2, 137: 2/2, 139: 2/2, 141: 4/4, 143: 2/2, 144: 4/4, 147: 2/2, 148: 2/2, 149: 8/8, 150: 8/8, 151: 2/2, 152: 2/2, 153: 8/8, 154: 8/8, 192: 2/2, 194: 2/2, 195: 4/4, 196: 2/2, 197: 2/2, 198: 2/2, 199: 2/2, 201: 2/2, 202: 2/2, 203: 6/6, 204: 2/2, 206: 2/2, 207: 2/2, 208: 2/2, 209: 6/6, 210: 2/2, 212: 2/2, 231: 2/2, 256: 1/2, 257: 2/6, 260: 1/2, 262: 2/2, 287: 1/2, 288: 2/6, 291: 1/2, 293: 2/2, 331: 1/6, 336: 1/2, 344: 1/2, 349: 1/2, 351: 1/2, 352: 1/2, 353: 2/4, 354: 1/2, 355: 2/6, 356: 1/2, 357: 1/2, 360: 2/2, 363: 2/2, 373: 1/2, 374: 2/6, 377: 1/2, 379: 1/2, 380: 1/2, 382: 1/2, 384: 2/2, 387: 2/2, 392: 1/2, 394: 1/2, 395: 1/2, 412: 2/2, 413: 6/6, 416: 2/2, 417: 6/6, 421: 2/2, 422: 4/4, 425: 2/2, 429: 2/2, 441: 2/2, 442: 2/2, 443: 6/6, 445: 2/2, 446: 6/6, 449: 2/2, 450: 6/6, 452: 2/2, 453: 2/2, 454: 2/2, 455: 2/2, 478: 1/2, 479: 2/6, 481: 2/6, 485: 1/2, 486: 2/6, 489: 1/2, 491: 1/2, 492: 2/6, 493: 1/2, 494: 1/2, 498: 1/2, 499: 1/2, 504: 1/2, 508: 1/2, 509: 1/2, 510: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 71-74 | `tesseract::decreasing_top_order(tesseract::ROW const*, tesseract::ROW const*)` |
| 115-119 | `tesseract::BLOCK::sort_rows()` |
| 128-155 | `tesseract::BLOCK::compress()` |
| 175-180 | `tesseract::BLOCK::compress(tesseract::ICOORD)` |
| 188-214 | `tesseract::BLOCK::print(_IO_FILE*, bool)` |
| 222-238 | `tesseract::BLOCK::operator=(tesseract::BLOCK const&)` |
| 407-431 | `tesseract::PrintSegmentationStats(tesseract::BLOCK_LIST*)` |
| 440-459 | `tesseract::ExtractBlobsFromSegmentation(tesseract::BLOCK_LIST*, tesseract::C_BLOB_LIST*)` |

### `src/ccstruct/ocrblock.h`

Lines: 45/54 (83.3%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 93-95 | `tesseract::BLOCK::space() const` |
| 107-109 | `tesseract::BLOCK::set_cell_over_xheight(float)` |
| 147-149 | `tesseract::BLOCK::median_size() const` |
| 155-157 | `tesseract::BLOCK::render_mask(tesseract::TBOX*)` |

### `src/ccstruct/ocrpara.cpp`

Lines: 22/43 (51.2%).

Unexecuted branches (line: unhit/total): 33: 4/4, 46: 1/4, 60: 1/4, 74: 1/2, 77: 2/4, 81: 1/4, 90: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 32-43 | `tesseract::ParagraphJustificationToString(tesseract::ParagraphJustification)` |
| 85-91 | `tesseract::ParagraphModel::ToString[abi:cxx11]() const` |

### `src/ccstruct/ocrpara.h`

Lines: 36/36 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/ccstruct/ocrrow.cpp`

Lines: 55/92 (59.8%).

Unexecuted branches (line: unhit/total): 45: 1/2, 76: 1/2, 87: 1/2, 88: 1/4, 89: 3/6, 102: 1/2, 106: 2/4, 108: 1/2, 109: 1/2, 110: 1/4, 112: 1/2, 113: 1/2, 114: 2/2, 116: 2/2, 120: 1/2, 123: 1/4, 125: 1/4, 126: 1/2, 129: 1/2, 131: 1/4, 132: 1/2, 135: 1/2, 138: 3/6, 151: 2/2, 153: 6/6, 154: 2/2, 158: 2/2, 231: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 148-159 | `tesseract::ROW::move(tesseract::ICOORD)` |
| 167-176 | `tesseract::ROW::print() const` |
| 223-241 | `tesseract::ROW::operator=(tesseract::ROW const&)` |

### `src/ccstruct/ocrrow.h`

Lines: 31/36 (86.1%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 75-77 | `tesseract::ROW::body_size() const` |
| 110-112 | `tesseract::ROW::set_has_drop_cap(bool)` |

### `src/ccstruct/otsuthr.cpp`

Lines: 68/76 (89.5%).

Unexecuted branches (line: unhit/total): 52: 1/2, 56: 1/4, 65: 1/2, 68: 1/2, 73: 2/2, 74: 2/2, 82: 1/2, 150: 1/2, 153: 1/2

Unexecuted functions:

None.

### `src/ccstruct/pageres.cpp`

Lines: 575/1057 (54.4%).

Unexecuted branches (line: unhit/total): 80: 1/2, 81: 1/2, 82: 1/2, 83: 2/6, 84: 3/4, 85: 2/4, 97: 1/2, 98: 1/2, 109: 2/6, 110: 5/8, 121: 1/2, 122: 1/2, 135: 2/6, 136: 4/6, 139: 3/4, 142: 1/2, 143: 1/2, 144: 1/2, 145: 2/4, 146: 1/4, 150: 1/2, 151: 2/8, 157: 1/2, 159: 1/2, 160: 1/2, 161: 1/8, 166: 1/2, 168: 2/2, 172: 4/6, 173: 1/2, 174: 4/6, 177: 1/2, 183: 1/2, 189: 2/2, 190: 2/2, 191: 6/6, 192: 2/2, 196: 2/2, 197: 6/6, 199: 2/2, 200: 6/6, 202: 2/2, 203: 6/6, 207: 2/2, 208: 2/2, 209: 6/6, 211: 2/2, 212: 2/2, 213: 2/2, 214: 2/2, 219: 2/2, 220: 2/2, 221: 6/6, 223: 8/8, 225: 4/4, 226: 2/2, 232: 2/2, 233: 6/6, 237: 2/2, 238: 6/6, 242: 2/2, 245: 2/2, 246: 2/2, 247: 6/6, 285: 1/2, 286: 4/4, 315: 1/2, 316: 2/2, 317: 1/6, 329: 4/4, 330: 1/2, 339: 3/4, 361: 3/4, 362: 3/4, 365: 2/4, 368: 1/2, 371: 1/2, 372: 1/2, 373: 4/6, 375: 1/2, 376: 1/2, 378: 3/4, 398: 1/2, 410: 1/2, 411: 2/4, 413: 1/2, 414: 1/2, 425: 2/2, 426: 2/2, 428: 2/2, 430: 2/2, 431: 2/2, 433: 2/2, 434: 6/6, 436: 2/2, 438: 2/2, 446: 2/2, 447: 8/8, 449: 2/2, 459: 4/4, 466: 4/4, 467: 2/2, 468: 2/2, 471: 2/2, 473: 6/6, 475: 4/4, 476: 4/4, 487: 6/6, 488: 4/4, 489: 14/14, 490: 2/2, 491: 2/2, 494: 2/2, 496: 6/6, 499: 4/4, 500: 2/2, 509: 2/2, 522: 6/6, 526: 2/2, 527: 2/2, 529: 2/2, 531: 8/8, 546: 6/6, 547: 4/4, 548: 2/2, 549: 2/2, 550: 2/2, 551: 2/2, 555: 2/2, 557: 2/2, 562: 6/6, 566: 6/6, 581: 2/2, 586: 2/2, 587: 2/2, 591: 2/2, 598: 2/2, 605: 2/2, 608: 2/2, 617: 4/6, 618: 1/2, 619: 3/4, 634: 1/2, 642: 2/2, 645: 2/2, 647: 2/2, 649: 2/2, 650: 2/2, 657: 2/2, 664: 1/2, 665: 1/2, 668: 2/4, 671: 6/6, 673: 2/2, 675: 2/2, 680: 4/4, 681: 2/2, 683: 2/2, 686: 2/2, 687: 2/2, 690: 2/2, 695: 2/2, 696: 2/2, 699: 2/2, 700: 4/4, 702: 2/4, 703: 1/2, 705: 1/2, 709: 1/2, 710: 2/2, 711: 4/4, 713: 2/2, 715: 2/2, 717: 1/2, 718: 2/2, 728: 1/2, 728: 1/2, 728: 1/2, 736: 2/2, 737: 6/6, 738: 4/4, 739: 2/2, 741: 4/4, 743: 2/2, 744: 2/2, 751: 2/2, 753: 2/2, 761: 2/2, 772: 2/2, 789: 1/2, 795: 1/2, 797: 1/2, 800: 1/2, 802: 1/2, 804: 1/2, 806: 1/2, 808: 1/2, 809: 1/2, 814: 1/2, 815: 1/2, 816: 1/2, 817: 1/2, 818: 1/2, 820: 2/2, 822: 1/2, 841: 2/2, 842: 2/2, 844: 2/2, 849: 2/2, 851: 2/2, 852: 2/2, 854: 2/2, 857: 8/8, 858: 2/2, 860: 2/2, 869: 2/2, 870: 4/4, 875: 2/2, 876: 2/2, 883: 2/2, 899: 2/2, 900: 2/2, 901: 6/6, 902: 2/2, 913: 1/2, 914: 1/2, 917: 3/4, 919: 1/2, 920: 1/2, 921: 1/2, 922: 1/2, 927: 1/2, 935: 3/4, 943: 3/6, 944: 1/2, 961: 2/2, 962: 2/2, 964: 2/2, 965: 2/2, 977: 4/4, 979: 2/2, 982: 6/6, 984: 2/2, 990: 2/2, 992: 6/6, 994: 2/2, 1005: 2/2, 1009: 2/2, 1014: 2/2, 1016: 2/2, 1018: 2/2, 1020: 2/2, 1021: 4/4, 1022: 2/2, 1035: 8/8, 1039: 2/2, 1040: 6/6, 1041: 2/2, 1042: 2/2, 1053: 6/6, 1061: 4/4, 1062: 2/2, 1067: 6/6, 1075: 8/8, 1076: 4/4, 1091: 4/4, 1092: 2/2, 1097: 8/8, 1098: 2/2, 1104: 6/6, 1114: 8/8, 1117: 2/2, 1118: 2/2, 1126: 2/2, 1127: 6/6, 1129: 6/6, 1143: 1/2, 1146: 1/2, 1170: 1/2, 1177: 1/2, 1186: 1/2, 1192: 1/2, 1198: 4/4, 1199: 2/2, 1201: 2/2, 1206: 2/2, 1209: 2/2, 1210: 4/4, 1214: 2/2, 1216: 6/6, 1217: 2/2, 1222: 2/2, 1223: 4/4, 1224: 2/2, 1225: 2/2, 1227: 2/2, 1231: 2/2, 1235: 2/2, 1236: 4/4, 1237: 2/2, 1238: 2/2, 1240: 2/2, 1244: 2/2, 1248: 2/2, 1249: 4/4, 1250: 2/2, 1251: 2/2, 1253: 2/2, 1258: 2/2, 1269: 6/6, 1270: 2/2, 1273: 2/2, 1274: 6/6, 1276: 2/2, 1280: 6/6, 1281: 2/2, 1282: 4/4, 1285: 2/2, 1296: 1/2, 1299: 1/2, 1301: 1/2, 1302: 4/4, 1308: 1/8, 1309: 1/4, 1310: 1/2, 1312: 1/2, 1315: 1/2, 1326: 1/2, 1329: 2/8, 1330: 1/2, 1332: 2/10, 1333: 1/2, 1334: 3/6, 1337: 1/2, 1338: 2/4, 1339: 1/2, 1341: 2/4, 1342: 2/4, 1343: 2/4, 1352: 1/2, 1356: 1/4, 1360: 1/4, 1370: 1/2, 1371: 1/2, 1382: 1/2, 1383: 1/2, 1394: 1/2, 1395: 2/2, 1406: 1/2, 1407: 2/2, 1408: 2/2, 1409: 2/2, 1410: 2/2, 1411: 2/2, 1412: 2/2, 1413: 2/2, 1414: 2/2, 1421: 1/4, 1422: 1/2, 1426: 2/4, 1434: 1/2, 1436: 3/6, 1443: 4/6, 1446: 1/2, 1447: 3/6, 1453: 4/6, 1456: 1/2, 1457: 1/2, 1458: 1/2, 1459: 1/2, 1463: 1/2, 1468: 1/2, 1472: 1/2, 1473: 1/2, 1474: 1/2, 1475: 1/2, 1476: 1/2, 1478: 4/6, 1484: 1/4, 1485: 2/4, 1489: 1/4, 1490: 2/4, 1493: 1/4, 1495: 1/2, 1497: 1/2, 1499: 1/2, 1504: 1/2, 1508: 1/2, 1511: 1/2, 1516: 2/4, 1518: 2/4, 1519: 1/2, 1526: 3/4, 1531: 1/2, 1532: 3/6, 1537: 4/6, 1538: 2/4, 1542: 1/2, 1543: 3/6, 1549: 4/6, 1550: 2/4, 1551: 1/2, 1558: 6/6, 1560: 2/2, 1563: 2/2, 1565: 10/10, 1567: 2/2, 1568: 4/4, 1570: 10/10, 1572: 2/2, 1597: 1/2, 1629: 1/6, 1638: 1/2, 1643: 1/2, 1644: 2/6, 1688: 4/6, 1724: 2/4, 1757: 2/6, 1791: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 68-71 | `tesseract::StopperAmbigThreshold(double, double)` |
| 187-250 | `tesseract::WERD_RES::operator=(tesseract::WERD_RES const&)` |
| 422-440 | `tesseract::WERD_RES::InsertSeam(int, tesseract::SEAM*)` |
| 444-454 | `tesseract::WERD_RES::AlternativeChoiceAdjustmentsWorseThan(float) const` |
| 458-460 | `tesseract::WERD_RES::IsAmbiguous()` |
| 464-482 | `tesseract::WERD_RES::StatesAllValid()` |
| 486-503 | `tesseract::WERD_RES::DebugWordChoices(bool, char const*)` |
| 506-514 | `tesseract::WERD_RES::DebugTopChoice(char const*) const` |
| 521-571 | `tesseract::WERD_RES::FilterWordChoices(int)` |
| 573-612 | `tesseract::WERD_RES::ComputeAdaptionThresholds(float, float, float, float, float*)` |
| 734-745 | `tesseract::WERD_RES::PrintBestChoices() const` |
| 749-758 | `tesseract::WERD_RES::GetBlobsWidth(int, int) const` |
| 760-765 | `tesseract::WERD_RES::GetBlobsGap(unsigned int) const` |
| 771-777 | `tesseract::WERD_RES::GetBlobChoice(unsigned int) const` |
| 782-784 | `tesseract::WERD_RES::GetBlobChoices(int) const` |
| 827-836 | `tesseract::WERD_RES::ReplaceBestChoice(tesseract::WERD_CHOICE*)` |
| 840-864 | `tesseract::WERD_RES::RebuildBestState()` |
| 868-879 | `tesseract::WERD_RES::CloneChoppedToRebuild()` |
| 882-887 | `tesseract::WERD_RES::SetupBoxWord()` |
| 891-893 | `tesseract::WERD_RES::SetScriptPositions()` |
| 898-904 | `tesseract::WERD_RES::SetAllScriptPositions(tesseract::ScriptPos)` |
| 959-967 | `tesseract::WERD_RES::BestChoiceToCorrectText()` |
| 974-1000 | `tesseract::WERD_RES::ConditionalBlobMerge(std::function<int (int, int)> const&, std::function<bool (tesseract::TBOX const&, tesseract::TBOX const&)> const&)` |
| 1004-1025 | `tesseract::WERD_RES::MergeAdjacentBlobs(unsigned int)` |
| 1033-1046 | `tesseract::is_simple_quote(std::basic_string_view<char, std::char_traits<char> >)` |
| 1050-1057 | `tesseract::WERD_RES::BothQuotes(int, int)` |
| 1060-1068 | `tesseract::WERD_RES::fix_quotes()` |
| 1072-1080 | `tesseract::WERD_RES::BothHyphens(int, int)` |
| 1084-1086 | `tesseract::WERD_RES::HyphenBoxesOverlap(tesseract::TBOX const&, tesseract::TBOX const&)` |
| 1090-1099 | `tesseract::WERD_RES::fix_hyphens()` |
| 1103-1109 | `tesseract::WERD_RES::BothSpaces(int, int)` |
| 1112-1120 | `tesseract::WERD_RES::merge_tess_fails()` |
| 1124-1135 | `tesseract::WERD_RES::PiecesAllNatural(int, int) const` |
| 1197-1260 | `tesseract::PAGE_RES_IT::cmp(tesseract::PAGE_RES_IT const&) const` |
| 1266-1288 | `tesseract::PAGE_RES_IT::InsertSimpleCloneWord(tesseract::WERD_RES const&, tesseract::WERD*)` |
| 1556-1575 | `tesseract::PAGE_RES_IT::MakeCurrentWordFuzzy()` |
| 1777-1794 | `tesseract::PAGE_RES_IT::rej_stat_word()` |

### `src/ccstruct/pageres.h`

Lines: 79/98 (80.6%).

Unexecuted branches (line: unhit/total): 104: 2/2, 355: 2/2, 366: 3/6, 370: 1/2, 374: 3/4, 392: 3/6, 399: 4/8, 405: 1/2, 409: 1/4, 418: 4/8, 424: 1/2, 428: 1/4, 672: 1/4, 673: 1/4, 700: 1/4, 701: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 103-105 | `tesseract::PAGE_RES::PAGE_RES()` |
| 352-356 | `tesseract::WERD_RES::WERD_RES(tesseract::WERD_RES const&)` |
| 778-780 | `tesseract::PAGE_RES_IT::next_word() const` |
| 784-786 | `tesseract::PAGE_RES_IT::next_block() const` |

### `src/ccstruct/pdblock.cpp`

Lines: 39/133 (29.3%).

Unexecuted branches (line: unhit/total): 49: 1/2, 51: 1/2, 52: 1/2, 55: 1/2, 56: 1/2, 58: 5/8, 59: 5/8, 60: 5/8, 61: 5/8, 76: 2/2, 77: 2/2, 79: 2/2, 80: 2/2, 81: 2/2, 82: 2/2, 83: 2/2, 84: 2/2, 96: 2/2, 99: 8/8, 101: 2/2, 103: 10/10, 120: 2/2, 122: 6/6, 126: 2/2, 128: 6/6, 139: 2/2, 140: 6/6, 141: 2/2, 145: 2/2, 146: 2/2, 147: 2/2, 150: 2/2, 151: 2/2, 152: 2/2, 153: 2/2, 154: 2/2, 157: 6/6, 161: 2/2, 162: 2/2, 167: 2/2, 170: 6/6, 172: 2/2, 249: 2/2, 252: 2/2, 274: 1/2, 291: 2/2, 309: 1/2, 322: 2/2, 323: 2/2, 326: 2/2, 330: 6/6, 340: 2/2, 362: 3/6, 364: 2/2, 368: 1/2, 370: 3/6, 375: 8/8, 377: 2/2, 379: 6/6, 385: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 71-85 | `tesseract::PDBLK::set_sides(tesseract::ICOORDELT_LIST*, tesseract::ICOORDELT_LIST*)` |
| 93-109 | `tesseract::PDBLK::contains(tesseract::ICOORD)` |
| 117-133 | `tesseract::PDBLK::move(tesseract::ICOORD)` |
| 137-176 | `tesseract::PDBLK::render_mask(tesseract::FCOORD const&, tesseract::TBOX*)` |
| 245-259 | `tesseract::PDBLK::operator=(tesseract::PDBLK const&)` |
| 285-294 | `tesseract::BLOCK_RECT_IT::set_to_block(tesseract::PDBLK*)` |
| 321-345 | `tesseract::BLOCK_RECT_IT::forward()` |

### `src/ccstruct/pdblock.h`

Lines: 28/32 (87.5%).

Unexecuted branches (line: unhit/total): 134: 4/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 77-79 | `tesseract::PDBLK::index() const` |
| 133-135 | `tesseract::BLOCK_RECT_IT::cycled_rects() const` |

### `src/ccstruct/points.cpp`

Lines: 12/66 (18.2%).

Unexecuted branches (line: unhit/total): 35: 2/2, 44: 4/4, 48: 4/4, 66: 2/2, 69: 2/2, 75: 4/4, 80: 2/2, 83: 2/2, 86: 2/2, 102: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 32-41 | `tesseract::FCOORD::normalise()` |
| 43-45 | `tesseract::ICOORD::DeSerialize(tesseract::TFile*)` |
| 47-49 | `tesseract::ICOORD::Serialize(tesseract::TFile*) const` |
| 65-71 | `tesseract::sign(int)` |
| 74-76 | `tesseract::ICOORD::Serialize(_IO_FILE*) const` |
| 79-91 | `tesseract::ICOORD::DeSerialize(bool, _IO_FILE*)` |
| 99-119 | `tesseract::ICOORD::setup_render(tesseract::ICOORD*, tesseract::ICOORD*, int*, int*) const` |
| 127-131 | `tesseract::FCOORD::from_direction(unsigned char)` |
| 141-143 | `tesseract::FCOORD::angle_from_direction(unsigned char)` |
| 148-156 | `tesseract::FCOORD::nearest_pt_on_line(tesseract::FCOORD const&, tesseract::FCOORD const&) const` |

### `src/ccstruct/points.h`

Lines: 108/150 (72.0%).

Unexecuted branches (line: unhit/total): 178: 4/4, 718: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 81-83 | `tesseract::ICOORD::length() const` |
| 166-166 | `tesseract::ICOORDELT::ICOORDELT()` |
| 177-181 | `tesseract::ICOORDELT::deep_copy(tesseract::ICOORDELT const*)` |
| 223-229 | `tesseract::FCOORD::pt_to_pt_sqdist(tesseract::FCOORD const&) const` |
| 232-234 | `tesseract::FCOORD::pt_to_pt_dist(tesseract::FCOORD const&) const` |
| 488-494 | `tesseract::operator/=(tesseract::ICOORD&, short)` |
| 520-528 | `tesseract::operator!(tesseract::FCOORD const&)` |
| 568-574 | `tesseract::operator+=(tesseract::FCOORD&, tesseract::FCOORD const&)` |
| 598-604 | `tesseract::operator-=(tesseract::FCOORD&, tesseract::FCOORD const&)` |
| 612-616 | `tesseract::operator%(tesseract::FCOORD const&, tesseract::FCOORD const&)` |
| 636-644 | `tesseract::operator*(tesseract::FCOORD const&, float)` |
| 663-669 | `tesseract::operator*=(tesseract::FCOORD&, float)` |

### `src/ccstruct/polyblk.cpp`

Lines: 85/162 (52.5%).

Unexecuted branches (line: unhit/total): 38: 1/2, 40: 1/2, 41: 1/2, 42: 1/2, 43: 1/2, 49: 1/2, 50: 1/2, 51: 1/2, 52: 5/8, 53: 5/8, 54: 5/8, 55: 5/8, 56: 1/2, 71: 1/2, 90: 1/2, 91: 1/4, 94: 1/2, 110: 2/2, 118: 6/6, 120: 2/2, 122: 2/2, 125: 6/6, 127: 2/2, 129: 2/2, 132: 6/6, 135: 2/2, 136: 4/4, 143: 2/2, 146: 2/2, 155: 2/2, 156: 2/2, 157: 2/2, 161: 2/2, 162: 4/4, 167: 2/2, 171: 2/2, 172: 2/2, 173: 2/2, 177: 2/2, 178: 4/4, 190: 1/2, 194: 1/2, 195: 1/2, 196: 1/4, 197: 1/2, 208: 1/2, 213: 1/2, 214: 1/4, 215: 1/2, 227: 2/2, 232: 2/2, 233: 4/4, 234: 2/2, 290: 2/2, 293: 2/2, 302: 2/2, 303: 2/2, 304: 2/2, 308: 2/2, 309: 4/4, 314: 2/2, 318: 2/2, 319: 2/2, 320: 2/2, 324: 2/2, 325: 4/4, 330: 2/4, 334: 1/2, 335: 1/2, 336: 1/2, 338: 2/6, 346: 4/6, 347: 1/2, 351: 1/4, 352: 1/2, 355: 1/2, 361: 2/6, 364: 2/6, 366: 1/2, 367: 2/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 104-138 | `tesseract::POLY_BLOCK::winding_number(tesseract::ICOORD const&)` |
| 141-180 | `tesseract::POLY_BLOCK::contains(tesseract::POLY_BLOCK*)` |
| 225-235 | `tesseract::POLY_BLOCK::move(tesseract::ICOORD)` |
| 288-327 | `tesseract::POLY_BLOCK::overlap(tesseract::POLY_BLOCK*)` |

### `src/ccstruct/polyblk.h`

Lines: 12/12 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/ccstruct/quadlsq.cpp`

Lines: 47/64 (73.4%).

Unexecuted branches (line: unhit/total): 77: 2/2, 108: 2/6, 111: 2/4, 131: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 76-90 | `tesseract::QLSQ::remove(double, double)` |

### `src/ccstruct/quadlsq.h`

Lines: 9/9 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/ccstruct/quadratc.h`

Lines: 14/14 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/ccstruct/quspline.cpp`

Lines: 131/180 (72.8%).

Unexecuted branches (line: unhit/total): 51: 1/2, 52: 1/4, 80: 1/2, 83: 2/4, 84: 2/4, 85: 2/6, 96: 1/2, 103: 1/2, 106: 1/4, 111: 1/2, 114: 1/2, 116: 1/6, 120: 1/2, 122: 1/2, 127: 1/2, 177: 1/2, 178: 1/4, 186: 1/2, 297: 2/2, 298: 2/2, 300: 2/2, 328: 1/2, 329: 1/4, 353: 1/2, 354: 1/2, 392: 2/2, 400: 2/2, 401: 2/2, 404: 2/2, 407: 2/2, 409: 2/2, 414: 5/5, 416: 2/2, 419: 2/2, 422: 2/2, 425: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 136-142 | `tesseract::QSPLINE::QSPLINE(tesseract::QSPLINE const&)` |
| 144-152 | `tesseract::QSPLINE::QSPLINE(tesseract::QSPLINE&&)` |
| 290-301 | `tesseract::QSPLINE::overlap(tesseract::QSPLINE*, double)` |
| 391-426 | `tesseract::QSPLINE::plot(tesseract::Image) const` |

### `src/ccstruct/quspline.h`

Lines: 5/5 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/ccstruct/ratngs.cpp`

Lines: 42/397 (10.6%).

Unexecuted branches (line: unhit/total): 155: 2/2, 156: 2/2, 157: 2/2, 168: 2/2, 170: 2/2, 180: 2/2, 181: 6/6, 183: 2/2, 195: 5/5, 218: 2/2, 219: 4/4, 220: 2/2, 221: 2/2, 222: 2/2, 224: 2/2, 242: 2/2, 245: 2/2, 248: 2/2, 249: 2/2, 276: 2/2, 277: 2/2, 278: 2/2, 279: 2/2, 280: 2/2, 289: 2/2, 311: 2/2, 312: 2/2, 327: 2/2, 329: 2/2, 330: 2/2, 332: 2/2, 336: 2/2, 351: 2/2, 356: 2/2, 371: 6/6, 374: 6/6, 381: 8/8, 386: 8/8, 395: 2/2, 396: 2/2, 397: 2/2, 401: 2/2, 402: 2/2, 413: 2/2, 415: 4/4, 430: 1/2, 436: 1/2, 450: 2/2, 464: 2/2, 465: 2/2, 469: 2/2, 476: 2/2, 480: 2/2, 483: 2/2, 486: 2/2, 488: 6/6, 501: 1/2, 531: 2/2, 534: 8/8, 541: 2/2, 544: 2/2, 545: 2/2, 546: 2/2, 549: 4/4, 552: 2/2, 553: 6/6, 560: 2/2, 561: 2/2, 562: 2/2, 563: 2/2, 566: 2/2, 568: 2/2, 570: 4/4, 571: 4/4, 579: 6/6, 580: 4/4, 582: 2/2, 583: 6/6, 585: 4/4, 587: 2/2, 594: 2/2, 606: 2/2, 611: 2/2, 613: 4/4, 615: 2/2, 619: 2/2, 621: 4/4, 634: 2/2, 635: 2/2, 636: 2/2, 639: 2/2, 641: 2/2, 645: 2/2, 653: 2/2, 654: 2/2, 658: 2/2, 667: 2/2, 669: 2/2, 679: 2/2, 692: 2/2, 698: 2/2, 702: 2/2, 706: 2/2, 710: 2/2, 719: 2/2, 776: 2/2, 780: 2/2, 782: 2/2, 783: 2/2, 786: 2/2, 787: 2/2, 788: 4/4, 807: 2/2, 808: 2/2, 811: 2/2, 812: 2/2, 814: 2/2, 815: 2/2, 816: 6/6, 817: 2/2, 818: 2/2, 819: 2/2, 822: 2/2, 823: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 114-129 | `tesseract::BLOB_CHOICE::BLOB_CHOICE(tesseract::BLOB_CHOICE const&)` |
| 132-149 | `tesseract::BLOB_CHOICE::operator=(tesseract::BLOB_CHOICE const&)` |
| 153-174 | `tesseract::BLOB_CHOICE::PosAndSizeAgree(tesseract::BLOB_CHOICE const&, float, bool) const` |
| 178-188 | `tesseract::FindMatchingChoice(int, tesseract::BLOB_CHOICE_LIST*)` |
| 190-192 | `tesseract::WERD_CHOICE::permuter_name(unsigned char)` |
| 194-206 | `tesseract::ScriptPosToString(tesseract::ScriptPos)` |
| 214-227 | `tesseract::WERD_CHOICE::WERD_CHOICE(char const*, tesseract::UNICHARSET const&)` |
| 239-261 | `tesseract::WERD_CHOICE::init(char const*, char const*, float, float, unsigned char)` |
| 268-270 | `tesseract::WERD_CHOICE::permuter_name() const` |
| 275-283 | `tesseract::WERD_CHOICE::blob_choices(unsigned int, tesseract::MATRIX*) const` |
| 287-294 | `tesseract::WERD_CHOICE::MatrixCoord(unsigned int) const` |
| 298-303 | `tesseract::WERD_CHOICE::set_blob_choice(unsigned int, int, tesseract::BLOB_CHOICE const*)` |
| 310-317 | `tesseract::WERD_CHOICE::contains_unichar_id(int) const` |
| 326-343 | `tesseract::WERD_CHOICE::remove_unichar_ids(unsigned int, int)` |
| 350-359 | `tesseract::WERD_CHOICE::reverse_and_mirror_unichar_ids()` |
| 368-377 | `tesseract::WERD_CHOICE::punct_stripped(unsigned int*, unsigned int*) const` |
| 379-392 | `tesseract::WERD_CHOICE::GetNonSuperscriptSpan(int*, int*) const` |
| 394-405 | `tesseract::WERD_CHOICE::shallow_copy(unsigned int, unsigned int) const` |
| 412-420 | `tesseract::WERD_CHOICE::has_rtl_unichar_id() const` |
| 448-454 | `tesseract::WERD_CHOICE::append_unichar_id(int, int, float, float)` |
| 463-492 | `tesseract::WERD_CHOICE::operator+=(tesseract::WERD_CHOICE const&)` |
| 529-590 | `tesseract::WERD_CHOICE::SetScriptPositions(bool, tesseract::TWERD*, int)` |
| 593-597 | `tesseract::WERD_CHOICE::SetAllScriptPositions(tesseract::ScriptPos)` |
| 600-629 | `tesseract::WERD_CHOICE::ScriptPositionOf(bool, tesseract::UNICHARSET const&, tesseract::TBOX const&, int)` |
| 632-662 | `tesseract::WERD_CHOICE::GetTopScriptID() const` |
| 665-674 | `tesseract::WERD_CHOICE::UpdateStateForSplit(int)` |
| 677-683 | `tesseract::WERD_CHOICE::TotalOfStates() const` |
| 690-714 | `tesseract::WERD_CHOICE::print(char const*) const` |
| 717-723 | `tesseract::WERD_CHOICE::print_state(char const*) const` |
| 774-793 | `tesseract::EqualIgnoringCaseAndTerminalPunct(tesseract::WERD_CHOICE const&, tesseract::WERD_CHOICE const&)` |
| 805-824 | `tesseract::print_ratings_list(char const*, tesseract::BLOB_CHOICE_LIST*, tesseract::UNICHARSET const&)` |

### `src/ccstruct/ratngs.h`

Lines: 112/197 (56.9%).

Unexecuted branches (line: unhit/total): 141: 4/4, 142: 2/2, 165: 4/4, 174: 2/2, 179: 8/8, 273: 1/2, 276: 1/2, 285: 1/2, 286: 1/2, 317: 1/2, 383: 2/2, 491: 2/2, 492: 4/4, 493: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 91-93 | `tesseract::BLOB_CHOICE::fontinfo_id() const` |
| 94-96 | `tesseract::BLOB_CHOICE::fontinfo_id2() const` |
| 119-121 | `tesseract::BLOB_CHOICE::script_id() const` |
| 125-127 | `tesseract::BLOB_CHOICE::min_xheight() const` |
| 128-130 | `tesseract::BLOB_CHOICE::max_xheight() const` |
| 131-133 | `tesseract::BLOB_CHOICE::yshift() const` |
| 137-139 | `tesseract::BLOB_CHOICE::IsAdapted() const` |
| 140-143 | `tesseract::BLOB_CHOICE::IsClassified() const` |
| 145-147 | `tesseract::BLOB_CHOICE::set_unichar_id(int)` |
| 148-150 | `tesseract::BLOB_CHOICE::set_rating(float)` |
| 151-153 | `tesseract::BLOB_CHOICE::set_certainty(float)` |
| 161-163 | `tesseract::BLOB_CHOICE::set_classifier(tesseract::BlobChoiceClassifier)` |
| 164-168 | `tesseract::BLOB_CHOICE::deep_copy(tesseract::BLOB_CHOICE const*)` |
| 173-180 | `tesseract::BLOB_CHOICE::print(tesseract::UNICHARSET const*) const` |
| 300-302 | `tesseract::WERD_CHOICE::adjust_factor() const` |
| 303-305 | `tesseract::WERD_CHOICE::set_adjust_factor(float)` |
| 328-330 | `tesseract::WERD_CHOICE::certainty(unsigned int) const` |
| 354-357 | `tesseract::WERD_CHOICE::set_unichar_id(int, unsigned int)` |
| 358-360 | `tesseract::WERD_CHOICE::dangerous_ambig_found() const` |
| 364-366 | `tesseract::WERD_CHOICE::set_rating(float)` |
| 382-392 | `tesseract::WERD_CHOICE::double_the_size()` |
| 468-470 | `tesseract::WERD_CHOICE::remove_unichar_id(unsigned int)` |
| 489-496 | `tesseract::WERD_CHOICE::debug_string[abi:cxx11]() const` |
| 536-539 | `tesseract::WERD_CHOICE::unichar_string[abi:cxx11]() const` |
| 543-546 | `tesseract::WERD_CHOICE::unichar_lengths[abi:cxx11]() const` |
| 571-573 | `tesseract::WERD_CHOICE::print() const` |

### `src/ccstruct/rect.cpp`

Lines: 81/111 (73.0%).

Unexecuted branches (line: unhit/total): 48: 1/2, 59: 4/4, 63: 4/4, 72: 1/2, 73: 1/2, 74: 1/2, 75: 1/2, 156: 1/2, 179: 4/4, 180: 4/4, 181: 4/4, 182: 4/4, 188: 2/2, 191: 2/2, 199: 2/2, 202: 2/2, 269: 4/4, 273: 2/2, 274: 6/6

Unexecuted functions:

| Lines | Function |
|---:|---|
| 58-60 | `tesseract::TBOX::DeSerialize(tesseract::TFile*)` |
| 62-64 | `tesseract::TBOX::Serialize(tesseract::TFile*) const` |
| 177-184 | `tesseract::TBOX::print_to_str(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >&) const` |
| 187-195 | `tesseract::TBOX::Serialize(_IO_FILE*) const` |
| 198-206 | `tesseract::TBOX::DeSerialize(bool, _IO_FILE*)` |
| 268-270 | `tesseract::TBOX::x_almost_equal(tesseract::TBOX const&, int) const` |
| 272-275 | `tesseract::TBOX::almost_equal(tesseract::TBOX const&, int) const` |

### `src/ccstruct/rect.h`

Lines: 130/150 (86.7%).

Unexecuted branches (line: unhit/total): 65: 1/4, 213: 1/2, 379: 2/6, 385: 2/6, 398: 1/2, 399: 3/6, 490: 1/2, 492: 6/6

Unexecuted functions:

| Lines | Function |
|---:|---|
| 150-153 | `tesseract::TBOX::move_bottom_edge(short)` |
| 170-174 | `tesseract::TBOX::move(tesseract::ICOORD)` |
| 188-198 | `tesseract::TBOX::scale(float)` |
| 289-291 | `tesseract::TBOX::print() const` |

### `src/ccstruct/rejctmap.cpp`

Lines: 9/132 (6.8%).

Unexecuted branches (line: unhit/total): 28: 2/2, 29: 2/2, 30: 2/2, 31: 2/2, 32: 2/2, 33: 2/2, 34: 2/2, 35: 2/2, 36: 2/2, 38: 2/2, 39: 2/2, 40: 2/2, 41: 2/2, 42: 2/2, 43: 2/2, 44: 2/2, 45: 2/2, 46: 2/2, 47: 2/2, 48: 2/2, 49: 2/2, 50: 2/2, 51: 2/2, 52: 2/2, 53: 2/2, 54: 2/2, 56: 2/2, 68: 1/2, 74: 2/2, 75: 2/2, 83: 2/2, 84: 2/2, 92: 2/2, 93: 2/2, 103: 2/2, 104: 2/2, 107: 2/2, 114: 2/2, 121: 2/2, 128: 2/2, 134: 2/2, 140: 2/2, 141: 2/2, 148: 2/2, 149: 2/2, 156: 2/2, 157: 2/2, 164: 2/2, 165: 2/2, 172: 2/2, 173: 2/2, 180: 2/2, 181: 2/2, 188: 2/2, 189: 2/2, 196: 2/2, 197: 2/2, 204: 2/2, 205: 2/2, 212: 2/2, 213: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 27-57 | `tesseract::REJ::full_print(_IO_FILE*) const` |
| 72-80 | `tesseract::REJMAP::accept_count() const` |
| 82-89 | `tesseract::REJMAP::recoverable_rejects() const` |
| 91-98 | `tesseract::REJMAP::quality_recoverable_rejects() const` |
| 100-110 | `tesseract::REJMAP::remove_pos(unsigned int)` |
| 112-118 | `tesseract::REJMAP::print(_IO_FILE*) const` |
| 120-125 | `tesseract::REJMAP::full_print(_IO_FILE*) const` |
| 127-131 | `tesseract::REJMAP::rej_word_small_xht()` |
| 133-137 | `tesseract::REJMAP::rej_word_tess_failure()` |
| 139-145 | `tesseract::REJMAP::rej_word_not_tess_accepted()` |
| 147-153 | `tesseract::REJMAP::rej_word_contains_blanks()` |
| 155-161 | `tesseract::REJMAP::rej_word_bad_permuter()` |
| 163-169 | `tesseract::REJMAP::rej_word_xht_fixup()` |
| 171-177 | `tesseract::REJMAP::rej_word_no_alphanums()` |
| 179-185 | `tesseract::REJMAP::rej_word_mostly_rej()` |
| 187-193 | `tesseract::REJMAP::rej_word_bad_quality()` |
| 195-201 | `tesseract::REJMAP::rej_word_doc_rej()` |
| 203-209 | `tesseract::REJMAP::rej_word_block_rej()` |
| 211-217 | `tesseract::REJMAP::rej_word_row_rej()` |

### `src/ccstruct/rejctmap.h`

Lines: 2/98 (2.0%).

Unexecuted branches (line: unhit/total): 122: 2/2, 124: 2/2, 126: 2/2, 134: 4/4, 135: 6/6, 136: 6/6, 141: 2/2, 142: 6/6, 146: 4/4, 147: 6/6, 155: 6/6, 156: 2/2, 160: 2/2, 161: 4/4, 162: 2/2, 166: 2/2, 167: 4/4, 172: 2/2, 175: 4/4, 176: 4/4, 181: 4/4, 182: 4/4, 183: 4/4, 184: 4/4, 185: 2/2, 304: 4/4, 329: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 102-104 | `tesseract::REJ::set_flag(tesseract::REJ_FLAGS)` |
| 117-119 | `tesseract::REJ::flag(tesseract::REJ_FLAGS) const` |
| 121-131 | `tesseract::REJ::display_char() const` |
| 133-137 | `tesseract::REJ::perm_rejected() const` |
| 140-143 | `tesseract::REJ::rej_before_nn_accept() const` |
| 145-148 | `tesseract::REJ::rej_between_nn_and_mm() const` |
| 150-152 | `tesseract::REJ::rej_between_mm_and_quality_accept() const` |
| 154-157 | `tesseract::REJ::rej_between_quality_and_minimal_rej_accept() const` |
| 159-163 | `tesseract::REJ::rej_before_mm_accept() const` |
| 165-168 | `tesseract::REJ::rej_before_quality_accept() const` |
| 171-178 | `tesseract::REJ::rejected() const` |
| 180-186 | `tesseract::REJ::accept_if_good_quality() const` |
| 188-190 | `tesseract::REJ::setrej_tess_failure()` |
| 192-194 | `tesseract::REJ::setrej_small_xht()` |
| 224-227 | `tesseract::REJ::setrej_not_tess_accepted()` |
| 229-232 | `tesseract::REJ::setrej_contains_blanks()` |
| 234-236 | `tesseract::REJ::setrej_bad_permuter()` |
| 246-248 | `tesseract::REJ::setrej_no_alphanums()` |
| 250-252 | `tesseract::REJ::setrej_mostly_rej()` |
| 254-256 | `tesseract::REJ::setrej_xht_fixup()` |
| 258-260 | `tesseract::REJ::setrej_bad_quality()` |
| 262-264 | `tesseract::REJ::setrej_doc_rej()` |
| 266-268 | `tesseract::REJ::setrej_block_rej()` |
| 270-272 | `tesseract::REJ::setrej_row_rej()` |
| 294-297 | `tesseract::REJ::setrej_minimal_rej_accept()` |
| 299-301 | `tesseract::REJ::accepted() const` |
| 303-305 | `tesseract::REJ::recoverable() const` |
| 326-331 | `tesseract::REJMAP::operator[](unsigned int) const` |
| 333-335 | `tesseract::REJMAP::length() const` |
| 339-341 | `tesseract::REJMAP::reject_count() const` |

### `src/ccstruct/seam.cpp`

Lines: 10/128 (7.8%).

Unexecuted branches (line: unhit/total): 35: 2/2, 36: 4/4, 47: 4/4, 56: 2/2, 57: 2/2, 61: 2/2, 64: 2/2, 65: 2/2, 76: 2/2, 80: 2/2, 84: 6/6, 86: 6/6, 91: 4/4, 93: 6/6, 97: 2/2, 107: 2/2, 123: 2/2, 129: 2/2, 134: 2/2, 136: 2/2, 147: 2/2, 149: 2/2, 159: 2/2, 161: 2/2, 183: 2/2, 190: 4/4, 191: 2/2, 207: 2/2, 211: 2/2, 213: 4/4, 216: 2/2, 225: 2/2, 232: 2/2, 240: 2/2, 243: 2/2, 249: 2/2, 267: 1/2, 268: 1/2, 271: 4/6

Unexecuted functions:

| Lines | Function |
|---:|---|
| 33-39 | `tesseract::SEAM::bounding_box() const` |
| 44-48 | `tesseract::SEAM::IsHealthy(tesseract::TBLOB const&, int, int) const` |
| 54-70 | `tesseract::SEAM::PrepareToInsertSeam(std::vector<tesseract::SEAM*, std::allocator<tesseract::SEAM*> > const&, std::vector<tesseract::TBLOB*, std::allocator<tesseract::TBLOB*> > const&, int, bool)` |
| 74-102 | `tesseract::SEAM::FindBlobWidth(std::vector<tesseract::TBLOB*, std::allocator<tesseract::TBLOB*> > const&, int, bool)` |
| 106-118 | `tesseract::SEAM::ApplySeam(bool, tesseract::TBLOB*, tesseract::TBLOB*) const` |
| 122-141 | `tesseract::SEAM::UndoSeam(tesseract::TBLOB*, tesseract::TBLOB*) const` |
| 144-154 | `tesseract::SEAM::Print(char const*) const` |
| 158-167 | `tesseract::SEAM::PrintSeams(char const*, std::vector<tesseract::SEAM*, std::allocator<tesseract::SEAM*> > const&)` |
| 181-199 | `tesseract::SEAM::BreakPieces(std::vector<tesseract::SEAM*, std::allocator<tesseract::SEAM*> > const&, std::vector<tesseract::TBLOB*, std::allocator<tesseract::TBLOB*> > const&, int, int)` |
| 204-221 | `tesseract::SEAM::JoinPieces(std::vector<tesseract::SEAM*, std::allocator<tesseract::SEAM*> > const&, std::vector<tesseract::TBLOB*, std::allocator<tesseract::TBLOB*> > const&, int, int)` |
| 224-228 | `tesseract::SEAM::Hide() const` |
| 231-235 | `tesseract::SEAM::Reveal() const` |
| 238-253 | `tesseract::SEAM::FullPriority(int, int, double, int, double, double) const` |

### `src/ccstruct/seam.h`

Lines: 2/4 (50.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 54-56 | `tesseract::SEAM::HasAnySplits() const` |

### `src/ccstruct/split.cpp`

Lines: 0/172 (0.0%).

Unexecuted branches (line: unhit/total): 49: 6/6, 54: 6/6, 63: 6/6, 68: 6/6, 80: 4/4, 86: 2/2, 87: 2/2, 89: 2/2, 90: 2/2, 93: 2/2, 96: 2/2, 101: 4/4, 106: 2/2, 115: 2/2, 116: 2/2, 122: 6/6, 126: 6/6, 146: 4/4, 152: 2/2, 155: 2/2, 162: 2/2, 163: 2/2, 165: 2/2, 203: 4/4, 210: 2/2, 235: 2/2, 314: 2/2, 315: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 44-55 | `tesseract::SPLIT::Hide() const` |
| 58-69 | `tesseract::SPLIT::Reveal() const` |
| 74-110 | `tesseract::SPLIT::FullPriority(int, int, double, int, double, double) const` |
| 114-117 | `tesseract::SPLIT::IsHealthy(tesseract::TBLOB const&, int, int) const` |
| 121-131 | `tesseract::SPLIT::IsLittleChunk(int, int) const` |
| 138-192 | `tesseract::make_edgept(short, short, tesseract::EDGEPT*, tesseract::EDGEPT*)` |
| 199-211 | `tesseract::remove_edgept(tesseract::EDGEPT*)` |
| 218-220 | `tesseract::SPLIT::Print() const` |
| 233-250 | `tesseract::SPLIT::SplitOutlineList(tesseract::TESSLINE*) const` |
| 254-275 | `tesseract::SPLIT::SplitOutline() const` |
| 279-292 | `tesseract::SPLIT::UnsplitOutlineList(tesseract::TBLOB*) const` |
| 295-322 | `tesseract::SPLIT::UnsplitOutlines() const` |

### `src/ccstruct/split.h`

Lines: 1/10 (10.0%).

Unexecuted branches (line: unhit/total): 70: 4/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 38-41 | `tesseract::SPLIT::bounding_box() const` |
| 44-46 | `tesseract::SPLIT::Box12() const` |
| 48-50 | `tesseract::SPLIT::Box21() const` |
| 69-71 | `tesseract::SPLIT::ContainedByBlob(tesseract::TBLOB const&) const` |

### `src/ccstruct/statistc.cpp`

Lines: 228/270 (84.4%).

Unexecuted branches (line: unhit/total): 51: 1/2, 61: 1/2, 64: 1/2, 65: 1/2, 66: 1/2, 81: 1/2, 101: 1/2, 114: 1/2, 134: 2/4, 150: 2/4, 174: 1/4, 192: 1/2, 193: 3/4, 206: 2/4, 210: 1/4, 223: 2/4, 243: 1/2, 270: 1/2, 278: 1/4, 281: 1/4, 284: 1/4, 287: 1/4, 303: 1/4, 306: 1/2, 322: 1/2, 355: 2/4, 358: 1/2, 360: 1/4, 361: 1/2, 369: 1/2, 420: 1/4, 423: 1/2, 424: 2/2, 450: 1/4, 451: 1/2, 485: 1/2, 490: 1/2, 500: 1/2, 503: 1/2, 531: 1/2, 539: 2/4, 553: 2/2, 560: 2/2, 561: 2/2, 563: 2/2, 578: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 552-570 | `tesseract::STATS::print() const` |
| 577-592 | `tesseract::STATS::print_summary() const` |

### `src/ccstruct/statistc.h`

Lines: 10/11 (90.9%).

Unexecuted branches (line: unhit/total): 73: 1/2

Unexecuted functions:

None.

### `src/ccstruct/stepblob.cpp`

Lines: 177/215 (82.3%).

Unexecuted branches (line: unhit/total): 48: 1/2, 50: 1/2, 57: 2/4, 59: 2/2, 63: 2/2, 64: 2/2, 68: 4/4, 70: 2/2, 71: 2/2, 73: 2/2, 81: 1/4, 82: 1/2, 87: 1/4, 89: 1/2, 142: 1/2, 146: 1/2, 147: 1/2, 149: 1/2, 163: 1/4, 164: 1/2, 166: 1/2, 168: 1/2, 174: 1/2, 175: 1/2, 192: 1/4, 193: 1/2, 195: 1/2, 198: 1/4, 199: 1/2, 201: 2/4, 205: 2/2, 207: 4/6, 209: 1/2, 211: 1/4, 212: 1/2, 214: 1/2, 223: 1/2, 226: 1/4, 227: 1/2, 228: 1/2, 229: 1/2, 231: 1/2, 240: 1/2, 241: 4/6, 252: 1/2, 257: 1/2, 269: 1/2, 274: 1/2, 286: 1/2, 291: 1/2, 303: 2/2, 306: 2/2, 308: 2/2, 323: 1/2, 328: 1/2, 342: 2/2, 344: 2/2, 345: 2/2, 352: 1/2, 353: 1/2, 355: 1/2, 357: 4/6, 359: 1/2, 360: 1/2, 361: 1/2, 363: 1/2, 364: 1/2, 366: 1/2, 382: 1/2, 385: 2/8, 386: 1/2, 388: 1/2, 391: 1/2, 417: 1/2, 419: 1/2, 421: 2/8, 425: 1/2, 426: 1/2, 434: 1/2, 484: 2/2, 485: 2/2, 487: 2/2, 488: 2/2, 489: 2/2, 495: 1/2, 498: 1/2, 504: 2/2, 505: 6/6, 506: 2/2, 513: 1/2, 514: 3/6, 515: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 302-311 | `tesseract::C_BLOB::outer_area()` |
| 339-347 | `tesseract::C_BLOB::move(tesseract::ICOORD)` |
| 483-492 | `tesseract::render_outline_list(tesseract::C_OUTLINE_LIST*, int, int, tesseract::Image)` |
| 503-508 | `tesseract::C_BLOB::render()` |

### `src/ccstruct/stepblob.h`

Lines: 13/14 (92.9%).

Unexecuted branches (line: unhit/total): 110: 1/2, 118: 3/4, 124: 2/4

Unexecuted functions:

None.

### `src/ccstruct/werd.cpp`

Lines: 150/253 (59.3%).

Unexecuted branches (line: unhit/total): 46: 2/4, 47: 1/2, 48: 1/2, 49: 1/2, 54: 1/2, 69: 1/2, 70: 2/4, 73: 2/6, 77: 1/2, 78: 1/2, 81: 1/2, 84: 2/4, 94: 1/2, 96: 1/2, 97: 1/4, 100: 2/6, 101: 1/2, 102: 1/4, 103: 2/4, 118: 1/2, 119: 1/2, 121: 1/4, 122: 1/2, 124: 1/2, 134: 2/2, 135: 2/2, 136: 6/6, 137: 2/2, 138: 2/2, 162: 1/2, 166: 1/2, 167: 2/6, 168: 1/2, 170: 1/2, 180: 1/2, 181: 1/4, 182: 3/6, 195: 2/2, 197: 6/6, 198: 2/2, 209: 2/2, 210: 2/2, 211: 2/2, 212: 2/2, 214: 4/4, 215: 4/4, 216: 2/2, 218: 4/4, 219: 4/4, 220: 2/2, 231: 2/4, 232: 1/2, 235: 1/2, 236: 1/2, 237: 2/2, 239: 1/2, 240: 1/2, 243: 1/2, 246: 1/2, 247: 1/2, 248: 2/2, 250: 1/2, 251: 1/2, 264: 4/4, 266: 2/2, 267: 2/2, 268: 2/2, 269: 2/2, 270: 2/2, 271: 2/2, 272: 2/2, 273: 2/2, 274: 2/2, 275: 2/2, 276: 2/2, 343: 4/4, 378: 4/4, 395: 1/2, 397: 1/2, 401: 1/2, 406: 1/2, 407: 1/2, 409: 1/2, 410: 2/6, 411: 1/2, 412: 1/2, 417: 1/2, 418: 2/6, 422: 1/2, 423: 2/4, 424: 2/2, 426: 1/8, 430: 1/2, 431: 1/2, 436: 1/2, 438: 1/2, 444: 1/2, 445: 2/6, 447: 1/2, 449: 1/4, 450: 1/2, 452: 1/2, 453: 3/10, 454: 1/4, 456: 2/4, 461: 1/2, 462: 2/2, 463: 2/2, 464: 2/2, 470: 4/6, 473: 1/2, 474: 1/2, 482: 1/2, 483: 1/2, 484: 2/6, 486: 1/2, 490: 4/10, 494: 5/8, 495: 1/2, 499: 2/4, 507: 2/2, 508: 6/6, 509: 2/2, 510: 2/2, 511: 4/4, 512: 2/2, 529: 2/2, 532: 2/2, 533: 2/2, 535: 2/2, 538: 4/4, 541: 2/2, 542: 6/6, 544: 2/2, 545: 6/6, 547: 2/2, 548: 2/2, 549: 14/14, 557: 4/4, 558: 2/2, 559: 2/2, 564: 2/2, 565: 10/10, 567: 2/2, 571: 2/2, 572: 2/2, 576: 8/8

Unexecuted functions:

| Lines | Function |
|---:|---|
| 132-140 | `tesseract::WERD::ConstructFromSingleBlob(bool, bool, tesseract::C_BLOB*)` |
| 194-200 | `tesseract::WERD::move(tesseract::ICOORD)` |
| 208-222 | `tesseract::WERD::join_on(tesseract::WERD*)` |
| 262-280 | `tesseract::WERD::print() const` |
| 342-349 | `tesseract::WERD::shallow_copy()` |
| 377-379 | `tesseract::word_comparator(tesseract::WERD const*, tesseract::WERD const*)` |
| 506-514 | `tesseract::WERD::GetNoiseOutlines(std::vector<tesseract::C_OUTLINE*, std::allocator<tesseract::C_OUTLINE*> >*)` |
| 524-580 | `tesseract::WERD::AddSelectedOutlines(std::vector<bool, std::allocator<bool> > const&, std::vector<tesseract::C_BLOB*, std::allocator<tesseract::C_BLOB*> > const&, std::vector<tesseract::C_OUTLINE*, std::allocator<tesseract::C_OUTLINE*> > const&, bool*)` |

### `src/ccstruct/werd.h`

Lines: 19/19 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/ccutil/ccutil.cpp`

Lines: 17/22 (77.3%).

Unexecuted branches (line: unhit/total): 24: 1/2, 25: 2/4, 45: 1/2, 50: 11/14, 51: 2/2, 55: 1/2, 57: 1/2, 58: 2/2, 60: 2/2, 81: 1/2, 89: 2/2, 95: 2/4, 96: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 33-33 | `tesseract::CCUtil::~CCUtil()` |

### `src/ccutil/ccutil.h`

Lines: 2/2 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/ccutil/clst.h`

Lines: 691/1123 (61.5%).

Unexecuted branches (line: unhit/total): 179: 2/2, 179: 1/2, 210: 1/2, 210: 1/2, 210: 1/2, 210: 1/2, 213: 1/2, 213: 1/2, 213: 1/2, 213: 1/2, 218: 2/2, 218: 2/2, 218: 2/2, 218: 2/2, 221: 2/2, 221: 2/2, 221: 2/2, 221: 2/2, 246: 2/2, 246: 2/2, 255: 1/2, 255: 1/2, 255: 2/2, 255: 2/2, 257: 1/2, 257: 2/2, 257: 2/2, 260: 1/2, 260: 1/2, 260: 2/2, 260: 2/2, 265: 2/2, 265: 2/2, 265: 2/2, 265: 2/2, 291: 1/2, 291: 2/2, 291: 2/2, 291: 1/2, 297: 1/2, 297: 1/2, 297: 2/2, 297: 2/2, 297: 1/2, 302: 2/2, 302: 2/2, 302: 2/2, 302: 2/2, 302: 2/2, 305: 2/2, 305: 2/2, 305: 2/2, 305: 2/2, 305: 2/2, 330: 1/2, 330: 1/2, 330: 2/2, 330: 2/2, 330: 2/2, 338: 1/2, 338: 2/2, 338: 2/2, 338: 2/2, 340: 1/2, 340: 2/2, 340: 2/2, 340: 2/2, 345: 1/2, 345: 2/2, 345: 2/2, 345: 2/2, 345: 2/2, 363: 1/2, 363: 1/2, 370: 2/2, 370: 2/2, 372: 2/2, 372: 2/2, 379: 2/2, 379: 2/2, 456: 2/2, 456: 1/2, 456: 1/2, 459: 4/4, 459: 1/4, 459: 1/4, 473: 2/2, 473: 1/2, 473: 1/2, 477: 2/2, 477: 1/2, 477: 1/2, 484: 1/2, 484: 2/2, 484: 2/2, 484: 2/2, 510: 2/2, 516: 1/2, 516: 2/2, 526: 1/2, 526: 1/2, 526: 1/2, 526: 2/2, 540: 1/2, 541: 1/2, 556: 1/2, 556: 1/2, 580: 2/2, 580: 1/2, 604: 1/4, 604: 1/4, 604: 4/4, 604: 4/4, 605: 1/4, 605: 3/4, 605: 4/4, 605: 4/4, 606: 1/2, 606: 2/2, 606: 2/2, 606: 2/2, 617: 4/4, 617: 1/4, 617: 4/4, 618: 1/4, 618: 3/4, 618: 4/4, 618: 3/4, 618: 4/4, 619: 1/2, 619: 2/2, 619: 2/2, 619: 2/2, 619: 2/2, 629: 6/6, 629: 2/6, 652: 2/2, 652: 2/2, 655: 1/2, 655: 1/2, 655: 2/2, 655: 2/2, 783: 2/2, 783: 1/2, 807: 2/2, 811: 2/2, 813: 2/2, 814: 2/2, 832: 2/2, 836: 2/2, 838: 1/2, 838: 1/2, 838: 1/2, 838: 2/2, 838: 1/2, 838: 1/2, 849: 1/4, 849: 1/4, 849: 4/4, 883: 2/2, 885: 2/2, 905: 1/2, 907: 1/2, 911: 1/2, 915: 1/2, 921: 1/2, 946: 1/4, 946: 1/4, 946: 2/4, 948: 1/2, 948: 1/2, 948: 1/2, 949: 5/8, 949: 2/6, 949: 3/6, 951: 1/4, 951: 1/4, 951: 3/4, 954: 1/4, 954: 1/4, 954: 1/4, 958: 2/4, 958: 1/4, 958: 2/4, 959: 2/2, 959: 1/2, 959: 2/2, 961: 1/2, 961: 1/2, 961: 1/2, 976: 1/2, 977: 1/2, 980: 2/6, 983: 1/2, 985: 1/8, 986: 1/2, 990: 2/8, 991: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 54-54 | `tesseract::ConsList<tesseract::FPSEGPT_LIST>::Link::Link()` |
| 163-166 | `tesseract::ConsList<tesseract::FPSEGPT_LIST>::Iterator::Iterator(tesseract::ConsList<tesseract::FPSEGPT_LIST>*)` |
| 174-184 | `tesseract::ConsList<tesseract::FPSEGPT_LIST>::Iterator::set_to_list(tesseract::ConsList<tesseract::FPSEGPT_LIST>*)` |
| 235-272 | `tesseract::ConsList<tesseract::ColSegment>::Iterator::add_after_stay_put(tesseract::ColSegment*)` |
| 235-272 | `tesseract::ConsList<tesseract::WordWithBox>::Iterator::add_after_stay_put(tesseract::WordWithBox*)` |
| 280-311 | `tesseract::ConsList<tesseract::ColSegment>::Iterator::add_before_then_move(tesseract::ColSegment*)` |
| 280-311 | `tesseract::ConsList<tesseract::FPSEGPT_LIST>::Iterator::add_before_then_move(tesseract::FPSEGPT_LIST*)` |
| 319-351 | `tesseract::ConsList<tesseract::ColSegment>::Iterator::add_before_stay_put(tesseract::ColSegment*)` |
| 319-351 | `tesseract::ConsList<tesseract::TabVector>::Iterator::add_before_stay_put(tesseract::TabVector*)` |
| 319-351 | `tesseract::ConsList<tesseract::WordWithBox>::Iterator::add_before_stay_put(tesseract::WordWithBox*)` |
| 427-434 | `tesseract::ConsList<tesseract::FPSEGPT_LIST>::Iterator::data()` |
| 443-464 | `tesseract::ConsList<tesseract::BLOBNBOX>::Iterator::data_relative(signed char)` |
| 472-492 | `tesseract::ConsList<tesseract::FPSEGPT_LIST>::Iterator::forward()` |
| 502-529 | `tesseract::ConsList<tesseract::TabVector>::Iterator::extract()` |
| 573-586 | `tesseract::ConsList<tesseract::FPSEGPT_LIST>::Iterator::mark_cycle_pt()` |
| 588-590 | `tesseract::ConsList<tesseract::WordWithBox>::Iterator::empty() const` |
| 602-607 | `tesseract::ConsList<tesseract::ColSegment>::Iterator::at_first() const` |
| 602-607 | `tesseract::ConsList<tesseract::WordWithBox>::Iterator::at_first() const` |
| 615-620 | `tesseract::ConsList<tesseract::ColSegment>::Iterator::at_last() const` |
| 615-620 | `tesseract::ConsList<tesseract::WordWithBox>::Iterator::at_last() const` |
| 628-630 | `tesseract::ConsList<tesseract::FPSEGPT_LIST>::Iterator::cycled_list() const` |
| 641-667 | `tesseract::ConsList<tesseract::ColSegment>::Iterator::add_to_end(tesseract::ColSegment*)` |
| 641-667 | `tesseract::ConsList<tesseract::WordWithBox>::Iterator::add_to_end(tesseract::WordWithBox*)` |
| 782-784 | `tesseract::ConsList<tesseract::FPSEGPT_LIST>::First()` |
| 791-793 | `tesseract::ConsList<tesseract::FPSEGPT_LIST>::~ConsList()` |
| 806-818 | `tesseract::ConsList<tesseract::FPSEGPT_LIST>::internal_deep_clear()` |
| 819-821 | `tesseract::ConsList<tesseract::FPSEGPT_LIST>::deep_clear()` |
| 831-842 | `tesseract::ConsList<tesseract::FPSEGPT_LIST>::shallow_clear()` |
| 844-846 | `tesseract::ConsList<tesseract::FPSEGPT_LIST>::empty() const` |
| 848-850 | `tesseract::ConsList<tesseract::TabVector>::singleton() const` |
| 881-890 | `tesseract::ConsList<tesseract::ColPartition>::length() const` |
| 881-890 | `tesseract::ConsList<tesseract::TabVector>::length() const` |

### `src/ccutil/elst.h`

Lines: 2178/3166 (68.8%).

Unexecuted branches (line: unhit/total): 171: 2/4, 172: 2/2, 175: 1/4, 180: 1/2, 184: 1/2, 188: 1/2, 196: 1/2, 245: 1/2, 245: 1/2, 245: 1/2, 271: 1/2, 271: 2/2, 271: 1/2, 271: 2/2, 278: 1/2, 278: 2/2, 278: 1/2, 278: 1/2, 278: 1/2, 278: 2/2, 278: 1/2, 278: 1/2, 278: 1/2, 278: 2/2, 278: 2/2, 278: 1/2, 281: 2/2, 281: 1/2, 281: 1/2, 281: 2/2, 281: 1/2, 281: 1/2, 281: 1/2, 281: 2/2, 281: 2/2, 281: 1/2, 286: 2/2, 286: 2/2, 286: 2/2, 286: 2/2, 286: 2/2, 286: 2/2, 286: 2/2, 286: 2/2, 286: 2/2, 286: 2/2, 286: 2/2, 286: 2/2, 289: 2/2, 289: 2/2, 289: 2/2, 289: 2/2, 289: 2/2, 289: 2/2, 289: 2/2, 289: 2/2, 289: 2/2, 289: 2/2, 289: 2/2, 289: 2/2, 316: 2/2, 316: 1/2, 316: 1/2, 316: 1/2, 316: 2/2, 316: 1/2, 316: 1/2, 316: 1/2, 316: 1/2, 325: 1/2, 325: 2/2, 325: 1/2, 325: 2/2, 325: 2/2, 325: 1/2, 325: 1/2, 325: 2/2, 325: 2/2, 325: 2/2, 325: 1/2, 325: 1/2, 325: 2/2, 325: 2/2, 325: 2/2, 327: 2/2, 327: 1/2, 327: 2/2, 327: 2/2, 327: 1/2, 327: 1/2, 327: 2/2, 327: 2/2, 327: 2/2, 327: 1/2, 327: 2/2, 327: 2/2, 327: 2/2, 330: 2/2, 330: 1/2, 330: 2/2, 330: 2/2, 330: 1/2, 330: 1/2, 330: 2/2, 330: 2/2, 330: 2/2, 330: 1/2, 330: 1/2, 330: 2/2, 330: 2/2, 330: 2/2, 335: 2/2, 335: 2/2, 335: 2/2, 335: 2/2, 335: 2/2, 335: 2/2, 335: 2/2, 335: 2/2, 335: 2/2, 335: 2/2, 335: 2/2, 335: 2/2, 335: 2/2, 335: 2/2, 335: 2/2, 363: 2/2, 363: 2/2, 363: 2/2, 363: 1/2, 363: 2/2, 363: 2/2, 369: 2/2, 369: 2/2, 369: 2/2, 369: 1/2, 369: 1/2, 369: 2/2, 369: 2/2, 374: 2/2, 374: 2/2, 374: 2/2, 374: 2/2, 374: 2/2, 374: 2/2, 374: 2/2, 377: 2/2, 377: 2/2, 377: 2/2, 377: 2/2, 377: 2/2, 377: 2/2, 377: 2/2, 404: 1/2, 404: 2/2, 404: 1/2, 404: 1/2, 404: 1/2, 404: 1/2, 404: 1/2, 404: 2/2, 404: 1/2, 404: 1/2, 404: 1/2, 404: 2/2, 404: 2/2, 404: 1/2, 412: 2/2, 412: 1/2, 412: 1/2, 412: 1/2, 412: 2/2, 412: 1/2, 412: 1/2, 412: 2/2, 412: 2/2, 414: 1/2, 414: 2/2, 414: 1/2, 414: 2/2, 414: 2/2, 414: 1/2, 414: 1/2, 414: 1/2, 414: 2/2, 414: 2/2, 414: 1/2, 414: 2/2, 414: 2/2, 419: 1/2, 419: 2/2, 419: 1/2, 419: 1/2, 419: 1/2, 419: 1/2, 419: 2/2, 419: 1/2, 419: 2/2, 419: 1/2, 419: 2/2, 419: 1/2, 419: 2/2, 419: 2/2, 419: 1/2, 444: 1/2, 444: 1/2, 444: 1/2, 444: 1/2, 445: 1/2, 445: 1/2, 445: 2/2, 452: 1/2, 452: 1/2, 452: 1/2, 452: 2/2, 452: 1/2, 452: 2/2, 452: 2/2, 454: 1/2, 454: 1/2, 454: 1/2, 454: 2/2, 454: 1/2, 454: 2/2, 454: 2/2, 461: 2/2, 461: 2/2, 461: 2/2, 461: 2/2, 461: 2/2, 461: 2/2, 461: 2/2, 490: 2/2, 490: 1/2, 490: 1/2, 491: 1/2, 491: 2/2, 491: 1/2, 491: 1/2, 491: 1/2, 491: 1/2, 499: 2/2, 499: 2/2, 499: 2/2, 499: 2/2, 499: 2/2, 499: 1/2, 503: 2/2, 503: 2/2, 503: 2/2, 503: 2/2, 503: 2/2, 503: 2/2, 506: 2/2, 506: 2/2, 506: 2/2, 506: 2/2, 506: 2/2, 506: 2/2, 548: 2/2, 548: 2/2, 548: 1/2, 548: 1/2, 551: 1/4, 551: 4/4, 551: 4/4, 551: 1/4, 551: 1/4, 551: 1/4, 573: 2/2, 573: 1/2, 573: 1/2, 573: 1/2, 573: 1/2, 573: 1/2, 573: 1/2, 573: 1/2, 573: 2/2, 573: 1/2, 577: 2/2, 577: 1/2, 577: 1/2, 577: 1/2, 577: 1/2, 577: 1/2, 577: 1/2, 577: 2/2, 577: 1/2, 584: 2/2, 584: 2/2, 584: 1/2, 584: 1/2, 584: 2/2, 584: 2/2, 584: 2/2, 584: 2/2, 584: 2/2, 584: 2/2, 584: 2/2, 584: 1/2, 627: 2/2, 627: 2/2, 627: 1/2, 627: 2/2, 627: 1/2, 634: 1/2, 634: 2/2, 634: 1/2, 634: 1/2, 634: 2/2, 634: 2/2, 634: 1/2, 660: 2/2, 660: 1/2, 660: 2/2, 660: 1/2, 660: 2/2, 660: 1/2, 676: 1/2, 699: 2/2, 699: 1/2, 699: 1/2, 699: 1/2, 699: 1/2, 699: 1/2, 699: 2/2, 699: 1/2, 699: 1/2, 733: 1/4, 733: 4/4, 733: 1/4, 733: 2/4, 733: 1/4, 733: 1/4, 733: 2/4, 733: 1/4, 733: 4/4, 733: 2/4, 733: 1/4, 733: 4/4, 733: 4/4, 733: 1/4, 734: 1/4, 734: 4/4, 734: 2/4, 734: 2/4, 734: 1/4, 734: 1/4, 734: 4/4, 734: 1/4, 734: 4/4, 734: 2/4, 734: 2/4, 734: 4/4, 734: 4/4, 734: 1/4, 735: 1/2, 735: 2/2, 735: 1/2, 735: 1/2, 735: 1/2, 735: 1/2, 735: 2/2, 735: 1/2, 735: 2/2, 735: 1/2, 735: 1/2, 735: 2/2, 735: 2/2, 735: 1/2, 751: 4/4, 751: 1/4, 751: 1/4, 751: 1/4, 751: 4/4, 751: 1/4, 751: 1/4, 751: 3/4, 751: 3/4, 751: 1/4, 752: 1/4, 752: 4/4, 752: 1/4, 752: 2/4, 752: 1/4, 752: 1/4, 752: 3/4, 752: 3/4, 752: 1/4, 752: 4/4, 752: 2/4, 752: 3/4, 752: 1/4, 752: 4/4, 752: 4/4, 752: 2/4, 753: 1/2, 753: 2/2, 753: 1/2, 753: 1/2, 753: 1/2, 753: 1/2, 753: 2/2, 753: 2/2, 753: 1/2, 753: 2/2, 753: 1/2, 753: 2/2, 753: 1/2, 753: 2/2, 753: 2/2, 753: 1/2, 768: 6/6, 768: 1/6, 768: 1/6, 768: 1/6, 768: 2/6, 768: 1/6, 768: 6/6, 768: 1/6, 768: 2/6, 793: 2/2, 793: 2/2, 793: 1/2, 793: 1/2, 796: 1/2, 796: 2/2, 796: 1/2, 796: 1/2, 796: 1/2, 796: 1/2, 796: 1/2, 796: 1/2, 796: 2/2, 796: 1/2, 796: 1/2, 796: 2/2, 796: 2/2, 796: 1/2, 930: 1/2, 946: 2/2, 946: 1/2, 946: 1/2, 946: 2/2, 947: 2/2, 947: 1/2, 947: 1/2, 947: 2/2, 949: 6/6, 949: 2/6, 949: 6/8, 949: 6/6, 950: 2/2, 950: 2/4, 950: 1/2, 950: 2/2, 970: 1/2, 970: 1/2, 970: 1/2, 970: 1/2, 970: 1/2, 974: 2/2, 974: 2/2, 976: 1/2, 976: 1/2, 976: 1/2, 976: 1/2, 976: 1/2, 976: 1/2, 976: 2/2, 976: 1/2, 976: 1/2, 976: 1/2, 976: 1/2, 976: 1/2, 976: 1/2, 976: 1/2, 976: 1/2, 976: 1/2, 976: 1/2, 976: 1/2, 976: 2/2, 987: 1/4, 987: 1/4, 987: 4/4, 987: 1/4, 987: 1/4, 987: 1/4, 987: 4/4, 987: 1/4, 987: 1/4, 987: 2/4, 987: 2/4, 987: 2/4, 987: 2/4, 987: 1/4, 1012: 1/2, 1013: 2/2, 1016: 1/2, 1022: 2/2, 1022: 2/2, 1022: 2/2, 1022: 2/2, 1024: 2/2, 1024: 2/2, 1024: 2/2, 1024: 2/2, 1044: 1/2, 1044: 2/2, 1047: 1/2, 1047: 1/2, 1047: 1/2, 1047: 2/2, 1049: 1/2, 1049: 1/2, 1049: 1/2, 1049: 2/2, 1052: 1/4, 1052: 1/4, 1052: 4/4, 1053: 3/6, 1053: 2/4, 1053: 3/6, 1053: 4/4, 1057: 1/2, 1057: 1/2, 1057: 1/2, 1057: 2/2, 1062: 2/2, 1063: 1/2, 1063: 1/2, 1063: 1/2, 1063: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 102-104 | `tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::Link::Link(tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::Link const&)` |
| 102-104 | `tesseract::IntrusiveForwardList<tesseract::WERD_RES>::Link::Link(tesseract::IntrusiveForwardList<tesseract::WERD_RES>::Link const&)` |
| 107-109 | `tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::Link::operator=(tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::Link const&)` |
| 107-109 | `tesseract::IntrusiveForwardList<tesseract::BLOCK>::Link::operator=(tesseract::IntrusiveForwardList<tesseract::BLOCK>::Link const&)` |
| 107-109 | `tesseract::IntrusiveForwardList<tesseract::ICOORDELT>::Link::operator=(tesseract::IntrusiveForwardList<tesseract::ICOORDELT>::Link const&)` |
| 107-109 | `tesseract::IntrusiveForwardList<tesseract::ROW>::Link::operator=(tesseract::IntrusiveForwardList<tesseract::ROW>::Link const&)` |
| 107-109 | `tesseract::IntrusiveForwardList<tesseract::WERD_RES>::Link::operator=(tesseract::IntrusiveForwardList<tesseract::WERD_RES>::Link const&)` |
| 210-219 | `tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::Iterator::Iterator()` |
| 257-295 | `tesseract::IntrusiveForwardList<tesseract::FPSEGPT>::Iterator::add_after_then_move(tesseract::FPSEGPT*)` |
| 257-295 | `tesseract::IntrusiveForwardList<tesseract::WERD_CHOICE>::Iterator::add_after_then_move(tesseract::WERD_CHOICE*)` |
| 302-342 | `tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::Iterator::add_after_stay_put(tesseract::BLOB_CHOICE*)` |
| 302-342 | `tesseract::IntrusiveForwardList<tesseract::ROW>::Iterator::add_after_stay_put(tesseract::ROW*)` |
| 349-383 | `tesseract::IntrusiveForwardList<tesseract::BLOBNBOX>::Iterator::add_before_then_move(tesseract::BLOBNBOX*)` |
| 349-383 | `tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::Iterator::add_before_then_move(tesseract::BLOB_CHOICE*)` |
| 349-383 | `tesseract::IntrusiveForwardList<tesseract::BLOCK>::Iterator::add_before_then_move(tesseract::BLOCK*)` |
| 349-383 | `tesseract::IntrusiveForwardList<tesseract::TO_BLOCK>::Iterator::add_before_then_move(tesseract::TO_BLOCK*)` |
| 349-383 | `tesseract::IntrusiveForwardList<tesseract::WERD_RES>::Iterator::add_before_then_move(tesseract::WERD_RES*)` |
| 390-425 | `tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::Iterator::add_before_stay_put(tesseract::BLOB_CHOICE*)` |
| 390-425 | `tesseract::IntrusiveForwardList<tesseract::ROW>::Iterator::add_before_stay_put(tesseract::ROW*)` |
| 390-425 | `tesseract::IntrusiveForwardList<tesseract::TabConstraint>::Iterator::add_before_stay_put(tesseract::TabConstraint*)` |
| 390-425 | `tesseract::IntrusiveForwardList<tesseract::WERD_CHOICE>::Iterator::add_before_stay_put(tesseract::WERD_CHOICE*)` |
| 479-515 | `tesseract::IntrusiveForwardList<tesseract::C_BLOB>::Iterator::add_list_before(tesseract::IntrusiveForwardList<tesseract::C_BLOB>*)` |
| 517-527 | `tesseract::IntrusiveForwardList<tesseract::WERD_CHOICE>::Iterator::data()` |
| 535-561 | `tesseract::IntrusiveForwardList<tesseract::BLOCK>::Iterator::data_relative(signed char)` |
| 535-561 | `tesseract::IntrusiveForwardList<tesseract::C_OUTLINE_FRAG>::Iterator::data_relative(signed char)` |
| 568-604 | `tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::Iterator::forward()` |
| 568-604 | `tesseract::IntrusiveForwardList<tesseract::WERD_CHOICE>::Iterator::forward()` |
| 614-644 | `tesseract::IntrusiveForwardList<tesseract::BLOCK_RES>::Iterator::extract()` |
| 614-644 | `tesseract::IntrusiveForwardList<tesseract::FPSEGPT>::Iterator::extract()` |
| 614-644 | `tesseract::IntrusiveForwardList<tesseract::WERD_CHOICE>::Iterator::extract()` |
| 651-662 | `tesseract::IntrusiveForwardList<tesseract::BLOCK>::Iterator::move_to_first()` |
| 651-662 | `tesseract::IntrusiveForwardList<tesseract::ROW>::Iterator::move_to_first()` |
| 651-662 | `tesseract::IntrusiveForwardList<tesseract::WERD_CHOICE>::Iterator::move_to_first()` |
| 692-705 | `tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::Iterator::mark_cycle_pt()` |
| 692-705 | `tesseract::IntrusiveForwardList<tesseract::WERD_CHOICE>::Iterator::mark_cycle_pt()` |
| 707-714 | `tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::Iterator::empty() const` |
| 707-714 | `tesseract::IntrusiveForwardList<tesseract::FPSEGPT>::Iterator::empty() const` |
| 707-714 | `tesseract::IntrusiveForwardList<tesseract::TO_BLOCK>::Iterator::empty() const` |
| 725-736 | `tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::Iterator::at_first() const` |
| 725-736 | `tesseract::IntrusiveForwardList<tesseract::ROW>::Iterator::at_first() const` |
| 725-736 | `tesseract::IntrusiveForwardList<tesseract::TabConstraint>::Iterator::at_first() const` |
| 725-736 | `tesseract::IntrusiveForwardList<tesseract::WERD_CHOICE>::Iterator::at_first() const` |
| 743-754 | `tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::Iterator::at_last() const` |
| 743-754 | `tesseract::IntrusiveForwardList<tesseract::ROW>::Iterator::at_last() const` |
| 761-769 | `tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::Iterator::cycled_list() const` |
| 761-769 | `tesseract::IntrusiveForwardList<tesseract::WERD_CHOICE>::Iterator::cycled_list() const` |
| 779-805 | `tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::Iterator::add_to_end(tesseract::BLOB_CHOICE*)` |
| 779-805 | `tesseract::IntrusiveForwardList<tesseract::ROW>::Iterator::add_to_end(tesseract::ROW*)` |
| 902-904 | `tesseract::IntrusiveForwardList<tesseract::ICOORDELT>::Iterator::length() const` |
| 911-922 | `tesseract::IntrusiveForwardList<tesseract::ROW>::Iterator::sort(int (*)(tesseract::ROW const*, tesseract::ROW const*))` |
| 945-951 | `void tesseract::IntrusiveForwardList<tesseract::BLOB_CHOICE>::deep_copy<tesseract::BLOB_CHOICE_LIST>(tesseract::BLOB_CHOICE_LIST const*, tesseract::BLOB_CHOICE* (*)(tesseract::BLOB_CHOICE const*))` |
| 945-951 | `void tesseract::IntrusiveForwardList<tesseract::ICOORDELT>::deep_copy<tesseract::ICOORDELT_LIST>(tesseract::ICOORDELT_LIST const*, tesseract::ICOORDELT* (*)(tesseract::ICOORDELT const*))` |
| 986-988 | `tesseract::IntrusiveForwardList<tesseract::BLOCK_RES>::singleton() const` |
| 986-988 | `tesseract::IntrusiveForwardList<tesseract::FPSEGPT>::singleton() const` |
| 1020-1029 | `tesseract::IntrusiveForwardList<tesseract::C_OUTLINE>::length() const` |
| 1020-1029 | `tesseract::IntrusiveForwardList<tesseract::FPSEGPT>::length() const` |
| 1020-1029 | `tesseract::IntrusiveForwardList<tesseract::ROW>::length() const` |
| 1038-1066 | `tesseract::IntrusiveForwardList<tesseract::ROW>::sort(int (*)(tesseract::ROW const*, tesseract::ROW const*))` |
| 1059-1059 | `auto tesseract::IntrusiveForwardList<tesseract::ROW>::sort(int (*)(tesseract::ROW const*, tesseract::ROW const*))::{lambda(auto:1&&, auto:2&&)#1}::operator()<tesseract::ROW*&, tesseract::ROW*&>(tesseract::ROW*&, tesseract::ROW*&) const` |

### `src/ccutil/elst2.h`

Lines: 700/977 (71.6%).

Unexecuted branches (line: unhit/total): 245: 1/2, 254: 1/2, 254: 1/2, 254: 2/2, 254: 1/2, 258: 2/2, 258: 1/2, 264: 2/2, 264: 2/2, 264: 2/2, 264: 2/2, 267: 2/2, 267: 2/2, 267: 2/2, 267: 2/2, 294: 1/2, 294: 2/2, 305: 1/2, 305: 2/2, 305: 1/2, 305: 2/2, 308: 2/2, 308: 1/2, 308: 2/2, 311: 1/2, 311: 2/2, 311: 1/2, 311: 2/2, 317: 2/2, 317: 2/2, 317: 2/2, 317: 2/2, 345: 2/2, 354: 1/2, 354: 2/2, 361: 2/2, 361: 2/2, 364: 2/2, 364: 2/2, 391: 1/2, 391: 1/2, 391: 1/2, 391: 1/2, 402: 1/2, 402: 1/2, 405: 2/2, 405: 1/2, 411: 1/2, 411: 1/2, 411: 1/2, 411: 2/2, 436: 1/2, 436: 1/2, 437: 1/2, 437: 1/2, 437: 1/2, 444: 2/2, 444: 2/2, 444: 2/2, 447: 2/2, 447: 2/2, 447: 2/2, 456: 2/2, 456: 2/2, 456: 2/2, 545: 1/2, 546: 1/4, 546: 1/4, 546: 4/4, 549: 1/4, 549: 1/4, 617: 1/2, 617: 1/2, 617: 1/2, 621: 1/2, 621: 1/2, 621: 1/2, 628: 2/2, 628: 2/2, 628: 2/2, 707: 1/2, 724: 1/2, 725: 1/2, 745: 1/2, 779: 1/4, 779: 1/4, 779: 1/4, 779: 1/4, 780: 1/4, 780: 1/4, 780: 1/4, 780: 3/4, 781: 1/2, 781: 1/2, 781: 1/2, 781: 2/2, 797: 1/4, 798: 1/4, 798: 1/4, 798: 1/4, 798: 3/4, 799: 1/2, 799: 1/2, 799: 1/2, 799: 2/2, 839: 2/2, 842: 1/2, 842: 1/2, 842: 1/2, 842: 2/2, 1041: 1/2, 1041: 1/2, 1041: 1/2, 1041: 1/2, 1052: 1/4, 1052: 1/4, 1052: 1/4, 1052: 1/4, 1079: 1/2, 1079: 1/2, 1099: 1/2, 1099: 2/2, 1102: 1/2, 1102: 1/2, 1102: 1/2, 1102: 2/2, 1104: 1/2, 1104: 1/2, 1104: 1/2, 1104: 2/2, 1107: 1/4, 1107: 1/4, 1107: 4/4, 1108: 2/4, 1108: 3/6, 1108: 3/6, 1108: 6/6, 1112: 1/2, 1112: 1/2, 1112: 1/2, 1112: 2/2, 1117: 2/2, 1118: 1/2, 1118: 1/2, 1118: 1/2, 1118: 2/2, 1130: 6/6, 1131: 2/2, 1143: 2/2, 1144: 6/6, 1146: 4/4, 1150: 4/4, 1151: 2/2, 1153: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 280-324 | `tesseract::IntrusiveList<tesseract::WERD>::Iterator::add_after_stay_put(tesseract::WERD*)` |
| 331-370 | `tesseract::IntrusiveList<tesseract::TabVector>::Iterator::add_before_then_move(tesseract::TabVector*)` |
| 825-853 | `tesseract::IntrusiveList<tesseract::WERD>::Iterator::add_to_end(tesseract::WERD*)` |
| 962-964 | `tesseract::IntrusiveList<tesseract::ColPartition>::Iterator::length() const` |
| 971-982 | `tesseract::IntrusiveList<tesseract::WERD>::Iterator::sort(int (*)(tesseract::WERD const*, tesseract::WERD const*))` |
| 1094-1121 | `tesseract::IntrusiveList<tesseract::WERD>::sort(int (*)(tesseract::WERD const*, tesseract::WERD const*))` |
| 1114-1114 | `auto tesseract::IntrusiveList<tesseract::WERD>::sort(int (*)(tesseract::WERD const*, tesseract::WERD const*))::{lambda(auto:1&&, auto:2&&)#1}::operator()<tesseract::WERD*&, tesseract::WERD*&>(tesseract::WERD*&, tesseract::WERD*&) const` |
| 1128-1156 | `tesseract::IntrusiveList<tesseract::TabVector>::add_sorted(int (*)(tesseract::TabVector const*, tesseract::TabVector const*), tesseract::TabVector*)` |

### `src/ccutil/errcode.cpp`

Lines: 0/20 (0.0%).

Unexecuted branches (line: unhit/total): 46: 2/2, 48: 2/2, 50: 4/4, 53: 4/4, 54: 2/2, 62: 4/4, 65: 6/6, 67: 3/3, 85: 2/2, 87: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 40-87 | `tesseract::ERRCODE::error(char const*, tesseract::TessErrorLogCode, char const*, ...) const` |

### `src/ccutil/errcode.h`

Lines: 0/3 (0.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 46-48 | `tesseract::ERRCODE::error(char const*, tesseract::TessErrorLogCode) const` |

### `src/ccutil/genericheap.h`

Lines: 100/105 (95.2%).

Unexecuted branches (line: unhit/total): 122: 1/2, 122: 1/2, 125: 1/2, 125: 1/2, 128: 1/2, 131: 1/2, 132: 1/2, 132: 1/2, 133: 1/2, 133: 1/2, 195: 1/2, 196: 1/2, 197: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 68-70 | `tesseract::GenericHeap<tesseract::KDPairInc<double, tesseract::RecodeNode> >::empty() const` |

### `src/ccutil/genericvector.h`

Lines: 89/102 (87.3%).

Unexecuted branches (line: unhit/total): 42: 1/2, 47: 1/2, 48: 1/2, 119: 1/2, 314: 1/2, 315: 1/2, 319: 1/2, 320: 6/6, 343: 1/2, 344: 2/2, 452: 1/2, 455: 1/2, 470: 1/4, 473: 1/2, 476: 1/2, 592: 1/2, 610: 2/6, 611: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 89-92 | `tesseract::GenericVector<tesseract::WERD_RES*>::at(int) const` |
| 585-587 | `tesseract::GenericVector<tesseract::WERD_RES*>::operator+=(tesseract::WERD_RES* const&)` |

### `src/ccutil/helpers.h`

Lines: 94/115 (81.7%).

Unexecuted branches (line: unhit/total): 49: 1/2, 49: 1/2, 49: 1/2, 55: 2/2, 56: 2/2, 57: 2/2, 58: 6/6, 59: 2/2, 63: 2/2, 64: 2/2, 108: 2/6, 181: 1/2, 203: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 52-67 | `tesseract::split(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&, char)` |
| 120-128 | `unsigned int tesseract::ClipToRange<unsigned int>(unsigned int const&, unsigned int const&, unsigned int const&)` |
| 199-208 | `tesseract::ReverseN(void*, int)` |

### `src/ccutil/host.h`

Lines: 3/3 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/ccutil/kdpair.h`

Lines: 28/38 (73.7%).

Unexecuted branches (line: unhit/total): 65: 2/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 34-34 | `tesseract::KDPair<double, tesseract::RecodeNode>::KDPair()` |
| 35-35 | `tesseract::KDPair<int, unsigned long>::KDPair(int, unsigned long)` |
| 41-43 | `tesseract::KDPair<int, unsigned long>::data()` |
| 50-52 | `tesseract::KDPair<int, unsigned long>::key() const` |
| 64-64 | `tesseract::KDPairInc<double, tesseract::RecodeNode>::KDPairInc()` |
| 65-65 | `tesseract::KDPairInc<int, unsigned long>::KDPairInc(int, unsigned long)` |
| 67-69 | `tesseract::KDPairInc<int, unsigned long>::operator<(tesseract::KDPairInc<int, unsigned long> const&) const` |

### `src/ccutil/object_cache.h`

Lines: 28/46 (60.9%).

Unexecuted branches (line: unhit/total): 42: 1/2, 49: 1/2, 63: 1/2, 65: 1/2, 67: 2/2, 73: 1/2, 75: 1/2, 76: 1/2, 77: 1/2, 87: 1/2, 88: 1/2, 98: 2/2, 99: 4/4, 101: 2/2, 102: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 38-38 | `tesseract::ObjectCache<tesseract::Dawg>::ObjectCache()` |
| 97-109 | `tesseract::ObjectCache<tesseract::Dawg>::DeleteUnusedObjects()` |
| 100-100 | `tesseract::ObjectCache<tesseract::Dawg>::DeleteUnusedObjects()::{lambda(tesseract::ObjectCache<tesseract::Dawg>::ReferenceCount const&)#1}::operator()(tesseract::ObjectCache<tesseract::Dawg>::ReferenceCount const&) const` |

### `src/ccutil/params.cpp`

Lines: 53/110 (48.2%).

Unexecuted branches (line: unhit/total): 37: 1/4, 43: 1/2, 44: 2/4, 45: 2/2, 48: 1/2, 58: 1/4, 59: 1/6, 61: 1/6, 64: 1/2, 68: 2/4, 70: 1/2, 74: 1/2, 86: 1/6, 87: 2/4, 89: 1/2, 95: 1/6, 97: 2/4, 98: 2/4, 99: 1/2, 100: 1/2, 107: 1/6, 108: 3/10, 110: 5/10, 118: 1/6, 120: 2/4, 121: 2/4, 122: 1/2, 123: 1/2, 135: 2/2, 141: 2/2, 147: 2/2, 148: 2/2, 154: 2/2, 155: 2/2, 156: 4/4, 157: 2/2, 158: 2/2, 165: 2/2, 166: 2/2, 167: 4/4, 168: 2/2, 169: 4/4, 170: 2/2, 171: 4/4, 172: 8/8, 174: 2/2, 175: 6/6, 176: 6/6, 178: 2/2, 180: 12/12, 182: 2/2, 183: 6/6, 184: 6/6, 187: 4/4, 192: 2/2, 193: 2/2, 194: 2/2, 195: 2/2, 198: 2/2, 201: 2/2, 202: 2/2, 204: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 130-162 | `tesseract::ParamUtils::GetParamAsString(char const*, tesseract::ParamsVectors const*, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >*)` |
| 164-188 | `tesseract::ParamUtils::PrintParams(_IO_FILE*, tesseract::ParamsVectors const*)` |
| 191-208 | `tesseract::ParamUtils::ResetToDefaults(tesseract::ParamsVectors*)` |

### `src/ccutil/params.h`

Lines: 137/162 (84.6%).

Unexecuted branches (line: unhit/total): 79: 1/2, 79: 1/2, 79: 1/2, 79: 1/2, 93: 1/2, 93: 1/2, 93: 1/2, 93: 1/2, 95: 1/2, 95: 1/2, 95: 1/2, 95: 1/2, 130: 1/2, 131: 3/4, 132: 3/6, 133: 1/2, 155: 1/2, 197: 1/2, 237: 1/2, 238: 1/2, 240: 1/2, 270: 1/2, 274: 1/2, 294: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 120-122 | `tesseract::Param::info_str() const` |
| 126-128 | `tesseract::Param::is_debug() const` |
| 169-171 | `tesseract::IntParam::ResetToDefault()` |
| 211-213 | `tesseract::BoolParam::ResetToDefault()` |
| 251-253 | `tesseract::StringParam::contains(char) const` |
| 260-262 | `tesseract::StringParam::operator=(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&)` |
| 266-268 | `tesseract::StringParam::ResetToDefault()` |
| 308-310 | `tesseract::DoubleParam::ResetToDefault()` |

### `src/ccutil/scanutils.cpp`

Lines: 0/298 (0.0%).

Unexecuted branches (line: unhit/total): 67: 6/6, 83: 4/4, 84: 4/4, 87: 6/6, 89: 6/6, 101: 4/4, 106: 4/4, 112: 2/2, 113: 2/2, 115: 4/4, 122: 2/2, 123: 2/2, 125: 4/4, 132: 6/6, 137: 2/2, 147: 4/4, 152: 4/4, 158: 6/6, 161: 2/2, 162: 6/6, 168: 4/4, 171: 4/4, 172: 2/2, 176: 6/6, 184: 2/2, 194: 2/2, 225: 2/2, 228: 2/2, 230: 6/6, 231: 8/8, 233: 2/2, 238: 4/4, 239: 2/2, 241: 4/4, 248: 2/2, 250: 4/4, 261: 4/4, 270: 7/7, 295: 2/2, 297: 2/2, 301: 13/13, 330: 2/2, 334: 2/2, 335: 2/2, 339: 2/2, 343: 2/2, 345: 7/7, 373: 2/2, 374: 2/2, 380: 2/2, 381: 2/2, 382: 2/2, 384: 2/2, 393: 2/2, 395: 2/2, 396: 4/4, 400: 2/2, 409: 2/2, 413: 2/2, 414: 2/2, 415: 6/6, 416: 2/2, 419: 2/2, 424: 2/2, 426: 2/2, 440: 4/4, 453: 4/4, 462: 2/2, 464: 2/2, 473: 2/2, 478: 2/2, 487: 2/2, 488: 2/2, 490: 6/6, 491: 2/2, 494: 2/2, 499: 2/2, 500: 2/2, 501: 2/2, 509: 4/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 61-63 | `LongBit()` |
| 65-72 | `SkipSpace(_IO_FILE*)` |
| 74-76 | `SetBit(unsigned long*, unsigned int)` |
| 78-80 | `TestBit(unsigned long*, unsigned int)` |
| 82-93 | `DigitValue(int, int)` |
| 96-138 | `streamtoumax(_IO_FILE*, int)` |
| 140-185 | `streamtofloat(_IO_FILE*)` |
| 189-198 | `tfscanf(_IO_FILE*, char const*, ...)` |
| 200-514 | `tvfscanf(_IO_FILE*, char const*, __va_list_tag*)` |

### `src/ccutil/serialis.cpp`

Lines: 68/178 (38.2%).

Unexecuted branches (line: unhit/total): 35: 1/2, 40: 2/4, 55: 2/2, 68: 1/2, 74: 4/4, 77: 2/2, 88: 4/4, 92: 4/4, 95: 2/2, 100: 2/4, 102: 1/2, 109: 1/2, 113: 1/2, 114: 2/4, 122: 8/8, 127: 4/4, 129: 2/2, 136: 2/2, 140: 2/2, 141: 2/2, 149: 4/4, 151: 2/2, 152: 2/2, 158: 2/2, 161: 4/4, 162: 2/2, 171: 1/2, 178: 1/2, 201: 2/2, 205: 2/2, 206: 2/2, 210: 2/2, 217: 2/2, 226: 1/2, 228: 1/6, 234: 1/2, 242: 3/4, 244: 2/2, 252: 1/2, 253: 1/2, 255: 1/2, 260: 1/2, 264: 2/4, 272: 2/2, 278: 2/2, 279: 2/2, 280: 2/2, 284: 2/2, 294: 2/2, 295: 2/2, 303: 2/2, 304: 2/2, 305: 2/2, 310: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 53-61 | `tesseract::SaveDataToFile(std::vector<char, std::allocator<char> > const&, char const*)` |
| 72-84 | `tesseract::TFile::DeSerializeSize(int*)` |
| 86-96 | `tesseract::TFile::DeSerializeSkip(unsigned long)` |
| 120-123 | `tesseract::TFile::Serialize(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&)` |
| 125-145 | `tesseract::TFile::DeSerialize(std::vector<char, std::allocator<char> >&)` |
| 147-155 | `tesseract::TFile::Serialize(std::vector<char, std::allocator<char> > const&)` |
| 157-168 | `tesseract::TFile::Skip(unsigned long)` |
| 198-223 | `tesseract::TFile::Open(_IO_FILE*, long)` |
| 271-274 | `tesseract::TFile::Rewind()` |
| 276-291 | `tesseract::TFile::OpenWrite(std::vector<char, std::allocator<char> >*)` |
| 293-300 | `tesseract::TFile::CloseWrite(char const*, bool (*)(std::vector<char, std::allocator<char> > const&, char const*))` |
| 302-314 | `tesseract::TFile::FWrite(void const*, unsigned long, unsigned long)` |

### `src/ccutil/serialis.h`

Lines: 47/127 (37.0%).

Unexecuted branches (line: unhit/total): 81: 2/4, 97: 2/4, 97: 4/4, 97: 2/4, 97: 4/4, 99: 1/2, 99: 2/2, 99: 1/2, 99: 2/2, 102: 1/2, 102: 2/2, 102: 1/2, 102: 2/2, 124: 1/2, 124: 2/2, 124: 1/2, 124: 2/2, 131: 2/2, 132: 2/2, 133: 4/4, 140: 1/2, 140: 2/2, 141: 2/2, 142: 2/4, 142: 4/4, 168: 1/2, 169: 1/2, 186: 4/4, 186: 4/4, 197: 2/2, 198: 4/4, 215: 2/2, 217: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 35-37 | `unsigned long tesseract::countof<double, 7ul>(double const (&) [7ul])` |
| 35-37 | `unsigned long tesseract::countof<long, 24ul>(long const (&) [24ul])` |
| 50-52 | `bool tesseract::DeSerialize<short>(_IO_FILE*, short*, unsigned long)` |
| 56-58 | `bool tesseract::Serialize<short>(_IO_FILE*, short const*, unsigned long)` |
| 95-173 | `bool tesseract::TFile::DeSerialize<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > >(std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > >&)` |
| 95-173 | `bool tesseract::TFile::DeSerialize<tesseract::TBOX>(std::vector<tesseract::TBOX, std::allocator<tesseract::TBOX> >&)` |
| 179-181 | `bool tesseract::TFile::Serialize<char>(char const*, unsigned long)` |
| 179-181 | `bool tesseract::TFile::Serialize<double>(double const*, unsigned long)` |
| 179-181 | `bool tesseract::TFile::Serialize<float>(float const*, unsigned long)` |
| 179-181 | `bool tesseract::TFile::Serialize<int>(int const*, unsigned long)` |
| 179-181 | `bool tesseract::TFile::Serialize<long>(long const*, unsigned long)` |
| 179-181 | `bool tesseract::TFile::Serialize<short>(short const*, unsigned long)` |
| 179-181 | `bool tesseract::TFile::Serialize<signed char>(signed char const*, unsigned long)` |
| 179-181 | `bool tesseract::TFile::Serialize<unsigned char>(unsigned char const*, unsigned long)` |
| 179-181 | `bool tesseract::TFile::Serialize<unsigned int>(unsigned int const*, unsigned long)` |
| 179-181 | `bool tesseract::TFile::Serialize<unsigned long>(unsigned long const*, unsigned long)` |
| 183-220 | `bool tesseract::TFile::Serialize<float>(std::vector<float, std::allocator<float> > const&)` |
| 183-220 | `bool tesseract::TFile::Serialize<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > >(std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > > const&)` |
| 183-220 | `bool tesseract::TFile::Serialize<tesseract::ImageData*>(std::vector<tesseract::ImageData*, std::allocator<tesseract::ImageData*> > const&)` |
| 183-220 | `bool tesseract::TFile::Serialize<tesseract::RecodedCharID>(std::vector<tesseract::RecodedCharID, std::allocator<tesseract::RecodedCharID> > const&)` |
| 183-220 | `bool tesseract::TFile::Serialize<tesseract::TBOX>(std::vector<tesseract::TBOX, std::allocator<tesseract::TBOX> > const&)` |

### `src/ccutil/sorthelper.h`

Lines: 0/18 (0.0%).

Unexecuted branches (line: unhit/total): 66: 2/2, 73: 2/2, 74: 2/2, 80: 2/2, 88: 2/2, 89: 2/2, 91: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 65-67 | `tesseract::SortHelper<int>::SortHelper(int)` |
| 71-81 | `tesseract::SortHelper<int>::Add(int, int)` |
| 86-97 | `tesseract::SortHelper<int>::MaxCount(int*) const` |

### `src/ccutil/tessdatamanager.cpp`

Lines: 64/167 (38.3%).

Unexecuted branches (line: unhit/total): 42: 2/2, 43: 4/4, 44: 2/2, 47: 2/2, 48: 2/4, 49: 2/2, 92: 1/2, 98: 2/4, 102: 4/4, 106: 1/2, 112: 1/2, 115: 1/2, 116: 1/2, 117: 1/2, 118: 1/2, 120: 2/4, 125: 1/2, 128: 1/2, 132: 1/2, 133: 2/4, 138: 1/2, 139: 1/4, 141: 1/2, 150: 3/6, 155: 1/2, 158: 1/2, 159: 4/8, 164: 1/2, 165: 4/4, 181: 4/4, 183: 2/2, 184: 2/2, 185: 2/2, 187: 2/2, 194: 4/4, 198: 2/2, 199: 2/2, 206: 2/2, 208: 2/2, 209: 2/2, 210: 2/2, 211: 2/2, 212: 2/2, 213: 2/2, 214: 2/2, 231: 4/4, 233: 2/2, 234: 2/2, 245: 4/6, 255: 1/2, 266: 2/2, 278: 2/2, 280: 6/6, 281: 2/2, 282: 2/2, 283: 2/2, 284: 2/2, 285: 2/2, 286: 4/4, 287: 2/2, 291: 2/2, 295: 6/6, 309: 2/2, 311: 4/4, 312: 4/4, 313: 2/2, 325: 6/6, 326: 2/2, 329: 2/2, 333: 2/2, 334: 2/2, 351: 6/6

Unexecuted functions:

| Lines | Function |
|---:|---|
| 42-44 | `tesseract::TessdataManager::TessdataManager()` |
| 53-56 | `tesseract::TessdataManager::LoadFileLater(char const*)` |
| 172-176 | `tesseract::TessdataManager::OverwriteEntry(tesseract::TessdataType, char const*, int)` |
| 179-189 | `tesseract::TessdataManager::SaveFile(char const*, bool (*)(std::vector<char, std::allocator<char> > const&, char const*)) const` |
| 192-217 | `tesseract::TessdataManager::Serialize(std::vector<char, std::allocator<char> >*) const` |
| 230-240 | `tesseract::TessdataManager::Directory() const` |
| 265-267 | `tesseract::TessdataManager::VersionString[abi:cxx11]() const` |
| 275-303 | `tesseract::TessdataManager::CombineDataFiles(char const*, char const*)` |
| 305-321 | `tesseract::TessdataManager::OverwriteComponents(char const*, char**, int)` |
| 323-330 | `tesseract::TessdataManager::ExtractToFile(char const*)` |
| 332-346 | `tesseract::TessdataManager::TessdataTypeFromFileSuffix(char const*, tesseract::TessdataType*)` |
| 348-355 | `tesseract::TessdataManager::TessdataTypeFromFileName(char const*, tesseract::TessdataType*)` |

### `src/ccutil/tessdatamanager.h`

Lines: 7/17 (41.2%).

Unexecuted branches (line: unhit/total): 132: 1/4, 183: 4/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 134-136 | `tesseract::TessdataManager::swap() const` |
| 182-184 | `tesseract::TessdataManager::IsBaseAvailable() const` |
| 187-189 | `tesseract::TessdataManager::IsLSTMAvailable() const` |
| 201-203 | `tesseract::TessdataManager::component_offsets() const` |
| 206-208 | `tesseract::TessdataManager::num_header_entries() const` |

### `src/ccutil/tessdump.cpp`

Lines: 8/344 (2.3%).

Unexecuted branches (line: unhit/total): 59: 2/2, 60: 2/2, 62: 5/5, 64: 2/2, 67: 2/2, 70: 2/2, 73: 2/2, 76: 4/4, 79: 2/2, 81: 2/2, 97: 2/2, 102: 4/4, 103: 2/2, 105: 10/10, 109: 2/2, 110: 2/2, 133: 2/2, 139: 2/2, 149: 2/2, 151: 2/2, 152: 2/2, 155: 2/2, 158: 2/2, 160: 2/2, 163: 2/2, 185: 2/2, 191: 2/2, 198: 2/2, 234: 2/2, 235: 4/4, 238: 2/2, 239: 4/4, 246: 2/2, 247: 4/4, 251: 2/2, 252: 8/8, 262: 2/2, 264: 4/4, 265: 8/8, 266: 16/16, 267: 6/6, 268: 10/10, 269: 10/10, 270: 8/8, 271: 2/2, 277: 2/2, 282: 6/6, 284: 2/2, 285: 2/2, 286: 2/2, 291: 2/2, 295: 2/2, 297: 8/8, 299: 2/2, 300: 2/2, 302: 12/12, 303: 18/18, 310: 4/4, 311: 2/2, 312: 6/6, 313: 8/8, 315: 2/2, 328: 2/2, 329: 14/14, 331: 2/2, 336: 4/4, 337: 8/8, 338: 8/8, 339: 4/4, 340: 8/8, 341: 2/2, 342: 10/10, 343: 10/10, 344: 12/12, 345: 10/10, 346: 2/2, 347: 10/10, 348: 2/2, 353: 2/2, 355: 2/2, 358: 2/2, 359: 2/2, 361: 2/2, 363: 2/2, 364: 2/2, 365: 2/2, 367: 2/2, 368: 2/2, 369: 2/2, 371: 2/2, 373: 2/2, 374: 4/4, 375: 4/4, 378: 2/2, 379: 10/10, 380: 8/8, 381: 14/14, 382: 4/4, 383: 10/10, 384: 10/10, 385: 10/10, 386: 10/10, 387: 10/10, 388: 10/10, 389: 10/10, 390: 10/10, 391: 2/2, 392: 20/20, 393: 4/4, 394: 8/8, 395: 6/6, 396: 6/6, 397: 6/6, 398: 4/4, 399: 4/4, 400: 4/4, 401: 4/4, 402: 6/6, 403: 6/6, 404: 6/6, 405: 6/6, 406: 6/6, 407: 6/6, 408: 4/4, 409: 2/2, 415: 2/2, 416: 2/2, 419: 2/2, 420: 4/4, 426: 6/6, 427: 2/2, 430: 2/2, 431: 4/4, 440: 2/2, 443: 2/2, 444: 2/2, 453: 4/4, 454: 8/8, 455: 6/6, 456: 8/8, 457: 2/2, 460: 2/2, 461: 2/2, 462: 2/2, 463: 2/2, 464: 2/2, 465: 6/6, 466: 6/6, 468: 12/12, 469: 10/10, 471: 2/2, 474: 2/2, 478: 2/2, 479: 2/2, 481: 8/8, 482: 8/8, 483: 8/8, 484: 8/8, 505: 3/4, 514: 1/2, 515: 1/2, 522: 2/2, 523: 2/2, 524: 6/6, 525: 12/12, 526: 4/4, 528: 6/6, 531: 2/2, 532: 2/2, 533: 4/4, 534: 2/2, 537: 2/2, 538: 2/2, 540: 8/8, 541: 8/8, 542: 8/8, 543: 2/2, 544: 4/4, 545: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 57-87 | `tesseract::(anonymous namespace)::EscapeField(char const*, unsigned long)` |
| 88-90 | `tesseract::(anonymous namespace)::EscapeField(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&)` |
| 94-98 | `tesseract::(anonymous namespace)::FloatField(float)` |
| 101-113 | `tesseract::(anonymous namespace)::SafeName(char const*)` |
| 119-128 | `tesseract::(anonymous namespace)::Sha256::Sha256()` |
| 130-144 | `tesseract::(anonymous namespace)::Sha256::Update(void const*, unsigned long)` |
| 146-164 | `tesseract::(anonymous namespace)::Sha256::HexDigest()` |
| 167-169 | `tesseract::(anonymous namespace)::Sha256::Rotate(unsigned int, int)` |
| 171-222 | `tesseract::(anonymous namespace)::Sha256::Block(unsigned char const*)` |
| 233-242 | `tesseract::(anonymous namespace)::WriteFile(std::filesystem::__cxx11::path const&, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&)` |
| 245-257 | `tesseract::(anonymous namespace)::ComponentBytes(tesseract::TessdataManager const&, tesseract::TessdataType, std::vector<char, std::allocator<char> >*)` |
| 259-306 | `tesseract::(anonymous namespace)::BuildTessdataDump(tesseract::TessdataManager const&, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&)` |
| 308-333 | `tesseract::(anonymous namespace)::BuildScriptTable(tesseract::UNICHARSET const&)` |
| 335-412 | `tesseract::(anonymous namespace)::BuildUnicharsetDump(tesseract::UNICHARSET const&)` |
| 414-423 | `tesseract::(anonymous namespace)::CodeField(tesseract::RecodedCharID const&)` |
| 425-434 | `tesseract::(anonymous namespace)::CodeListField(std::vector<int, std::allocator<int> > const*)` |
| 439-449 | `tesseract::(anonymous namespace)::CodeLess::operator()(tesseract::RecodedCharID const&, tesseract::RecodedCharID const&) const` |
| 452-487 | `tesseract::(anonymous namespace)::BuildRecoderDump(tesseract::UNICHARSET const&, tesseract::UnicharCompress const&)` |
| 491-493 | `tesseract::TessdataDumpText(tesseract::TessdataManager const&, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&)` |
| 495-497 | `tesseract::UnicharsetDumpText[abi:cxx11](tesseract::UNICHARSET const&)` |
| 499-501 | `tesseract::RecoderDumpText[abi:cxx11](tesseract::UNICHARSET const&, tesseract::UnicharCompress const&)` |

### `src/ccutil/tesserrstream.h`

Lines: 4/15 (26.7%).

Unexecuted branches (line: unhit/total): 32: 2/2, 33: 2/2, 36: 2/2, 44: 2/2, 59: 2/4, 60: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 31-41 | `tesseract::TessStreamBuf::overflow(int)` |
| 43-48 | `tesseract::TessStreamBuf::xsputn(char const*, long)` |

### `src/ccutil/tprintf.cpp`

Lines: 5/8 (62.5%).

Unexecuted branches (line: unhit/total): 54: 1/2, 56: 1/4, 60: 4/4

Unexecuted functions:

None.

### `src/ccutil/tprintf.h`

Lines: 5/5 (100.0%).

Unexecuted branches (line: unhit/total): 39: 2/4

Unexecuted functions:

None.

### `src/ccutil/unichar.cpp`

Lines: 62/145 (42.8%).

Unexecuted branches (line: unhit/total): 35: 1/4, 41: 1/2, 44: 1/2, 49: 1/2, 53: 1/2, 58: 1/2, 72: 2/2, 77: 2/2, 83: 2/2, 90: 2/2, 111: 2/5, 159: 1/2, 161: 1/2, 163: 4/4, 173: 3/4, 174: 1/2, 175: 1/2, 176: 2/2, 179: 1/2, 180: 1/2, 184: 2/2, 186: 2/2, 196: 2/2, 198: 2/2, 223: 1/2, 224: 1/2, 225: 1/4, 230: 1/2, 231: 2/4, 235: 3/6, 243: 2/2, 244: 2/2, 246: 8/8, 247: 2/2, 249: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 68-102 | `tesseract::UNICHAR::UNICHAR(int)` |
| 134-140 | `tesseract::UNICHAR::utf8_str() const` |
| 183-193 | `tesseract::UNICHAR::const_iterator::get_utf8(char*) const` |
| 195-203 | `tesseract::UNICHAR::const_iterator::utf8_len() const` |
| 205-207 | `tesseract::UNICHAR::const_iterator::is_legal() const` |
| 241-253 | `tesseract::UNICHAR::UTF32ToUTF8[abi:cxx11](std::vector<int, std::allocator<int> > const&)` |

### `src/ccutil/unicharcompress.cpp`

Lines: 59/258 (22.9%).

Unexecuted branches (line: unhit/total): 38: 2/2, 51: 8/8, 54: 2/2, 55: 2/2, 59: 2/2, 60: 2/2, 63: 2/2, 64: 2/2, 65: 2/2, 66: 2/2, 69: 2/2, 71: 2/2, 80: 2/2, 81: 2/2, 82: 4/4, 83: 2/2, 92: 2/2, 112: 8/8, 116: 2/2, 118: 2/2, 120: 2/2, 122: 2/2, 123: 2/2, 135: 2/2, 138: 6/6, 141: 2/2, 145: 2/2, 146: 4/4, 148: 12/12, 152: 2/2, 153: 2/2, 156: 2/2, 160: 2/2, 161: 2/2, 164: 4/4, 172: 2/2, 174: 2/2, 176: 4/4, 177: 6/6, 178: 2/2, 182: 2/2, 184: 2/2, 185: 4/4, 188: 2/2, 189: 2/2, 190: 4/4, 191: 2/2, 193: 2/2, 194: 2/2, 195: 4/4, 197: 2/2, 203: 2/2, 204: 4/4, 208: 2/2, 210: 2/2, 212: 2/2, 218: 2/2, 223: 4/4, 224: 2/2, 232: 2/2, 233: 2/2, 235: 2/2, 237: 4/4, 238: 2/2, 240: 2/2, 242: 2/2, 258: 2/2, 259: 2/2, 261: 2/2, 262: 2/2, 268: 2/2, 271: 6/6, 277: 2/2, 283: 2/2, 285: 2/2, 290: 2/2, 296: 1/2, 307: 2/4, 310: 1/2, 311: 1/2, 324: 1/2, 341: 2/2, 343: 8/8, 347: 2/2, 348: 2/2, 349: 4/4, 351: 2/2, 352: 6/6, 353: 6/6, 354: 2/2, 356: 4/4, 358: 2/2, 368: 2/2, 372: 2/2, 402: 1/2, 403: 4/6, 404: 1/2, 407: 1/2, 412: 1/2, 414: 1/2, 415: 1/2, 416: 1/2, 417: 1/2, 420: 2/2, 421: 2/2, 422: 2/2, 423: 2/2, 424: 2/2, 428: 4/4, 429: 2/2, 435: 1/4, 436: 1/2, 446: 1/2, 447: 2/2, 450: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 36-43 | `tesseract::RadicalPreHash(std::vector<int, std::allocator<int> > const&)` |
| 50-73 | `tesseract::DecodeRadicalLine(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >&, std::unordered_map<int, std::unique_ptr<std::vector<int, std::allocator<int> >, std::default_delete<std::vector<int, std::allocator<int> > > >, std::hash<int>, std::equal_to<int>, std::allocator<std::pair<int const, std::unique_ptr<std::vector<int, std::allocator<int> >, std::default_delete<std::vector<int, std::allocator<int> > > > > > >*)` |
| 79-88 | `tesseract::DecodeRadicalTable(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >&, std::unordered_map<int, std::unique_ptr<std::vector<int, std::allocator<int> >, std::default_delete<std::vector<int, std::allocator<int> > > >, std::hash<int>, std::equal_to<int>, std::allocator<std::pair<int const, std::unique_ptr<std::vector<int, std::allocator<int> >, std::default_delete<std::vector<int, std::allocator<int> > > > > > >*)` |
| 91-93 | `tesseract::UnicharCompress::UnicharCompress(tesseract::UnicharCompress const&)` |
| 97-103 | `tesseract::UnicharCompress::operator=(tesseract::UnicharCompress const&)` |
| 109-226 | `tesseract::UnicharCompress::ComputeEncoding(tesseract::UNICHARSET const&, int, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >*)` |
| 230-243 | `tesseract::UnicharCompress::SetupPassThrough(tesseract::UNICHARSET const&)` |
| 247-251 | `tesseract::UnicharCompress::SetupDirect(std::vector<tesseract::RecodedCharID, std::allocator<tesseract::RecodedCharID> > const&)` |
| 254-291 | `tesseract::UnicharCompress::DefragmentCodeValues(int)` |
| 318-320 | `tesseract::UnicharCompress::Serialize(tesseract::TFile*) const` |
| 339-361 | `tesseract::UnicharCompress::GetEncodingAsString[abi:cxx11](tesseract::UNICHARSET const&) const` |
| 367-380 | `tesseract::UnicharCompress::DecomposeHangul(int, int*, int*, int*)` |

### `src/ccutil/unicharcompress.h`

Lines: 40/61 (65.6%).

Unexecuted branches (line: unhit/total): 40: 1/2, 47: 1/2, 76: 4/4, 77: 2/2, 81: 3/6, 84: 1/2, 87: 1/2, 93: 3/6, 100: 1/2, 104: 1/2, 203: 4/4, 209: 1/2, 210: 1/2, 215: 1/2, 216: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 57-62 | `tesseract::RecodedCharID::Set3(int, int, int)` |
| 63-65 | `tesseract::RecodedCharID::empty() const` |
| 75-78 | `tesseract::RecodedCharID::Serialize(tesseract::TFile*) const` |
| 202-205 | `tesseract::UnicharCompress::IsValidFirstCode(int) const` |

### `src/ccutil/unicharmap.cpp`

Lines: 53/59 (89.8%).

Unexecuted branches (line: unhit/total): 30: 3/4, 43: 2/4, 47: 1/4, 61: 1/2, 67: 7/10, 84: 2/4, 87: 2/4, 91: 1/2, 96: 1/6, 100: 3/6, 108: 1/2

Unexecuted functions:

None.

### `src/ccutil/unicharset.cpp`

Lines: 458/714 (64.1%).

Unexecuted branches (line: unhit/total): 87: 1/2, 140: 4/4, 150: 1/2, 154: 1/2, 158: 1/2, 173: 1/2, 174: 1/2, 176: 1/2, 190: 7/10, 191: 1/2, 192: 1/4, 199: 2/2, 200: 2/2, 201: 2/2, 203: 2/2, 204: 4/4, 216: 2/2, 217: 6/6, 229: 2/2, 253: 1/2, 258: 1/2, 261: 2/2, 262: 2/2, 265: 2/2, 266: 2/2, 268: 2/2, 269: 2/2, 272: 1/2, 275: 1/2, 282: 1/2, 285: 1/2, 290: 1/2, 293: 1/2, 295: 1/2, 297: 2/2, 298: 2/2, 310: 2/2, 311: 2/2, 314: 2/2, 316: 2/2, 317: 2/2, 321: 2/2, 322: 2/2, 324: 2/2, 325: 2/2, 327: 2/2, 334: 2/2, 335: 4/4, 337: 2/2, 338: 2/2, 339: 2/2, 341: 2/2, 342: 2/2, 344: 4/4, 345: 4/4, 346: 2/2, 347: 4/4, 348: 2/2, 350: 2/2, 354: 4/4, 355: 2/2, 358: 4/4, 359: 2/2, 368: 1/6, 369: 1/2, 370: 1/2, 382: 2/4, 383: 1/2, 384: 3/4, 389: 2/2, 390: 2/2, 400: 1/2, 401: 1/2, 402: 2/4, 405: 1/2, 406: 1/2, 407: 2/4, 408: 1/2, 412: 1/2, 413: 2/4, 414: 1/2, 418: 1/2, 419: 1/2, 428: 2/2, 429: 2/2, 430: 2/2, 431: 4/4, 433: 2/2, 458: 2/2, 462: 2/2, 504: 1/2, 514: 1/4, 520: 1/2, 521: 1/2, 522: 1/2, 523: 1/2, 529: 1/2, 530: 1/2, 533: 1/2, 537: 1/4, 547: 1/2, 548: 1/2, 551: 2/4, 573: 1/2, 576: 1/2, 585: 1/4, 604: 1/2, 619: 2/2, 622: 2/2, 625: 2/2, 628: 2/2, 631: 2/2, 638: 2/2, 641: 2/2, 644: 2/2, 647: 2/2, 650: 2/2, 658: 1/2, 662: 7/10, 663: 4/8, 666: 2/4, 667: 2/4, 670: 1/2, 674: 1/2, 675: 2/2, 682: 1/2, 687: 1/2, 689: 3/8, 690: 2/2, 693: 1/2, 694: 1/2, 695: 1/2, 699: 7/10, 700: 1/2, 705: 2/2, 708: 2/2, 709: 2/2, 710: 2/2, 712: 2/2, 724: 2/2, 725: 2/2, 727: 2/2, 729: 2/2, 731: 2/2, 733: 2/2, 734: 2/2, 735: 4/4, 736: 4/4, 739: 2/2, 741: 2/2, 742: 4/4, 743: 10/10, 744: 12/12, 745: 12/12, 746: 12/12, 747: 10/10, 748: 8/8, 749: 4/4, 751: 16/16, 752: 4/4, 773: 4/4, 774: 2/2, 781: 2/4, 782: 1/2, 791: 1/2, 792: 3/6, 793: 1/2, 796: 1/2, 805: 1/2, 806: 2/2, 807: 8/8, 831: 2/4, 836: 2/4, 837: 2/4, 840: 4/8, 842: 2/4, 843: 2/2, 846: 1/2, 847: 1/2, 849: 6/12, 850: 8/16, 851: 5/10, 852: 5/10, 853: 5/10, 854: 5/14, 855: 1/2, 856: 1/2, 857: 6/12, 858: 8/16, 859: 5/10, 860: 4/8, 861: 9/10, 862: 12/14, 863: 1/2, 864: 1/2, 865: 6/12, 866: 4/8, 867: 1/2, 868: 9/12, 869: 1/2, 870: 1/2, 871: 6/12, 872: 3/6, 873: 9/12, 874: 1/2, 875: 1/2, 876: 2/4, 877: 2/4, 878: 2/2, 879: 2/2, 880: 2/2, 889: 6/8, 891: 2/2, 893: 2/2, 899: 1/2, 901: 1/2, 907: 1/2, 908: 2/2, 919: 1/2, 921: 1/2, 926: 1/2, 928: 1/4, 929: 2/3, 930: 1/2, 949: 1/2, 950: 1/2, 953: 1/4, 954: 2/10, 959: 2/4, 961: 3/4, 965: 1/2, 971: 1/2, 972: 2/2, 975: 1/2, 988: 1/2, 1001: 1/2, 1016: 1/4, 1032: 1/4, 1040: 1/2, 1042: 1/2, 1047: 1/4, 1050: 1/2, 1052: 1/2, 1057: 2/4, 1060: 2/2, 1061: 2/2, 1062: 2/2, 1073: 2/2, 1076: 2/2, 1078: 2/2, 1079: 2/2, 1080: 2/2, 1084: 2/2, 1096: 1/4, 1097: 1/2, 1101: 4/4, 1104: 2/2, 1115: 2/2, 1116: 2/2, 1119: 2/2, 1120: 2/2, 1122: 2/2, 1124: 2/2, 1136: 1/4, 1137: 1/2, 1139: 2/4, 1151: 2/4, 1152: 4/4, 1163: 1/2, 1166: 1/2, 1167: 1/2, 1185: 1/2, 1187: 1/6, 1192: 1/4, 1195: 1/2, 1201: 1/2, 1202: 1/2, 1205: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 139-141 | `tesseract::UNICHARSET::UNICHAR_PROPERTIES::AnyRangeEmpty() const` |
| 196-206 | `tesseract::UNICHARSET::unichar_to_id(char const*, int) const` |
| 213-221 | `tesseract::UNICHARSET::step(char const*) const` |
| 226-230 | `tesseract::UNICHARSET::encodable_string(char const*, unsigned int*) const` |
| 309-329 | `tesseract::UNICHARSET::debug_utf8_str[abi:cxx11](char const*)` |
| 333-362 | `tesseract::UNICHARSET::debug_str[abi:cxx11](int) const` |
| 388-392 | `tesseract::UNICHARSET::set_ranges_empty()` |
| 427-436 | `tesseract::UNICHARSET::ExpandRangesFromOther(tesseract::UNICHARSET const&)` |
| 456-474 | `tesseract::UNICHARSET::AppendOtherUnicharset(tesseract::UNICHARSET const&)` |
| 478-484 | `tesseract::UNICHARSET::SizesDistinct(int, int) const` |
| 617-635 | `tesseract::UNICHARSET::get_properties(int) const` |
| 637-654 | `tesseract::UNICHARSET::get_chartype(int) const` |
| 703-713 | `tesseract::UNICHARSET::contains_unichar(char const*, int) const` |
| 715-718 | `tesseract::UNICHARSET::eq(int, char const*) const` |
| 720-756 | `tesseract::UNICHARSET::save_to_string(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >&) const` |
| 760-760 | `tesseract::LocalFilePointer::LocalFilePointer(_IO_FILE*)` |
| 761-763 | `tesseract::LocalFilePointer::fgets(char*, int)` |
| 769-776 | `tesseract::UNICHARSET::load_from_file(_IO_FILE*, bool)` |
| 1071-1086 | `tesseract::UNICHARSET::AnyRepeatedUnicodes() const` |
| 1113-1126 | `tesseract::CHAR_FRAGMENT::to_string[abi:cxx11](char const*, int, int, bool)` |

### `src/ccutil/unicharset.h`

Lines: 198/294 (67.3%).

Unexecuted branches (line: unhit/total): 289: 1/2, 290: 2/4, 291: 2/2, 294: 1/2, 295: 1/2, 296: 2/2, 327: 1/2, 329: 1/2, 381: 10/10, 498: 1/2, 501: 1/2, 507: 1/2, 510: 1/2, 516: 1/2, 519: 1/2, 525: 1/2, 528: 1/2, 534: 1/2, 537: 1/2, 543: 2/2, 546: 2/2, 588: 1/2, 593: 1/2, 614: 2/2, 619: 2/2, 631: 2/2, 635: 2/2, 648: 2/2, 652: 2/2, 676: 1/2, 679: 1/2, 680: 3/6, 681: 1/2, 688: 1/2, 691: 1/2, 710: 2/2, 713: 2/2, 719: 1/2, 722: 1/2, 728: 1/2, 731: 1/2, 737: 2/2, 740: 2/2, 741: 2/2, 764: 4/4, 765: 2/2, 776: 2/2, 779: 2/2, 867: 2/2, 894: 2/4, 919: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 82-84 | `tesseract::CHAR_FRAGMENT::get_total() const` |
| 91-93 | `tesseract::CHAR_FRAGMENT::to_string[abi:cxx11]() const` |
| 379-382 | `tesseract::UNICHARSET::save_to_file(tesseract::TFile*) const` |
| 542-548 | `tesseract::UNICHARSET::get_isngram(int) const` |
| 555-557 | `tesseract::UNICHARSET::top_bottom_useful() const` |
| 612-622 | `tesseract::UNICHARSET::get_width_stats(int, float*, float*) const` |
| 629-638 | `tesseract::UNICHARSET::get_bearing_stats(int, float*, float*) const` |
| 646-655 | `tesseract::UNICHARSET::get_advance_stats(int, float*, float*) const` |
| 709-715 | `tesseract::UNICHARSET::get_other_case(int) const` |
| 736-745 | `tesseract::UNICHARSET::to_lower(int) const` |
| 762-767 | `tesseract::UNICHARSET::has_special_codes() const` |
| 775-781 | `tesseract::UNICHARSET::get_fragment(int) const` |
| 821-823 | `tesseract::UNICHARSET::get_script(char const*) const` |
| 843-845 | `tesseract::UNICHARSET::get_islower(char const*, int) const` |
| 849-851 | `tesseract::UNICHARSET::get_isupper(char const*, int) const` |
| 855-857 | `tesseract::UNICHARSET::get_isdigit(char const*, int) const` |
| 866-871 | `tesseract::UNICHARSET::get_normed_unichar(int) const` |
| 875-877 | `tesseract::UNICHARSET::normed_ids(int) const` |
| 888-890 | `tesseract::UNICHARSET::get_script_table_size() const` |
| 932-934 | `tesseract::UNICHARSET::cyrillic_sid() const` |
| 935-937 | `tesseract::UNICHARSET::greek_sid() const` |
| 958-960 | `tesseract::UNICHARSET::script_has_upper_lower() const` |

### `src/classify/classify.cpp`

Lines: 7/7 (100.0%).

Unexecuted branches (line: unhit/total): 28: 1/2, 31: 1/2, 34: 1/2, 38: 1/2, 42: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 44-44 | `tesseract::Classify::~Classify()` |

### `src/classify/classify.h`

Lines: 2/2 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/cutil/oldlist.cpp`

Lines: 0/61 (0.0%).

Unexecuted branches (line: unhit/total): 87: 2/2, 103: 2/2, 107: 2/2, 108: 2/2, 109: 2/2, 135: 2/2, 137: 2/2, 149: 2/2, 151: 2/2, 152: 2/2, 165: 2/2, 179: 2/2, 206: 2/2, 223: 2/2, 227: 4/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 76-78 | `tesseract::is_same(void*, void*)` |
| 85-89 | `tesseract::count(tesseract::list_rec*)` |
| 99-125 | `tesseract::delete_d(tesseract::list_rec*, void*, int (*)(void*, void*))` |
| 132-141 | `tesseract::destroy(tesseract::list_rec*)` |
| 148-157 | `tesseract::destroy_nodes(tesseract::list_rec*, void (*)(void*))` |
| 164-169 | `tesseract::last(tesseract::list_rec*)` |
| 177-181 | `tesseract::pop(tesseract::list_rec*)` |
| 189-196 | `tesseract::push(tesseract::list_rec*, void*)` |
| 203-213 | `tesseract::push_last(tesseract::list_rec*, void*)` |
| 222-229 | `tesseract::search(tesseract::list_rec*, void*, int (*)(void*, void*))` |

### `src/cutil/oldlist.h`

Lines: 0/4 (0.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 107-109 | `tesseract::list_rec::first_node()` |
| 111-113 | `tesseract::list_rec::list_rest()` |

### `src/dict/context.cpp`

Lines: 14/24 (58.3%).

Unexecuted branches (line: unhit/total): 54: 1/2, 67: 2/2, 71: 2/2, 73: 4/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 66-77 | `tesseract::Dict::absolute_garbage(tesseract::WERD_CHOICE const&, tesseract::UNICHARSET const&)` |

### `src/dict/dawg.cpp`

Lines: 87/334 (26.0%).

Unexecuted branches (line: unhit/total): 45: 2/2, 50: 2/2, 52: 2/2, 55: 2/2, 72: 2/2, 79: 2/2, 81: 2/2, 82: 2/2, 83: 2/2, 84: 4/4, 87: 4/4, 89: 2/2, 90: 8/8, 91: 6/6, 93: 2/2, 97: 2/2, 100: 2/2, 102: 2/2, 103: 2/2, 110: 2/2, 112: 2/2, 118: 2/2, 119: 2/2, 135: 4/4, 136: 2/2, 138: 2/2, 148: 4/4, 149: 2/2, 153: 2/2, 155: 2/2, 156: 2/2, 157: 2/2, 158: 2/2, 159: 4/4, 160: 2/2, 162: 2/2, 163: 2/2, 164: 2/2, 172: 6/6, 175: 2/2, 176: 2/2, 178: 4/4, 187: 2/2, 189: 2/2, 190: 2/2, 194: 2/2, 203: 1/2, 219: 1/2, 242: 3/6, 252: 1/2, 262: 1/2, 269: 1/2, 276: 2/2, 296: 2/2, 298: 2/2, 299: 2/2, 300: 2/2, 306: 2/2, 309: 2/2, 314: 2/2, 316: 8/8, 318: 2/2, 319: 2/2, 320: 2/2, 327: 2/2, 330: 2/2, 334: 2/2, 343: 2/2, 346: 2/2, 348: 2/2, 350: 2/2, 355: 1/2, 356: 2/2, 362: 2/4, 365: 1/2, 366: 2/2, 371: 2/4, 376: 2/4, 377: 2/2, 380: 2/4, 383: 1/2, 384: 2/2, 388: 1/2, 389: 2/2, 393: 1/2, 394: 2/2, 397: 1/2, 399: 1/2, 400: 2/4, 401: 2/4, 402: 2/2, 412: 1/2, 413: 2/2, 414: 2/2, 426: 1/2, 429: 2/4, 435: 1/4, 436: 2/2, 437: 2/2, 448: 1/2, 449: 1/2, 450: 2/2, 451: 2/2, 458: 4/4, 459: 2/2, 460: 2/2, 467: 1/2, 469: 2/2, 470: 2/2, 471: 2/2, 484: 2/2, 488: 2/2, 491: 2/2, 493: 4/4, 495: 2/2, 496: 2/2, 497: 2/2, 501: 2/2, 504: 4/4, 505: 6/6, 508: 2/2, 525: 2/2, 526: 2/2, 529: 2/2, 533: 4/4, 536: 4/4, 542: 2/2, 543: 4/4, 549: 4/4, 553: 2/2, 554: 2/2, 555: 2/2, 558: 2/2, 559: 4/4, 564: 4/4, 568: 2/2, 570: 2/2, 573: 4/4, 574: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 41-41 | `tesseract::Dawg::~Dawg()` |
| 43-64 | `tesseract::Dawg::prefix_in_dawg(tesseract::WERD_CHOICE const&, bool) const` |
| 66-68 | `tesseract::Dawg::word_in_dawg(tesseract::WERD_CHOICE const&) const` |
| 70-106 | `tesseract::Dawg::check_for_words(char const*, tesseract::UNICHARSET const&, bool) const` |
| 108-113 | `tesseract::Dawg::iterate_words(tesseract::UNICHARSET const&, std::function<void (tesseract::WERD_CHOICE const*)>) const` |
| 115-120 | `tesseract::CallWithUTF8(std::function<void (char const*)> const&, tesseract::WERD_CHOICE const*)` |
| 131-139 | `tesseract::Dawg::iterate_words(tesseract::UNICHARSET const&, std::function<void (char const*)> const&) const` |
| 141-168 | `tesseract::Dawg::iterate_words_rec(tesseract::WERD_CHOICE const&, long, std::vector<long, std::allocator<long> >&, std::function<void (tesseract::WERD_CHOICE const*)> const&) const` |
| 170-200 | `tesseract::Dawg::match_words(tesseract::WERD_CHOICE*, unsigned int, long, int) const` |
| 275-340 | `tesseract::SquishedDawg::print_node(long, int) const` |
| 342-352 | `tesseract::SquishedDawg::print_edge(long) const` |
| 477-516 | `tesseract::SquishedDawg::build_node_map(int*) const` |
| 518-583 | `tesseract::SquishedDawg::write_squished_dawg(tesseract::TFile*)` |

### `src/dict/dawg.h`

Lines: 71/129 (55.0%).

Unexecuted branches (line: unhit/total): 214: 1/2, 256: 1/2, 259: 1/2, 260: 2/2, 274: 1/2, 275: 2/4, 363: 1/2, 364: 4/6, 365: 2/2, 390: 1/2, 391: 2/2, 397: 1/2, 402: 1/2, 405: 2/2, 438: 2/2, 439: 2/2, 440: 2/2, 441: 2/2, 448: 1/2, 468: 6/6, 473: 6/6, 474: 2/2, 476: 2/2, 480: 2/2, 544: 2/4, 549: 4/4, 573: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 56-56 | `tesseract::NodeChild::NodeChild(int, long)` |
| 181-184 | `tesseract::Dawg::unichar_id_to_patterns(int, tesseract::UNICHARSET const&, std::vector<int, std::allocator<int> >*) const` |
| 189-193 | `tesseract::Dawg::pattern_loop_edge(long, int, bool) const` |
| 209-211 | `tesseract::Dawg::marker_flag_from_edge_rec(unsigned long const&) const` |
| 227-230 | `tesseract::Dawg::set_next_node_in_edge_rec(unsigned long*, long)` |
| 232-234 | `tesseract::Dawg::set_marker_flag_in_edge_rec(unsigned long*)` |
| 432-443 | `tesseract::SquishedDawg::SquishedDawg(unsigned long*, unsigned int, tesseract::DawgType, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&, tesseract::PermuterType, int, int)` |
| 465-481 | `tesseract::SquishedDawg::unichar_ids_of(long, std::vector<tesseract::NodeChild, std::allocator<tesseract::NodeChild> >*, bool) const` |
| 496-498 | `tesseract::SquishedDawg::edge_letter(long) const` |
| 525-527 | `tesseract::SquishedDawg::set_next_node(long, long)` |
| 548-551 | `tesseract::SquishedDawg::backward_edge(long) const` |
| 571-577 | `tesseract::SquishedDawg::print_all(char const*)` |

### `src/dict/dawg_cache.cpp`

Lines: 31/48 (64.6%).

Unexecuted branches (line: unhit/total): 45: 1/2, 46: 1/2, 47: 1/2, 48: 3/6, 52: 1/2, 53: 2/4, 58: 4/7, 89: 4/6, 90: 2/4, 93: 2/2

Unexecuted functions:

None.

### `src/dict/dawg_cache.h`

Lines: 2/5 (40.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 42-44 | `tesseract::DawgCache::DeleteUnusedDawgs()` |

### `src/dict/dict.cpp`

Lines: 240/524 (45.8%).

Unexecuted branches (line: unhit/total): 39: 1/2, 41: 1/2, 44: 1/2, 46: 1/2, 50: 1/2, 51: 1/2, 52: 1/2, 54: 1/2, 58: 1/2, 62: 1/2, 66: 1/2, 70: 1/2, 74: 1/2, 78: 1/2, 82: 1/2, 86: 1/2, 90: 1/2, 95: 1/2, 97: 1/2, 101: 1/2, 102: 1/2, 106: 1/2, 107: 1/2, 109: 1/2, 111: 1/2, 113: 1/2, 117: 1/2, 119: 1/2, 120: 1/2, 124: 1/2, 126: 1/2, 130: 1/2, 135: 1/2, 136: 1/2, 138: 1/2, 142: 1/2, 167: 1/2, 168: 1/2, 176: 1/4, 182: 1/2, 191: 1/2, 203: 2/2, 205: 2/2, 206: 2/2, 207: 2/2, 210: 2/2, 212: 2/2, 213: 2/2, 214: 2/2, 217: 2/2, 219: 2/2, 220: 2/2, 221: 2/2, 224: 2/2, 226: 2/2, 230: 2/2, 232: 2/2, 233: 2/2, 234: 2/2, 237: 2/2, 239: 2/2, 240: 2/2, 241: 2/2, 246: 6/6, 248: 6/6, 249: 2/2, 250: 2/2, 252: 2/2, 253: 2/2, 255: 4/4, 257: 2/2, 258: 2/2, 260: 2/2, 264: 6/6, 266: 6/6, 267: 2/2, 268: 2/2, 269: 2/2, 271: 2/2, 272: 2/2, 274: 4/4, 275: 2/2, 276: 2/2, 278: 2/2, 282: 2/2, 283: 4/4, 284: 2/2, 287: 2/2, 288: 4/4, 294: 1/2, 296: 1/2, 297: 1/2, 298: 1/2, 301: 1/2, 303: 1/2, 304: 1/2, 305: 1/2, 308: 1/2, 310: 1/2, 311: 1/2, 312: 1/2, 319: 3/6, 321: 6/6, 322: 2/2, 323: 2/2, 325: 2/2, 326: 2/2, 328: 4/4, 330: 2/2, 331: 2/2, 333: 2/2, 337: 3/6, 339: 6/6, 340: 2/2, 341: 2/2, 342: 2/2, 344: 2/2, 345: 2/2, 347: 4/4, 348: 2/2, 349: 2/2, 351: 2/2, 359: 1/2, 367: 1/2, 370: 3/8, 372: 1/2, 375: 1/2, 385: 2/4, 386: 2/2, 390: 1/2, 391: 2/2, 395: 1/2, 400: 1/2, 411: 3/4, 413: 1/2, 415: 2/2, 416: 8/8, 417: 6/6, 423: 1/4, 438: 1/2, 441: 1/4, 443: 2/2, 448: 1/2, 450: 1/2, 451: 1/2, 456: 1/2, 457: 1/2, 459: 1/2, 460: 2/2, 462: 1/2, 468: 3/10, 474: 1/2, 476: 1/2, 477: 2/2, 479: 1/2, 482: 1/2, 485: 2/4, 492: 2/8, 495: 1/2, 497: 1/4, 499: 1/2, 502: 1/2, 505: 1/4, 518: 1/2, 519: 2/2, 526: 1/2, 530: 2/4, 532: 1/2, 533: 2/2, 537: 1/2, 538: 2/2, 540: 4/10, 541: 2/2, 542: 2/2, 549: 2/8, 550: 2/4, 553: 1/2, 563: 1/4, 566: 1/2, 567: 2/2, 574: 2/2, 578: 2/2, 579: 2/2, 580: 2/2, 583: 2/2, 585: 4/4, 586: 2/2, 587: 2/2, 590: 2/2, 591: 2/2, 593: 2/2, 595: 2/2, 598: 4/4, 601: 2/2, 612: 1/2, 614: 2/2, 615: 2/2, 617: 2/2, 626: 1/2, 627: 1/2, 630: 5/8, 634: 1/2, 635: 1/2, 638: 2/4, 639: 2/2, 640: 2/2, 655: 2/2, 661: 6/6, 666: 2/2, 669: 2/2, 670: 2/2, 675: 2/2, 682: 6/6, 683: 2/2, 687: 2/2, 688: 6/6, 689: 2/2, 690: 2/2, 697: 2/2, 698: 2/2, 699: 2/2, 700: 2/2, 701: 2/2, 702: 2/2, 703: 4/4, 705: 4/4, 706: 2/2, 713: 4/4, 715: 4/4, 716: 6/6, 722: 2/2, 724: 4/4, 740: 2/2, 744: 2/2, 745: 2/2, 749: 2/2, 750: 4/4, 753: 2/2, 759: 2/2, 760: 2/2, 763: 2/2, 769: 2/2, 770: 8/8, 774: 2/2, 780: 2/2, 787: 2/2, 793: 2/2, 796: 2/2, 804: 1/2, 805: 4/6, 806: 2/2, 807: 2/2, 810: 1/2, 816: 1/2, 821: 2/6, 835: 2/4, 838: 2/2, 845: 2/2, 846: 2/2, 850: 2/2, 853: 2/2, 859: 2/2, 860: 2/2, 862: 8/8, 863: 2/2, 865: 2/2, 868: 2/2, 869: 2/2, 871: 8/8, 872: 2/2, 874: 2/2, 877: 2/2, 878: 2/2, 879: 2/2, 881: 2/2, 885: 2/2, 888: 2/2, 891: 2/2, 893: 4/4, 894: 2/2, 895: 6/6, 896: 4/4, 898: 6/6, 900: 2/2, 903: 2/2, 904: 6/6, 905: 4/4, 915: 1/2, 918: 1/2, 921: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 201-289 | `tesseract::Dict::Load(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&, tesseract::TessdataManager*)` |
| 572-606 | `tesseract::Dict::ProcessPatternEdges(tesseract::Dawg const*, tesseract::DawgPosition const&, int, bool, tesseract::DawgArgs*, tesseract::PermuterType*) const` |
| 648-709 | `tesseract::Dict::add_document_word(tesseract::WERD_CHOICE const&)` |
| 711-800 | `tesseract::Dict::adjust_word(tesseract::WERD_CHOICE*, bool, tesseract::XHeightConsistencyEnum, float, bool, bool)` |
| 837-882 | `tesseract::Dict::valid_bigram(tesseract::WERD_CHOICE const&, tesseract::WERD_CHOICE const&) const` |
| 884-910 | `tesseract::Dict::valid_punctuation(tesseract::WERD_CHOICE const&)` |

### `src/dict/dict.h`

Lines: 36/57 (63.2%).

Unexecuted branches (line: unhit/total): 136: 2/4, 140: 1/2, 146: 2/2, 148: 2/2, 298: 2/2, 301: 2/2, 410: 1/2, 436: 3/6, 437: 3/8, 438: 2/2, 449: 2/2, 450: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 145-152 | `tesseract::Dict::copy_hyphen_info(tesseract::WERD_CHOICE*) const` |
| 297-304 | `tesseract::Dict::ResetDocumentDictionary()` |
| 364-370 | `tesseract::Dict::def_probability_in_context(char const*, char const*, int, char const*, int)` |
| 383-385 | `tesseract::Dict::GetDawg(int) const` |
| 448-451 | `tesseract::Dict::valid_word(char const*) const` |

### `src/dict/stopper.cpp`

Lines: 32/171 (18.7%).

Unexecuted branches (line: unhit/total): 47: 2/2, 51: 2/2, 59: 2/2, 61: 4/4, 74: 4/4, 79: 4/4, 82: 4/4, 85: 2/2, 91: 2/2, 96: 2/2, 97: 8/8, 100: 2/2, 112: 1/2, 118: 1/2, 119: 6/6, 120: 4/4, 121: 2/2, 126: 3/6, 138: 1/2, 143: 1/6, 144: 1/2, 149: 1/2, 380: 2/2, 381: 2/2, 385: 2/2, 386: 4/4, 387: 2/2, 388: 4/4, 399: 4/4, 400: 2/2, 402: 4/4, 403: 6/6, 405: 2/2, 406: 2/2, 407: 2/2, 409: 2/2, 412: 2/2, 418: 6/6, 424: 2/2, 425: 2/2, 429: 2/2, 430: 2/2, 431: 2/2, 433: 2/2, 436: 2/2, 437: 2/2, 438: 2/2, 439: 2/2, 474: 2/2, 479: 2/2, 483: 2/2, 496: 2/2, 502: 2/2, 506: 2/2, 507: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 42-109 | `tesseract::Dict::AcceptableChoice(tesseract::WERD_CHOICE const&, tesseract::XHeightConsistencyEnum)` |
| 362-364 | `tesseract::Dict::SetupStopperPass1()` |
| 366-368 | `tesseract::Dict::SetupStopperPass2()` |
| 370-441 | `tesseract::Dict::ReplaceAmbig(int, int, int, tesseract::WERD_CHOICE*, tesseract::MATRIX*)` |
| 464-517 | `tesseract::Dict::UniformCertainties(tesseract::WERD_CHOICE const&)` |

### `src/dict/trie.cpp`

Lines: 0/452 (0.0%).

Unexecuted branches (line: unhit/total): 59: 2/2, 60: 2/2, 72: 2/2, 76: 2/2, 80: 2/2, 85: 2/2, 87: 4/4, 92: 2/2, 95: 2/2, 99: 2/2, 106: 2/2, 108: 2/2, 121: 2/2, 124: 4/4, 126: 4/4, 127: 4/4, 135: 4/4, 137: 2/2, 143: 2/2, 145: 2/2, 146: 2/2, 147: 2/2, 149: 2/2, 151: 2/2, 152: 2/2, 153: 2/2, 154: 2/2, 164: 6/6, 166: 2/2, 176: 2/2, 179: 2/2, 180: 4/4, 183: 2/2, 184: 6/6, 199: 2/2, 200: 2/2, 205: 2/2, 207: 6/6, 208: 2/2, 209: 2/2, 211: 2/2, 212: 2/2, 214: 4/4, 215: 2/2, 217: 2/2, 219: 2/2, 226: 2/2, 229: 2/2, 235: 2/2, 236: 2/2, 237: 2/2, 238: 2/2, 240: 2/2, 244: 4/4, 254: 6/6, 255: 2/2, 256: 2/2, 258: 4/4, 259: 4/4, 262: 2/2, 267: 8/8, 271: 2/2, 272: 2/2, 273: 2/2, 281: 2/2, 282: 2/2, 289: 4/4, 292: 2/2, 294: 2/2, 302: 2/2, 303: 2/2, 307: 4/4, 309: 2/2, 311: 4/4, 312: 2/2, 314: 2/2, 316: 2/2, 317: 2/2, 319: 2/2, 325: 2/2, 326: 2/2, 327: 8/8, 330: 10/10, 332: 2/2, 334: 4/4, 335: 2/2, 336: 4/4, 337: 2/2, 341: 3/3, 365: 2/2, 368: 2/2, 370: 2/2, 374: 2/2, 376: 2/2, 380: 2/2, 386: 2/2, 388: 2/2, 390: 2/2, 392: 2/2, 394: 2/2, 396: 2/2, 404: 2/2, 405: 2/2, 409: 2/2, 410: 2/2, 411: 2/2, 417: 4/4, 421: 2/2, 424: 2/2, 426: 2/2, 428: 4/4, 430: 2/2, 431: 2/2, 444: 2/2, 447: 2/2, 449: 2/2, 453: 2/2, 454: 2/2, 456: 2/2, 458: 6/6, 459: 2/2, 461: 2/2, 464: 2/2, 465: 2/2, 469: 2/2, 470: 4/4, 472: 4/4, 473: 2/2, 474: 4/4, 475: 2/2, 479: 4/4, 480: 2/2, 481: 2/2, 483: 2/2, 491: 4/4, 494: 2/2, 495: 4/4, 498: 2/2, 500: 6/6, 502: 2/2, 503: 2/2, 504: 2/2, 505: 2/2, 507: 2/2, 508: 2/2, 509: 2/2, 511: 2/2, 513: 2/2, 533: 2/2, 534: 2/2, 536: 2/2, 537: 2/2, 539: 2/2, 540: 2/2, 544: 2/2, 546: 2/2, 553: 4/4, 555: 2/2, 558: 2/2, 561: 4/4, 565: 2/2, 573: 6/6, 578: 2/2, 579: 2/2, 580: 2/2, 581: 2/2, 582: 2/2, 583: 2/2, 584: 2/2, 585: 2/2, 595: 2/2, 601: 2/2, 604: 6/6, 610: 2/2, 611: 2/2, 621: 2/2, 626: 2/2, 629: 2/2, 630: 2/2, 632: 2/2, 635: 2/2, 641: 2/2, 646: 2/2, 648: 2/2, 652: 2/2, 655: 2/2, 656: 4/4, 657: 2/2, 658: 2/2, 669: 2/2, 673: 2/2, 674: 2/2, 675: 2/2, 677: 2/2, 678: 2/2, 686: 2/2, 692: 2/2, 693: 2/2, 697: 2/2, 700: 2/2, 702: 6/6, 707: 2/2, 709: 2/2, 714: 2/2, 715: 2/2, 719: 8/8, 720: 2/2, 726: 2/2, 733: 2/2, 734: 2/2, 742: 8/8, 743: 2/2, 749: 4/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 47-49 | `tesseract::Trie::get_reverse_policy_name(tesseract::Trie::RTLReversePolicy)` |
| 53-55 | `tesseract::root_back_key(long, int)` |
| 58-67 | `tesseract::Trie::clear()` |
| 69-117 | `tesseract::Trie::edge_char_of(long, long, int, bool, int, unsigned long**, long*) const` |
| 119-158 | `tesseract::Trie::add_edge_linkage(long, long, bool, int, bool, int)` |
| 160-173 | `tesseract::Trie::add_word_ending(unsigned long*, long, bool, int)` |
| 175-278 | `tesseract::Trie::add_word_to_dawg(tesseract::WERD_CHOICE const&, std::vector<bool, std::allocator<bool> > const*)` |
| 280-284 | `tesseract::Trie::new_dawg_node()` |
| 286-295 | `tesseract::Trie::read_and_add_word_list(char const*, tesseract::UNICHARSET const&, tesseract::Trie::RTLReversePolicy)` |
| 293-293 | `auto tesseract::Trie::read_and_add_word_list(char const*, tesseract::UNICHARSET const&, tesseract::Trie::RTLReversePolicy)::{lambda(auto:1&, auto:2&)#1}::operator()<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > >(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >&, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >&) const` |
| 297-321 | `tesseract::Trie::read_word_list(char const*, std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > >*)` |
| 323-343 | `tesseract::Trie::add_word_list(std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > > const&, tesseract::UNICHARSET const&, tesseract::Trie::RTLReversePolicy)` |
| 345-360 | `tesseract::Trie::initialize_patterns(tesseract::UNICHARSET*)` |
| 362-383 | `tesseract::Trie::unichar_id_to_patterns(int, tesseract::UNICHARSET const&, std::vector<int, std::allocator<int> >*) const` |
| 385-401 | `tesseract::Trie::character_class_to_pattern(char)` |
| 403-485 | `tesseract::Trie::read_pattern_list(char const*, tesseract::UNICHARSET const&)` |
| 487-516 | `tesseract::Trie::remove_edge_linkage(long, long, int, bool, int)` |
| 530-574 | `tesseract::Trie::trie_to_dawg()` |
| 576-617 | `tesseract::Trie::eliminate_redundant_edges(long, unsigned long const&, unsigned long const&)` |
| 619-665 | `tesseract::Trie::reduce_lettered_edges(long, int, long, std::vector<unsigned long, std::allocator<unsigned long> >*, std::vector<bool, std::allocator<bool> >&)` |
| 667-681 | `tesseract::Trie::sort_edges(std::vector<unsigned long, std::allocator<unsigned long> >*)` |
| 683-723 | `tesseract::Trie::reduce_node_input(long, std::vector<bool, std::allocator<bool> >&)` |
| 725-754 | `tesseract::Trie::print_node(long, int) const` |

### `src/dict/trie.h`

Lines: 0/90 (0.0%).

Unexecuted branches (line: unhit/total): 83: 2/2, 85: 2/2, 88: 2/2, 89: 2/2, 100: 4/4, 113: 2/2, 114: 6/6, 115: 2/2, 126: 4/4, 137: 4/4, 145: 4/4, 243: 2/2, 247: 2/2, 248: 2/2, 250: 2/2, 300: 2/2, 303: 2/2, 306: 2/2, 314: 6/6, 323: 4/4, 330: 2/2, 352: 2/2, 353: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 81-86 | `tesseract::Trie::Trie(tesseract::DawgType, std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&, tesseract::PermuterType, int, int)` |
| 87-91 | `tesseract::Trie::~Trie()` |
| 87-91 | `tesseract::Trie::~Trie()` |
| 97-105 | `tesseract::Trie::edge_char_of(long, int, bool) const` |
| 111-119 | `tesseract::Trie::unichar_ids_of(long, std::vector<tesseract::NodeChild, std::allocator<tesseract::NodeChild> >*, bool) const` |
| 125-130 | `tesseract::Trie::next_node(long) const` |
| 136-141 | `tesseract::Trie::end_of_word(long) const` |
| 144-149 | `tesseract::Trie::edge_letter(long) const` |
| 152-155 | `tesseract::Trie::KillEdge(unsigned long*) const` |
| 156-158 | `tesseract::Trie::DeadEdge(unsigned long const&) const` |
| 241-252 | `tesseract::Trie::pattern_loop_edge(long, int, bool) const` |
| 264-266 | `tesseract::Trie::add_word_to_dawg(tesseract::WERD_CHOICE const&)` |
| 286-291 | `tesseract::Trie::deref_edge_ref(long) const` |
| 293-295 | `tesseract::Trie::make_edge_ref(long, long) const` |
| 297-311 | `tesseract::Trie::link_edge(unsigned long*, long, bool, int, bool, int)` |
| 313-318 | `tesseract::Trie::print_edge_rec(unsigned long const&) const` |
| 321-324 | `tesseract::Trie::can_be_eliminated(unsigned long const&)` |
| 328-334 | `tesseract::Trie::print_all(char const*, int)` |
| 350-354 | `tesseract::Trie::add_new_edge(long, long, bool, bool, int)` |
| 371-374 | `tesseract::Trie::remove_edge(long, long, bool, int)` |

### `src/lstm/convolve.cpp`

Lines: 33/64 (51.6%).

Unexecuted branches (line: unhit/total): 41: 6/6, 46: 1/2, 49: 1/2, 52: 3/6, 60: 1/2, 66: 1/2, 80: 1/2, 82: 1/2, 89: 1/4, 91: 1/2, 96: 1/4, 98: 1/2, 100: 1/2, 105: 1/4, 117: 2/2, 119: 2/2, 120: 2/2, 122: 2/2, 127: 2/2, 129: 4/4, 131: 2/2, 133: 4/4, 134: 4/4, 139: 4/4, 140: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 40-42 | `tesseract::Convolve::Serialize(tesseract::TFile*) const` |
| 115-142 | `tesseract::Convolve::Backward(bool, tesseract::NetworkIO const&, tesseract::NetworkScratch*, tesseract::NetworkIO*)` |

### `src/lstm/convolve.h`

Lines: 1/6 (16.7%).

Unexecuted branches (line: unhit/total): 40: 6/6

Unexecuted functions:

| Lines | Function |
|---:|---|
| 39-41 | `tesseract::Convolve::spec[abi:cxx11]() const` |
| 59-61 | `tesseract::Convolve::DebugWeights()` |

### `src/lstm/dropout.cpp`

Lines: 0/33 (0.0%).

Unexecuted branches (line: unhit/total): 33: 2/2, 35: 2/2, 47: 12/12, 54: 10/10, 57: 2/2, 77: 2/2, 89: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 31-37 | `tesseract::Dropout::Dropout(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&, int, float, unsigned int)` |
| 39-42 | `tesseract::Dropout::DebugWeights()` |
| 45-48 | `tesseract::Dropout::Serialize(tesseract::TFile*) const` |
| 51-65 | `tesseract::Dropout::DeSerialize(tesseract::TFile*)` |
| 69-80 | `tesseract::Dropout::Forward(bool, tesseract::NetworkIO const&, tesseract::TransposedArray const*, tesseract::NetworkScratch*, tesseract::NetworkIO*)` |
| 84-93 | `tesseract::Dropout::Backward(bool, tesseract::NetworkIO const&, tesseract::NetworkScratch*, tesseract::NetworkIO*)` |

### `src/lstm/fullyconnected.cpp`

Lines: 68/176 (38.6%).

Unexecuted branches (line: unhit/total): 43: 3/6, 51: 1/2, 53: 1/2, 64: 2/2, 66: 2/2, 69: 2/2, 71: 2/2, 75: 4/4, 94: 4/4, 113: 2/2, 116: 2/2, 124: 1/2, 130: 3/6, 141: 1/2, 143: 1/2, 144: 1/6, 148: 1/2, 149: 1/2, 151: 1/2, 153: 1/2, 154: 1/2, 155: 1/2, 157: 1/2, 158: 1/2, 161: 1/2, 162: 1/2, 176: 2/4, 178: 1/2, 179: 1/2, 181: 1/2, 182: 4/6, 183: 2/2, 189: 4/6, 190: 2/2, 192: 1/2, 208: 1/2, 211: 4/4, 214: 2/2, 223: 1/2, 225: 1/2, 227: 1/2, 229: 1/2, 231: 3/4, 233: 2/2, 240: 4/6, 262: 2/2, 263: 2/2, 264: 2/2, 265: 2/2, 268: 2/2, 269: 2/2, 270: 2/2, 271: 2/2, 274: 2/2, 276: 2/2, 282: 2/2, 286: 2/2, 290: 2/2, 291: 2/2, 292: 2/2, 295: 2/2, 296: 2/2, 297: 2/2, 309: 2/2, 311: 2/2, 313: 2/2, 315: 2/2, 317: 2/2, 319: 6/6, 325: 2/2, 332: 2/2, 349: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 63-80 | `tesseract::FullyConnected::SetEnableTraining(tesseract::TrainingState)` |
| 84-88 | `tesseract::FullyConnected::InitWeights(float, tesseract::TRand*)` |
| 93-99 | `tesseract::FullyConnected::RemapOutputs(int, std::vector<int, std::allocator<int> > const&)` |
| 102-104 | `tesseract::FullyConnected::ConvertToInt()` |
| 107-109 | `tesseract::FullyConnected::DebugWeights()` |
| 112-120 | `tesseract::FullyConnected::Serialize(tesseract::TFile*) const` |
| 255-305 | `tesseract::FullyConnected::Backward(bool, tesseract::NetworkIO const&, tesseract::NetworkScratch*, tesseract::NetworkIO*)` |
| 307-329 | `tesseract::FullyConnected::BackwardTimeStep(tesseract::NetworkIO const&, int, float*, tesseract::TransposedArray*, float*)` |
| 331-337 | `tesseract::FullyConnected::FinishBackward(tesseract::TransposedArray const&)` |
| 341-343 | `tesseract::FullyConnected::Update(float, float, float, int)` |
| 348-352 | `tesseract::FullyConnected::CountAlternators(tesseract::Network const&, float*, float*) const` |

### `src/lstm/fullyconnected.h`

Lines: 1/23 (4.3%).

Unexecuted branches (line: unhit/total): 40: 2/2, 41: 4/4, 42: 2/2, 43: 4/4, 44: 2/2, 45: 4/4, 46: 2/2, 47: 4/4, 48: 2/2, 49: 4/4, 50: 2/2, 51: 4/4, 52: 2/2, 53: 4/4, 55: 4/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 38-58 | `tesseract::FullyConnected::spec[abi:cxx11]() const` |
| 62-64 | `tesseract::FullyConnected::ChangeType(tesseract::NetworkType)` |

### `src/lstm/functions.h`

Lines: 43/136 (31.6%).

Unexecuted branches (line: unhit/total): 46: 2/2, 52: 2/2, 64: 2/2, 68: 2/2, 92: 2/2, 95: 2/2, 103: 4/4, 108: 2/2, 116: 2/2, 131: 2/2, 134: 2/2, 142: 4/4, 171: 2/2, 171: 2/2, 171: 2/2, 200: 1/2, 202: 2/2, 215: 1/2, 235: 1/2, 249: 2/2, 271: 2/2, 293: 4/4, 298: 2/2, 299: 2/2, 305: 2/2, 306: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 45-61 | `tesseract::Tanh(float)` |
| 63-77 | `tesseract::Logistic(float)` |
| 86-88 | `tesseract::FPrime::operator()(float) const` |
| 91-99 | `tesseract::ClipFFunc::operator()(float) const` |
| 102-104 | `tesseract::ClipFPrime::operator()(float) const` |
| 107-112 | `tesseract::Relu::operator()(float) const` |
| 115-117 | `tesseract::ReluPrime::operator()(float) const` |
| 125-127 | `tesseract::GPrime::operator()(float) const` |
| 130-138 | `tesseract::ClipGFunc::operator()(float) const` |
| 141-143 | `tesseract::ClipGPrime::operator()(float) const` |
| 146-148 | `tesseract::HFunc::operator()(float) const` |
| 151-154 | `tesseract::HPrime::operator()(float) const` |
| 169-174 | `void tesseract::FuncInplace<tesseract::ClipFFunc>(int, float*)` |
| 169-174 | `void tesseract::FuncInplace<tesseract::ClipGFunc>(int, float*)` |
| 169-174 | `void tesseract::FuncInplace<tesseract::Relu>(int, float*)` |
| 243-245 | `tesseract::CopyVector(unsigned int, float const*, float*)` |
| 248-252 | `tesseract::AccumulateVector(int, float const*, float*)` |
| 269-274 | `tesseract::SumVectors(int, float const*, float const*, float const*, float const*, float const*, float*)` |
| 278-280 | `void tesseract::ZeroVector<signed char>(unsigned int, signed char*)` |
| 292-308 | `tesseract::CodeInBinary(int, int, float*)` |

### `src/lstm/input.cpp`

Lines: 34/57 (59.6%).

Unexecuted branches (line: unhit/total): 34: 2/2, 41: 4/4, 88: 1/2, 89: 1/2, 90: 2/2, 93: 2/4, 94: 2/2, 95: 2/2, 112: 1/2, 116: 1/2, 118: 2/2, 119: 2/2, 121: 2/2, 126: 1/2, 128: 1/2, 131: 1/2, 133: 1/2, 136: 2/4, 139: 2/2, 140: 2/2, 143: 1/2, 144: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 32-37 | `tesseract::Input::Input(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&, tesseract::StaticShape const&)` |
| 40-42 | `tesseract::Input::Serialize(tesseract::TFile*) const` |
| 72-76 | `tesseract::Input::Backward(bool, tesseract::NetworkIO const&, tesseract::NetworkScratch*, tesseract::NetworkIO*)` |

### `src/lstm/input.h`

Lines: 5/13 (38.5%).

Unexecuted branches (line: unhit/total): 36: 4/4, 37: 4/4, 38: 2/2, 39: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 35-40 | `tesseract::Input::spec[abi:cxx11]() const` |
| 97-99 | `tesseract::Input::DebugWeights()` |

### `src/lstm/lstm.cpp`

Lines: 127/415 (30.6%).

Unexecuted branches (line: unhit/total): 98: 2/2, 108: 16/24, 109: 1/2, 112: 1/4, 115: 3/4, 116: 4/4, 117: 2/2, 118: 8/8, 120: 2/2, 121: 2/2, 124: 4/4, 126: 2/4, 127: 1/2, 138: 1/2, 139: 2/2, 147: 2/2, 149: 2/2, 152: 2/2, 154: 2/2, 158: 4/4, 159: 2/2, 160: 6/6, 168: 2/2, 178: 2/2, 179: 6/6, 185: 2/2, 194: 2/2, 203: 2/2, 204: 6/6, 209: 2/2, 216: 2/2, 217: 6/6, 220: 2/2, 221: 6/6, 222: 4/4, 224: 2/2, 231: 2/2, 234: 2/2, 237: 2/2, 238: 6/6, 241: 2/2, 245: 6/6, 254: 1/2, 257: 1/2, 259: 1/2, 266: 1/6, 269: 1/2, 280: 2/4, 284: 1/6, 287: 3/6, 291: 2/6, 294: 1/2, 296: 2/4, 298: 2/2, 299: 6/6, 300: 2/2, 301: 2/2, 314: 1/2, 315: 1/2, 316: 1/2, 317: 2/2, 319: 1/2, 321: 1/2, 323: 1/2, 327: 1/6, 328: 1/2, 331: 1/2, 335: 1/2, 337: 1/2, 342: 1/2, 344: 1/2, 345: 2/2, 346: 2/2, 347: 2/2, 348: 2/2, 350: 2/2, 357: 1/2, 358: 2/2, 360: 2/2, 361: 2/2, 362: 2/2, 364: 2/2, 367: 1/2, 368: 1/2, 370: 1/2, 375: 1/2, 377: 4/4, 384: 1/2, 385: 1/2, 386: 2/2, 388: 1/2, 389: 1/2, 390: 2/2, 393: 1/2, 402: 2/4, 404: 1/2, 406: 1/2, 411: 2/4, 413: 1/2, 415: 1/2, 420: 2/4, 422: 1/2, 424: 1/2, 427: 1/2, 428: 2/2, 429: 4/4, 431: 2/2, 433: 2/2, 439: 2/4, 441: 1/2, 443: 1/2, 448: 1/2, 450: 2/2, 452: 2/2, 454: 2/2, 455: 2/2, 464: 1/2, 465: 1/2, 467: 2/2, 468: 2/2, 469: 2/2, 470: 2/2, 471: 2/2, 472: 2/2, 475: 1/2, 476: 1/2, 477: 2/2, 479: 1/2, 480: 2/2, 481: 2/2, 482: 4/4, 484: 2/2, 486: 2/2, 487: 2/2, 492: 1/4, 493: 1/2, 494: 1/2, 497: 1/2, 500: 1/2, 506: 1/4, 510: 1/4, 524: 2/4, 535: 2/2, 539: 2/2, 542: 2/2, 543: 2/2, 547: 2/2, 548: 2/2, 549: 2/2, 553: 2/2, 555: 2/2, 556: 2/2, 557: 2/2, 558: 2/2, 559: 2/2, 560: 2/2, 566: 2/2, 567: 2/2, 568: 2/2, 572: 2/2, 573: 2/2, 574: 2/2, 579: 2/2, 580: 2/2, 581: 2/2, 583: 2/2, 588: 2/2, 589: 2/2, 591: 2/2, 592: 2/2, 595: 2/2, 600: 2/2, 601: 2/2, 603: 4/4, 607: 4/4, 609: 4/4, 617: 2/2, 622: 2/2, 623: 4/4, 624: 2/2, 625: 2/2, 629: 2/2, 630: 2/2, 632: 2/2, 634: 2/2, 637: 2/2, 641: 2/2, 642: 2/2, 643: 2/2, 647: 6/6, 648: 2/2, 649: 4/4, 653: 2/2, 654: 2/2, 656: 2/2, 657: 4/4, 663: 2/2, 665: 2/2, 678: 2/2, 679: 2/2, 680: 2/2, 681: 2/2, 685: 2/2, 686: 2/2, 687: 2/2, 688: 2/2, 692: 2/2, 693: 2/2, 694: 2/2, 695: 2/2, 700: 2/2, 703: 2/2, 704: 2/2, 705: 2/2, 706: 2/2, 711: 2/2, 712: 2/2, 717: 2/2, 718: 2/2, 719: 2/2, 720: 2/2, 725: 2/2, 727: 2/2, 731: 4/4, 740: 2/2, 741: 2/2, 742: 2/2, 743: 2/2, 747: 2/2, 748: 6/6, 751: 2/2, 753: 2/2, 754: 2/2, 757: 12/12, 765: 2/2, 766: 6/6, 771: 2/2, 783: 2/2, 785: 2/2, 786: 6/6, 791: 2/2, 867: 1/2, 869: 2/2, 870: 6/6

Unexecuted functions:

| Lines | Function |
|---:|---|
| 76-99 | `tesseract::ceil_log2(unsigned int)` |
| 146-171 | `tesseract::LSTM::SetEnableTraining(tesseract::TrainingState)` |
| 175-189 | `tesseract::LSTM::InitWeights(float, tesseract::TRand*)` |
| 193-199 | `tesseract::LSTM::RemapOutputs(int, std::vector<int, std::allocator<int> > const&)` |
| 202-212 | `tesseract::LSTM::ConvertToInt()` |
| 215-227 | `tesseract::LSTM::DebugWeights()` |
| 230-249 | `tesseract::LSTM::Serialize(tesseract::TFile*) const` |
| 528-757 | `tesseract::LSTM::Backward(bool, tesseract::NetworkIO const&, tesseract::NetworkScratch*, tesseract::NetworkIO*)` |
| 761-777 | `tesseract::LSTM::Update(float, float, float, int)` |
| 782-794 | `tesseract::LSTM::CountAlternators(tesseract::Network const&, float*, float*) const` |

### `src/lstm/lstm.h`

Lines: 2/16 (12.5%).

Unexecuted branches (line: unhit/total): 60: 2/2, 61: 4/4, 62: 2/2, 63: 4/4, 64: 2/2, 65: 4/4, 66: 2/2, 67: 4/4, 69: 2/2, 70: 4/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 58-73 | `tesseract::LSTM::spec[abi:cxx11]() const` |

### `src/lstm/lstmrecognizer.cpp`

Lines: 149/357 (41.7%).

Unexecuted branches (line: unhit/total): 53: 1/2, 67: 1/2, 70: 1/2, 71: 1/2, 78: 1/2, 79: 2/4, 82: 2/4, 102: 3/6, 103: 2/2, 107: 1/2, 111: 1/2, 117: 4/4, 118: 2/2, 119: 2/2, 122: 6/6, 125: 2/2, 128: 2/2, 131: 2/2, 134: 2/2, 137: 2/2, 140: 2/2, 143: 2/2, 146: 2/2, 149: 8/8, 157: 1/2, 159: 1/2, 162: 2/4, 163: 1/2, 164: 4/6, 167: 1/2, 170: 1/2, 173: 1/2, 176: 1/2, 179: 1/2, 186: 3/6, 191: 1/2, 194: 1/2, 197: 1/2, 200: 4/6, 203: 3/6, 213: 1/2, 214: 2/4, 217: 2/4, 220: 2/4, 223: 2/4, 231: 1/2, 232: 2/4, 235: 1/2, 236: 1/2, 237: 1/2, 238: 2/2, 258: 1/2, 259: 3/4, 266: 1/2, 269: 2/2, 272: 2/2, 284: 1/2, 286: 1/2, 287: 2/4, 291: 5/8, 294: 1/2, 296: 1/2, 297: 1/2, 298: 2/2, 299: 2/2, 300: 2/2, 302: 2/2, 304: 2/2, 306: 2/2, 307: 2/2, 308: 2/2, 309: 2/2, 311: 2/2, 312: 2/2, 317: 2/2, 323: 2/4, 329: 1/4, 337: 1/2, 338: 1/2, 365: 1/4, 372: 1/2, 373: 1/4, 374: 1/2, 376: 1/2, 377: 1/2, 387: 1/2, 388: 1/2, 389: 1/2, 400: 1/2, 401: 1/2, 402: 1/2, 403: 1/2, 404: 2/2, 408: 1/2, 409: 6/8, 410: 6/6, 411: 2/2, 414: 1/2, 415: 2/2, 419: 1/2, 420: 1/2, 421: 2/4, 422: 1/2, 424: 1/2, 426: 1/2, 429: 2/4, 430: 1/2, 431: 1/2, 432: 1/2, 433: 2/4, 434: 1/2, 436: 1/2, 439: 1/2, 440: 2/2, 445: 1/2, 448: 2/2, 449: 2/2, 454: 1/2, 455: 1/2, 457: 2/2, 461: 2/2, 471: 2/2, 472: 2/2, 475: 4/4, 527: 2/2, 528: 2/2, 531: 2/2, 532: 2/2, 534: 2/2, 538: 2/2, 539: 2/2, 540: 2/2, 541: 4/4, 556: 2/2, 559: 2/2, 565: 2/2, 566: 4/4, 595: 2/2, 606: 2/2, 607: 6/6, 620: 2/2, 621: 2/2, 623: 2/2, 624: 2/2, 625: 2/2, 626: 2/2, 629: 2/2, 637: 2/2, 639: 2/2, 640: 2/2, 641: 2/2, 643: 2/2, 648: 6/6, 650: 6/6, 653: 2/2, 656: 6/6, 657: 2/2, 658: 4/4, 660: 2/2, 663: 2/2, 671: 2/2, 674: 2/2, 677: 2/2, 687: 2/2, 690: 2/2, 692: 2/2, 694: 2/2, 695: 2/2, 699: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 116-153 | `tesseract::LSTMRecognizer::Serialize(tesseract::TessdataManager const*, tesseract::TFile*) const` |
| 468-479 | `tesseract::LSTMRecognizer::DecodeLabels[abi:cxx11](std::vector<int, std::allocator<int> > const&)` |
| 525-546 | `tesseract::LSTMRecognizer::DebugActivationPath(tesseract::NetworkIO const&, std::vector<int, std::allocator<int> > const&, std::vector<int, std::allocator<int> > const&)` |
| 550-574 | `tesseract::LSTMRecognizer::DebugActivationRange(tesseract::NetworkIO const&, char const*, int, int, int)` |
| 593-600 | `tesseract::LSTMRecognizer::LabelsFromOutputs(tesseract::NetworkIO const&, std::vector<int, std::allocator<int> >*, std::vector<int, std::allocator<int> >*)` |
| 604-611 | `tesseract::LSTMRecognizer::LabelsViaReEncode(tesseract::NetworkIO const&, std::vector<int, std::allocator<int> >*, std::vector<int, std::allocator<int> >*)` |
| 616-630 | `tesseract::LSTMRecognizer::LabelsViaSimpleText(tesseract::NetworkIO const&, std::vector<int, std::allocator<int> >*, std::vector<int, std::allocator<int> >*)` |
| 634-682 | `tesseract::LSTMRecognizer::DecodeLabel(std::vector<int, std::allocator<int> > const&, unsigned int, unsigned int*, int*)` |
| 686-703 | `tesseract::LSTMRecognizer::DecodeSingleLabel(int)` |

### `src/lstm/lstmrecognizer.h`

Lines: 22/25 (88.0%).

Unexecuted branches (line: unhit/total): 77: 1/2, 81: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 191-193 | `tesseract::LSTMRecognizer::GetUnicharset() const` |

### `src/lstm/maxpool.cpp`

Lines: 29/33 (87.9%).

Unexecuted branches (line: unhit/total): 40: 1/2, 41: 2/4, 42: 1/2, 44: 1/2, 49: 1/2, 52: 1/2, 54: 1/2, 61: 5/10, 62: 1/2, 66: 1/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 71-76 | `tesseract::Maxpool::Backward(bool, tesseract::NetworkIO const&, tesseract::NetworkScratch*, tesseract::NetworkIO*)` |

### `src/lstm/maxpool.h`

Lines: 1/3 (33.3%).

Unexecuted branches (line: unhit/total): 36: 6/6

Unexecuted functions:

| Lines | Function |
|---:|---|
| 35-37 | `tesseract::Maxpool::spec[abi:cxx11]() const` |

### `src/lstm/network.cpp`

Lines: 68/155 (43.9%).

Unexecuted branches (line: unhit/total): 112: 2/2, 114: 2/2, 117: 2/2, 119: 2/2, 152: 4/4, 158: 4/4, 161: 2/2, 162: 4/4, 166: 4/4, 170: 4/4, 173: 4/4, 176: 4/4, 179: 4/4, 182: 4/4, 186: 4/4, 189: 2/2, 194: 2/4, 197: 1/2, 199: 2/4, 202: 2/8, 204: 1/2, 205: 2/2, 208: 1/2, 226: 1/2, 227: 2/4, 230: 1/2, 231: 2/4, 235: 2/4, 238: 2/4, 241: 2/4, 244: 2/4, 247: 2/4, 251: 3/6, 252: 2/2, 257: 5/12, 259: 4/6, 262: 6/6, 265: 4/6, 271: 4/6, 274: 4/6, 282: 6/6, 285: 6/6, 291: 4/6, 294: 4/6, 297: 2/2, 308: 4/6, 313: 1/2, 318: 2/4, 319: 2/2, 328: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 78-88 | `tesseract::Network::Network()` |
| 111-125 | `tesseract::Network::SetEnableTraining(tesseract::TrainingState)` |
| 129-131 | `tesseract::Network::SetNetworkFlags(unsigned int)` |
| 135-138 | `tesseract::Network::InitWeights(float, tesseract::TRand*)` |
| 150-153 | `tesseract::Network::SetupNeedsBackprop(bool)` |
| 156-190 | `tesseract::Network::Serialize(tesseract::TFile*) const` |
| 327-330 | `tesseract::Network::Random(float)` |

### `src/lstm/network.h`

Lines: 15/32 (46.9%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 109-109 | `tesseract::Network::~Network()` |
| 121-123 | `tesseract::Network::num_weights() const` |
| 131-134 | `tesseract::Network::InputShape() const` |
| 146-148 | `tesseract::Network::TestFlag(tesseract::NetworkFlags) const` |
| 154-156 | `tesseract::Network::IsPlumbingType() const` |
| 190-193 | `tesseract::Network::RemapOutputs(int, std::vector<int, std::allocator<int> > const&)` |
| 196-196 | `tesseract::Network::ConvertToInt()` |
| 220-220 | `tesseract::Network::CacheXScaleFactor(int)` |
| 235-238 | `tesseract::Network::Update(float, float, float, int)` |
| 242-244 | `tesseract::Network::CountAlternators(tesseract::Network const&, float*, float*) const` |

### `src/lstm/networkio.cpp`

Lines: 210/613 (34.3%).

Unexecuted branches (line: unhit/total): 38: 2/2, 62: 1/2, 63: 1/2, 64: 1/2, 69: 1/2, 70: 1/2, 71: 1/2, 78: 2/2, 87: 1/2, 90: 1/2, 92: 1/2, 93: 1/2, 99: 2/2, 100: 2/2, 101: 2/2, 103: 2/2, 105: 4/4, 107: 1/2, 108: 1/2, 111: 2/2, 113: 2/2, 114: 2/2, 116: 2/2, 119: 2/4, 128: 1/2, 129: 1/2, 130: 2/4, 131: 1/2, 133: 2/4, 140: 1/2, 144: 1/2, 151: 1/2, 154: 1/2, 156: 1/2, 157: 1/2, 164: 1/2, 165: 1/2, 178: 1/2, 179: 1/2, 182: 1/2, 183: 1/2, 186: 1/2, 188: 1/2, 189: 1/2, 194: 1/2, 195: 1/2, 198: 1/2, 201: 1/2, 202: 2/2, 204: 1/2, 217: 1/2, 218: 1/2, 219: 1/2, 220: 1/2, 221: 1/2, 225: 1/2, 227: 1/2, 230: 1/2, 233: 1/2, 235: 1/2, 237: 2/2, 239: 2/2, 243: 1/2, 247: 1/2, 248: 2/2, 259: 2/2, 260: 2/2, 261: 6/6, 262: 2/2, 263: 2/2, 264: 2/2, 267: 2/2, 271: 2/2, 272: 2/2, 273: 2/2, 275: 2/2, 278: 2/2, 279: 2/2, 292: 1/2, 293: 2/2, 304: 2/2, 306: 2/2, 311: 2/2, 312: 2/2, 318: 2/2, 319: 2/2, 320: 2/2, 325: 2/2, 329: 2/2, 333: 2/2, 341: 2/2, 345: 2/2, 346: 2/2, 351: 2/2, 357: 2/2, 361: 2/2, 369: 2/2, 373: 4/4, 380: 2/2, 381: 2/2, 382: 8/8, 383: 2/2, 396: 1/2, 407: 1/2, 408: 1/2, 418: 1/2, 419: 1/2, 421: 2/2, 436: 2/2, 441: 2/2, 442: 4/4, 446: 4/4, 458: 4/4, 461: 4/4, 466: 2/2, 467: 2/2, 468: 2/2, 469: 2/2, 470: 2/2, 475: 2/2, 476: 2/2, 482: 2/2, 486: 2/2, 491: 2/2, 495: 2/2, 504: 1/2, 509: 2/6, 514: 1/2, 527: 2/2, 529: 4/4, 542: 2/2, 551: 2/2, 555: 2/2, 564: 2/2, 565: 2/2, 570: 2/2, 571: 2/2, 595: 2/2, 597: 2/2, 599: 2/2, 601: 6/6, 602: 4/4, 613: 1/2, 615: 2/2, 629: 2/2, 631: 2/2, 636: 2/2, 644: 2/2, 645: 2/2, 647: 2/2, 652: 2/2, 666: 1/2, 681: 1/2, 707: 4/4, 708: 2/2, 709: 2/2, 712: 2/2, 713: 2/2, 715: 2/2, 716: 2/2, 718: 4/4, 726: 2/2, 728: 2/2, 730: 2/2, 731: 2/2, 737: 2/2, 738: 2/2, 743: 4/4, 754: 2/2, 757: 2/2, 759: 2/2, 765: 2/2, 770: 2/2, 776: 2/2, 785: 2/2, 789: 2/2, 790: 2/2, 792: 2/2, 799: 2/2, 806: 2/2, 810: 2/2, 816: 2/2, 818: 2/2, 829: 2/2, 835: 2/2, 836: 2/2, 842: 2/2, 843: 2/2, 849: 2/2, 850: 2/2, 851: 2/2, 853: 2/2, 855: 2/2, 856: 2/2, 858: 2/2, 861: 2/2, 872: 2/2, 873: 2/2, 874: 2/2, 876: 2/2, 879: 4/4, 883: 2/2, 884: 2/2, 886: 10/10, 887: 4/4, 892: 1/2, 893: 1/2, 894: 1/2, 900: 2/4, 902: 1/2, 903: 3/10, 904: 2/4, 905: 2/4, 910: 1/2, 911: 1/2, 912: 1/2, 913: 1/2, 914: 1/2, 915: 1/2, 923: 1/2, 924: 3/10, 925: 3/10, 926: 7/10, 933: 2/2, 935: 2/2, 937: 2/2, 938: 2/2, 939: 2/2, 942: 2/2, 946: 2/2, 949: 2/2, 961: 2/2, 962: 2/2, 963: 2/2, 967: 2/2, 977: 2/2, 984: 2/2, 987: 2/2, 997: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 35-43 | `tesseract::NetworkIO::Resize2d(bool, int, int)` |
| 75-81 | `tesseract::NetworkIO::Zero()` |
| 257-281 | `tesseract::NetworkIO::Copy1DGreyImage(int, tesseract::Image, float, float, tesseract::TRand*)` |
| 300-375 | `tesseract::NetworkIO::ToPix() const` |
| 378-392 | `tesseract::NetworkIO::Print(int) const` |
| 434-453 | `tesseract::NetworkIO::BestChoiceOverRange(int, int, int, int, float*, float*) const` |
| 456-498 | `tesseract::NetworkIO::ScoresOverRange(int, int, int, int, float*, float*) const` |
| 522-535 | `tesseract::NetworkIO::PositionOfBestMatch(std::vector<int, std::allocator<int> > const&, int, int) const` |
| 539-546 | `tesseract::NetworkIO::ScoreOfLabels(std::vector<int, std::allocator<int> > const&, int) const` |
| 550-559 | `tesseract::NetworkIO::SetActivations(int, int, float)` |
| 563-578 | `tesseract::NetworkIO::EnsureBestLabel(int, int)` |
| 593-609 | `tesseract::NetworkIO::AnySuspiciousTruth(float) const` |
| 627-640 | `tesseract::NetworkIO::AddTimeStep(int, float*) const` |
| 643-656 | `tesseract::NetworkIO::AddTimeStepPart(int, int, int, float*) const` |
| 706-719 | `tesseract::NetworkIO::MaxpoolBackward(tesseract::NetworkIO const&, tesseract::GENERIC_2D_ARRAY<int> const&)` |
| 722-748 | `tesseract::NetworkIO::MinOfMaxes() const` |
| 752-781 | `tesseract::NetworkIO::CombineOutputs(tesseract::NetworkIO const&, tesseract::NetworkIO const&)` |
| 784-825 | `tesseract::NetworkIO::ComputeCombinerDeltas(tesseract::NetworkIO const&, tesseract::NetworkIO const&)` |
| 828-831 | `tesseract::NetworkIO::CopyAll(tesseract::NetworkIO const&)` |
| 834-838 | `tesseract::NetworkIO::AddAllToFloat(tesseract::NetworkIO const&)` |
| 841-845 | `tesseract::NetworkIO::SubtractAllFromFloat(tesseract::NetworkIO const&)` |
| 848-868 | `tesseract::NetworkIO::CopyWithNormalization(tesseract::NetworkIO const&, tesseract::NetworkIO const&)` |
| 871-888 | `tesseract::NetworkIO::CopyWithYReversal(tesseract::NetworkIO const&)` |
| 932-954 | `tesseract::NetworkIO::CopyPacking(tesseract::NetworkIO const&, int)` |
| 958-971 | `tesseract::NetworkIO::CopyUnpacking(tesseract::NetworkIO const&, int, int)` |
| 974-980 | `tesseract::NetworkIO::Transpose(tesseract::TransposedArray*) const` |
| 983-990 | `tesseract::NetworkIO::ClipVector(int, float)` |

### `src/lstm/networkio.h`

Lines: 26/143 (18.2%).

Unexecuted branches (line: unhit/total): 111: 2/2, 115: 1/2, 119: 1/2, 148: 2/2, 262: 4/4, 262: 4/4, 262: 4/4, 262: 4/4, 262: 4/4, 263: 4/4, 263: 4/4, 263: 4/4, 263: 4/4, 263: 4/4, 265: 2/2, 265: 2/2, 265: 2/2, 265: 2/2, 265: 2/2, 266: 2/2, 266: 2/2, 266: 2/2, 266: 2/2, 266: 2/2, 267: 2/2, 267: 2/2, 267: 2/2, 267: 2/2, 267: 2/2, 268: 2/2, 268: 2/2, 268: 2/2, 268: 2/2, 268: 2/2, 272: 2/2, 272: 2/2, 272: 2/2, 272: 2/2, 272: 2/2, 273: 2/2, 273: 2/2, 273: 2/2, 273: 2/2, 273: 2/2, 274: 2/2, 274: 2/2, 274: 2/2, 274: 2/2, 274: 2/2, 285: 4/4, 285: 4/4, 286: 4/4, 286: 4/4, 288: 2/2, 288: 2/2, 289: 2/2, 289: 2/2, 291: 2/2, 291: 2/2, 300: 4/4, 301: 4/4, 303: 2/2, 304: 2/2, 306: 2/2, 307: 2/2, 315: 4/4, 316: 4/4, 319: 2/2, 320: 2/2, 322: 2/2, 323: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 110-113 | `tesseract::NetworkIO::f(int)` |
| 147-153 | `tesseract::NetworkIO::ZeroTimeStep(int)` |
| 234-236 | `tesseract::NetworkIO::ScaleFloatBy(float)` |
| 260-278 | `void tesseract::NetworkIO::FuncMultiply<tesseract::ClipFPrime>(tesseract::NetworkIO const&, int, float*)` |
| 260-278 | `void tesseract::NetworkIO::FuncMultiply<tesseract::ClipGPrime>(tesseract::NetworkIO const&, int, float*)` |
| 260-278 | `void tesseract::NetworkIO::FuncMultiply<tesseract::FPrime>(tesseract::NetworkIO const&, int, float*)` |
| 260-278 | `void tesseract::NetworkIO::FuncMultiply<tesseract::GPrime>(tesseract::NetworkIO const&, int, float*)` |
| 260-278 | `void tesseract::NetworkIO::FuncMultiply<tesseract::ReluPrime>(tesseract::NetworkIO const&, int, float*)` |
| 283-294 | `void tesseract::NetworkIO::FuncMultiply3<tesseract::FPrime>(int, tesseract::NetworkIO const&, int, float const*, float*) const` |
| 283-294 | `void tesseract::NetworkIO::FuncMultiply3<tesseract::GPrime>(int, tesseract::NetworkIO const&, int, float const*, float*) const` |
| 299-309 | `void tesseract::NetworkIO::FuncMultiply3Add<tesseract::HPrime>(tesseract::NetworkIO const&, int, float const*, float*) const` |
| 314-325 | `void tesseract::NetworkIO::Func2Multiply3<tesseract::HFunc, tesseract::FPrime>(tesseract::NetworkIO const&, int, float const*, float*) const` |

### `src/lstm/networkscratch.h`

Lines: 83/146 (56.8%).

Unexecuted branches (line: unhit/total): 55: 3/4, 57: 1/2, 65: 1/2, 66: 1/2, 76: 2/2, 77: 4/4, 80: 2/2, 86: 2/2, 87: 4/4, 90: 2/2, 97: 2/2, 145: 3/4, 186: 2/2, 192: 4/4, 197: 2/2, 225: 1/2, 226: 1/2, 226: 1/2, 226: 2/2, 233: 1/2, 233: 1/2, 233: 2/2, 234: 2/2, 235: 4/6, 235: 5/8, 235: 8/8, 236: 1/2, 236: 1/2, 236: 2/2, 237: 1/2, 237: 1/2, 237: 2/2, 239: 1/2, 239: 1/2, 239: 2/2, 249: 1/2, 249: 1/2, 249: 2/2, 250: 1/2, 250: 1/2, 250: 2/2, 251: 3/6, 251: 3/6, 251: 6/6, 252: 1/2, 252: 1/2, 252: 2/2, 254: 1/8, 254: 1/8, 254: 8/8

Unexecuted functions:

| Lines | Function |
|---:|---|
| 75-83 | `tesseract::NetworkScratch::IO::Resize(tesseract::NetworkIO const&, int, tesseract::NetworkScratch*)` |
| 85-93 | `tesseract::NetworkScratch::IO::Resize2d(bool, int, int, tesseract::NetworkScratch*)` |
| 96-103 | `tesseract::NetworkScratch::IO::ResizeFloat(tesseract::NetworkIO const&, int, tesseract::NetworkScratch*)` |
| 110-112 | `tesseract::NetworkScratch::IO::operator->()` |
| 164-166 | `tesseract::NetworkScratch::FloatVec::get()` |
| 184-184 | `tesseract::NetworkScratch::GradientStore::GradientStore()` |
| 185-189 | `tesseract::NetworkScratch::GradientStore::~GradientStore()` |
| 191-198 | `tesseract::NetworkScratch::GradientStore::Init(int, int, tesseract::NetworkScratch*)` |
| 201-203 | `tesseract::NetworkScratch::GradientStore::get() const` |
| 204-206 | `tesseract::NetworkScratch::GradientStore::operator*() const` |
| 232-241 | `tesseract::NetworkScratch::Stack<tesseract::TransposedArray>::Borrow()` |
| 248-257 | `tesseract::NetworkScratch::Stack<tesseract::TransposedArray>::Return(tesseract::TransposedArray*)` |

### `src/lstm/parallel.cpp`

Lines: 0/81 (0.0%).

Unexecuted branches (line: unhit/total): 34: 2/2, 43: 2/2, 44: 2/2, 58: 4/4, 63: 2/2, 65: 2/2, 66: 2/2, 67: 2/2, 72: 2/2, 73: 2/2, 77: 2/2, 78: 2/2, 79: 2/2, 83: 2/2, 87: 6/6, 89: 2/2, 94: 2/2, 95: 2/2, 97: 2/2, 98: 2/2, 100: 8/8, 102: 2/2, 118: 4/4, 125: 2/2, 127: 2/2, 128: 2/2, 131: 2/2, 133: 2/2, 134: 2/2, 135: 2/2, 141: 2/2, 142: 4/4, 144: 2/2, 145: 2/2, 146: 2/2, 151: 2/2, 156: 2/2, 158: 2/2, 160: 4/4, 161: 2/2, 162: 4/4, 163: 2/2, 164: 6/6, 168: 2/2, 172: 2/2, 173: 2/2, 176: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 34-36 | `tesseract::Parallel::Parallel(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const&, tesseract::NetworkType)` |
| 40-48 | `tesseract::Parallel::OutputShape(tesseract::StaticShape const&) const` |
| 52-110 | `tesseract::Parallel::Forward(bool, tesseract::NetworkIO const&, tesseract::TransposedArray const*, tesseract::NetworkScratch*, tesseract::NetworkIO*)` |
| 114-180 | `tesseract::Parallel::Backward(bool, tesseract::NetworkIO const&, tesseract::NetworkScratch*, tesseract::NetworkIO*)` |

### `src/lstm/parallel.h`

Lines: 0/15 (0.0%).

Unexecuted branches (line: unhit/total): 38: 2/2, 41: 4/4, 42: 2/2, 45: 2/2, 46: 4/4, 48: 4/4, 51: 2/2, 52: 12/12, 54: 2/2, 55: 4/4, 58: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 36-61 | `tesseract::Parallel::spec[abi:cxx11]() const` |

### `src/lstm/plumbing.cpp`

Lines: 32/146 (21.9%).

Unexecuted branches (line: unhit/total): 34: 2/2, 35: 2/2, 43: 2/2, 44: 2/2, 55: 2/2, 56: 2/2, 65: 2/2, 66: 2/2, 73: 2/2, 74: 2/2, 83: 1/2, 92: 1/2, 94: 1/2, 98: 2/2, 107: 2/2, 110: 2/2, 111: 4/4, 135: 2/2, 136: 2/2, 142: 2/2, 143: 2/2, 149: 2/2, 151: 2/2, 152: 2/2, 154: 6/6, 155: 4/4, 157: 2/2, 159: 2/2, 168: 6/6, 171: 4/4, 173: 4/4, 174: 2/2, 183: 6/6, 186: 4/4, 188: 4/4, 189: 2/2, 191: 2/2, 199: 4/4, 204: 4/4, 207: 2/2, 208: 4/4, 212: 8/8, 220: 1/2, 221: 2/2, 226: 2/4, 230: 1/2, 236: 3/8, 240: 1/2, 241: 1/2, 245: 1/4, 246: 2/4, 247: 3/4, 249: 2/2, 250: 2/2, 253: 1/2, 255: 4/8, 264: 2/2, 265: 2/2, 266: 2/2, 272: 2/2, 282: 2/2, 284: 2/2, 285: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 32-37 | `tesseract::Plumbing::SetEnableTraining(tesseract::TrainingState)` |
| 41-46 | `tesseract::Plumbing::SetNetworkFlags(unsigned int)` |
| 53-59 | `tesseract::Plumbing::InitWeights(float, tesseract::TRand*)` |
| 63-69 | `tesseract::Plumbing::RemapOutputs(int, std::vector<int, std::allocator<int> > const&)` |
| 72-76 | `tesseract::Plumbing::ConvertToInt()` |
| 106-120 | `tesseract::Plumbing::SetupNeedsBackprop(bool)` |
| 134-138 | `tesseract::Plumbing::CacheXScaleFactor(int)` |
| 141-145 | `tesseract::Plumbing::DebugWeights()` |
| 148-162 | `tesseract::Plumbing::EnumerateLayers(std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > const*, std::vector<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> >, std::allocator<std::__cxx11::basic_string<char, std::char_traits<char>, std::allocator<char> > > >&) const` |
| 165-177 | `tesseract::Plumbing::GetLayer(char const*) const` |
| 180-195 | `tesseract::Plumbing::LayerLearningRatePtr(char const*)` |
| 198-216 | `tesseract::Plumbing::Serialize(tesseract::TFile*) const` |
| 263-276 | `tesseract::Plumbing::Update(float, float, float, int)` |
| 281-288 | `tesseract::Plumbing::CountAlternators(tesseract::Network const&, float*, float*) const` |

### `src/lstm/plumbing.h`

Lines: 8/12 (66.7%).

Unexecuted branches (line: unhit/total): 34: 1/2, 43: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 32-36 | `tesseract::Plumbing::~Plumbing()` |
| 42-44 | `tesseract::Plumbing::spec[abi:cxx11]() const` |
| 48-50 | `tesseract::Plumbing::IsPlumbingType() const` |

### `src/lstm/recodebeam.cpp`

Lines: 420/821 (51.2%).

Unexecuted branches (line: unhit/total): 41: 2/2, 44: 2/2, 45: 2/2, 48: 4/4, 49: 2/2, 50: 4/4, 69: 4/8, 76: 1/2, 78: 1/2, 79: 2/2, 89: 1/2, 96: 1/2, 107: 2/2, 116: 2/2, 117: 2/2, 120: 2/2, 125: 2/2, 126: 4/4, 127: 2/2, 145: 2/2, 146: 2/2, 148: 2/2, 150: 2/2, 151: 2/2, 153: 2/2, 158: 6/6, 161: 2/2, 164: 2/2, 166: 2/2, 171: 2/2, 175: 2/2, 177: 2/2, 179: 2/2, 181: 2/2, 189: 2/2, 190: 2/2, 191: 2/2, 201: 1/2, 204: 1/2, 216: 2/2, 220: 2/2, 222: 2/2, 223: 2/2, 224: 2/2, 226: 8/8, 229: 2/2, 239: 2/2, 240: 2/2, 241: 2/2, 242: 2/2, 243: 2/2, 253: 1/2, 261: 1/2, 262: 1/2, 263: 2/2, 264: 2/2, 266: 2/2, 267: 2/2, 273: 1/2, 276: 1/2, 277: 2/2, 295: 1/4, 296: 2/4, 297: 2/4, 306: 1/4, 309: 1/2, 313: 1/2, 314: 1/2, 317: 4/6, 320: 1/2, 321: 1/2, 324: 1/2, 325: 1/2, 344: 2/2, 346: 2/2, 348: 2/2, 351: 2/2, 352: 2/2, 353: 2/2, 356: 8/8, 357: 2/2, 358: 2/2, 366: 2/2, 367: 2/2, 370: 2/2, 371: 2/2, 374: 2/2, 377: 2/2, 378: 2/2, 380: 2/2, 390: 2/2, 392: 2/2, 393: 2/2, 395: 2/2, 405: 2/2, 407: 2/2, 409: 2/2, 412: 2/2, 415: 2/2, 419: 2/2, 425: 2/2, 427: 2/2, 434: 2/2, 438: 2/2, 442: 4/4, 443: 2/2, 444: 2/2, 451: 2/2, 452: 2/2, 456: 2/2, 457: 2/2, 458: 2/2, 459: 2/2, 462: 2/2, 464: 2/2, 465: 2/2, 479: 2/2, 480: 2/2, 481: 2/2, 484: 2/2, 485: 2/2, 486: 2/2, 489: 2/2, 492: 2/2, 494: 2/2, 496: 2/2, 501: 2/2, 503: 2/2, 504: 2/2, 508: 2/2, 510: 2/2, 512: 2/2, 514: 2/2, 518: 2/2, 519: 2/2, 526: 2/2, 527: 2/2, 528: 2/2, 531: 2/2, 535: 2/2, 546: 2/2, 549: 2/2, 551: 2/2, 552: 4/4, 556: 4/4, 557: 2/2, 562: 2/2, 563: 2/2, 565: 2/2, 568: 2/2, 569: 2/2, 600: 1/2, 614: 1/2, 615: 1/2, 626: 1/2, 627: 1/2, 628: 1/2, 636: 1/2, 637: 1/2, 638: 1/2, 640: 1/2, 652: 1/2, 654: 1/2, 663: 2/4, 667: 4/6, 669: 4/6, 674: 4/6, 683: 1/2, 689: 1/2, 690: 1/2, 692: 1/2, 698: 1/2, 717: 2/2, 721: 2/2, 722: 6/6, 723: 4/4, 724: 2/2, 725: 2/2, 726: 2/2, 727: 2/2, 731: 2/2, 733: 2/2, 734: 2/2, 738: 2/2, 756: 4/6, 765: 1/2, 772: 1/2, 774: 2/2, 776: 2/2, 777: 2/2, 778: 2/2, 781: 2/2, 783: 2/2, 784: 2/2, 785: 2/2, 793: 1/4, 827: 2/2, 828: 6/6, 832: 2/2, 836: 2/2, 843: 2/2, 845: 2/2, 847: 2/2, 848: 2/2, 849: 2/2, 852: 2/2, 854: 2/2, 855: 2/2, 856: 2/2, 864: 4/4, 866: 2/2, 870: 2/2, 876: 2/2, 877: 2/2, 884: 2/2, 885: 2/2, 903: 1/2, 904: 1/2, 909: 3/4, 910: 4/4, 912: 2/2, 916: 2/2, 926: 1/4, 930: 1/2, 931: 1/2, 935: 1/4, 938: 1/2, 940: 1/2, 948: 2/6, 949: 2/2, 953: 2/2, 954: 2/2, 959: 1/2, 960: 1/2, 965: 1/6, 968: 1/2, 973: 1/2, 975: 1/4, 978: 1/6, 979: 1/4, 982: 1/2, 984: 1/4, 988: 1/4, 992: 1/2, 993: 1/2, 998: 1/2, 999: 1/2, 1000: 2/2, 1001: 2/2, 1004: 6/6, 1007: 2/2, 1008: 2/2, 1011: 4/4, 1013: 4/4, 1014: 2/2, 1015: 4/4, 1016: 4/4, 1019: 2/2, 1020: 2/2, 1043: 1/6, 1045: 1/2, 1060: 1/2, 1080: 1/2, 1106: 1/2, 1108: 1/2, 1114: 1/2, 1115: 5/8, 1116: 4/4, 1120: 1/2, 1125: 1/2, 1127: 1/2, 1132: 2/2, 1135: 1/2, 1139: 1/2, 1141: 1/4, 1145: 2/2, 1147: 2/2, 1152: 1/2, 1154: 1/2, 1171: 1/2, 1172: 1/2, 1175: 1/2, 1191: 1/2, 1198: 1/2, 1219: 1/2, 1222: 1/4, 1225: 2/4, 1226: 1/2, 1227: 3/4, 1229: 1/2, 1241: 2/4, 1244: 2/4, 1245: 1/2, 1246: 3/4, 1248: 1/2, 1271: 1/2, 1333: 1/2, 1340: 1/2, 1363: 4/4, 1375: 2/2, 1389: 2/2, 1391: 2/2, 1392: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 39-56 | `tesseract::RecodeNode::Print(int, tesseract::UNICHARSET const&, int) const` |
| 101-111 | `tesseract::RecodeBeamSearch::Decode(tesseract::GENERIC_2D_ARRAY<float> const&, double, double, double, tesseract::UNICHARSET const*)` |
| 113-135 | `tesseract::RecodeBeamSearch::DecodeSecondaryBeams(tesseract::NetworkIO const&, double, double, double, tesseract::UNICHARSET const*)` |
| 137-172 | `tesseract::RecodeBeamSearch::SaveMostCertainChoices(float const*, int, tesseract::UNICHARSET const*)` |
| 174-183 | `tesseract::RecodeBeamSearch::segmentTimestepsByCharacters()` |
| 185-195 | `tesseract::RecodeBeamSearch::combineSegmentedTimesteps(std::vector<std::vector<std::vector<std::pair<char const*, float>, std::allocator<std::pair<char const*, float> > >, std::allocator<std::vector<std::pair<char const*, float>, std::allocator<std::pair<char const*, float> > > > >, std::allocator<std::vector<std::vector<std::pair<char const*, float>, std::allocator<std::pair<char const*, float> > >, std::allocator<std::vector<std::pair<char const*, float>, std::allocator<std::pair<char const*, float> > > > > > >*)` |
| 211-230 | `tesseract::RecodeBeamSearch::ExtractBestPathAsLabels(std::vector<int, std::allocator<int> >*, std::vector<int, std::allocator<int> >*) const` |
| 234-246 | `tesseract::RecodeBeamSearch::ExtractBestPathAsUnicharIds(bool, tesseract::UNICHARSET const*, std::vector<int, std::allocator<int> >*, std::vector<float, std::allocator<float> >*, std::vector<float, std::allocator<float> >*, std::vector<int, std::allocator<int> >*) const` |
| 334-336 | `tesseract::greater_than::operator()(tesseract::RecodeNode const*&, tesseract::RecodeNode const*&) const` |
| 339-416 | `tesseract::RecodeBeamSearch::PrintBeam2(bool, tesseract::UNICHARSET const*, bool) const` |
| 418-522 | `tesseract::RecodeBeamSearch::extractSymbolChoices(tesseract::UNICHARSET const*)` |
| 525-541 | `tesseract::RecodeBeamSearch::DebugBeams(tesseract::UNICHARSET const&) const` |
| 544-571 | `tesseract::RecodeBeamSearch::DebugBeamPos(tesseract::UNICHARSET const&, tesseract::GenericHeap<tesseract::KDPairInc<double, tesseract::RecodeNode> > const&) const` |
| 713-746 | `tesseract::RecodeBeamSearch::ComputeSecTopN(std::unordered_set<int, std::hash<int>, std::equal_to<int>, std::allocator<int> >*, float const*, int, int)` |
| 824-893 | `tesseract::RecodeBeamSearch::DecodeSecondaryStep(float const*, int, double, double, double, tesseract::UNICHARSET const*, bool)` |
| 1358-1369 | `tesseract::RecodeBeamSearch::ExtractPath(tesseract::RecodeNode const*, std::vector<tesseract::RecodeNode const*, std::allocator<tesseract::RecodeNode const*> >*, int) const` |
| 1372-1380 | `tesseract::RecodeBeamSearch::DebugPath(tesseract::UNICHARSET const*, std::vector<tesseract::RecodeNode const*, std::allocator<tesseract::RecodeNode const*> > const&) const` |
| 1383-1398 | `tesseract::RecodeBeamSearch::DebugUnicharPath(tesseract::UNICHARSET const*, std::vector<tesseract::RecodeNode const*, std::allocator<tesseract::RecodeNode const*> > const&, std::vector<int, std::allocator<int> > const&, std::vector<float, std::allocator<float> > const&, std::vector<float, std::allocator<float> > const&, std::vector<int, std::allocator<int> > const&) const` |

### `src/lstm/recodebeam.h`

Lines: 65/65 (100.0%).

Unexecuted branches (line: unhit/total): 128: 1/2, 131: 1/2

Unexecuted functions:

None.

### `src/lstm/reconfig.cpp`

Lines: 22/60 (36.7%).

Unexecuted branches (line: unhit/total): 38: 1/2, 56: 6/6, 61: 1/2, 64: 1/2, 67: 3/6, 76: 1/2, 90: 2/2, 91: 2/2, 92: 2/2, 97: 2/2, 99: 2/2, 100: 2/2, 102: 10/10, 103: 2/2, 107: 4/4, 114: 2/2, 117: 2/2, 118: 2/2, 123: 2/2, 125: 2/2, 126: 2/2, 128: 10/10, 129: 2/2, 134: 4/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 55-57 | `tesseract::Reconfig::Serialize(tesseract::TFile*) const` |
| 87-108 | `tesseract::Reconfig::Forward(bool, tesseract::NetworkIO const&, tesseract::TransposedArray const*, tesseract::NetworkScratch*, tesseract::NetworkIO*)` |
| 112-136 | `tesseract::Reconfig::Backward(bool, tesseract::NetworkIO const&, tesseract::NetworkScratch*, tesseract::NetworkIO*)` |

### `src/lstm/reconfig.h`

Lines: 1/6 (16.7%).

Unexecuted branches (line: unhit/total): 42: 6/6

Unexecuted functions:

| Lines | Function |
|---:|---|
| 35-35 | `tesseract::Reconfig::~Reconfig()` |
| 41-43 | `tesseract::Reconfig::spec[abi:cxx11]() const` |
| 69-71 | `tesseract::Reconfig::DebugWeights()` |

### `src/lstm/reversed.cpp`

Lines: 25/39 (64.1%).

Unexecuted branches (line: unhit/total): 37: 1/2, 55: 1/2, 56: 1/2, 57: 1/2, 58: 1/2, 59: 1/2, 67: 2/2, 68: 2/2, 69: 2/2, 70: 4/4, 71: 2/2, 81: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 45-48 | `tesseract::Reversed::SetNetwork(tesseract::Network*)` |
| 64-75 | `tesseract::Reversed::Backward(bool, tesseract::NetworkIO const&, tesseract::NetworkScratch*, tesseract::NetworkIO*)` |

### `src/lstm/reversed.h`

Lines: 1/18 (5.6%).

Unexecuted branches (line: unhit/total): 38: 6/6, 45: 2/2, 46: 4/4, 52: 2/2, 57: 2/2, 58: 2/2, 62: 2/2, 65: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 37-67 | `tesseract::Reversed::spec[abi:cxx11]() const` |

### `src/lstm/series.cpp`

Lines: 30/104 (28.8%).

Unexecuted branches (line: unhit/total): 50: 2/2, 51: 2/2, 52: 4/4, 64: 2/2, 65: 2/2, 66: 4/4, 79: 2/2, 80: 2/2, 94: 1/2, 110: 3/4, 112: 1/2, 113: 1/2, 116: 1/2, 117: 1/2, 118: 1/4, 122: 1/2, 123: 1/2, 125: 2/4, 131: 2/2, 135: 4/4, 137: 2/2, 138: 2/2, 141: 4/4, 142: 4/4, 145: 2/2, 146: 4/4, 147: 6/6, 150: 2/2, 153: 4/4, 154: 6/6, 167: 2/2, 172: 6/6, 173: 6/6, 174: 2/2, 175: 6/6, 183: 2/2, 189: 2/2, 195: 2/2, 197: 2/2, 198: 2/2, 201: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 47-57 | `tesseract::Series::InitWeights(float, tesseract::TRand*)` |
| 61-72 | `tesseract::Series::RemapOutputs(int, std::vector<int, std::allocator<int> > const&)` |
| 77-83 | `tesseract::Series::SetupNeedsBackprop(bool)` |
| 129-159 | `tesseract::Series::Backward(bool, tesseract::NetworkIO const&, tesseract::NetworkScratch*, tesseract::NetworkIO*)` |
| 164-190 | `tesseract::Series::SplitAt(unsigned int, tesseract::Series**, tesseract::Series**)` |
| 194-202 | `tesseract::Series::AppendSeries(tesseract::Network*)` |

### `src/lstm/series.h`

Lines: 1/8 (12.5%).

Unexecuted branches (line: unhit/total): 38: 2/2, 39: 2/2, 40: 4/4, 42: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 37-44 | `tesseract::Series::spec[abi:cxx11]() const` |

### `src/lstm/static_shape.h`

Lines: 35/39 (89.7%).

Unexecuted branches (line: unhit/total): 85: 3/6, 86: 7/14, 93: 10/10, 94: 10/10

Unexecuted functions:

| Lines | Function |
|---:|---|
| 91-95 | `tesseract::StaticShape::Serialize(tesseract::TFile*) const` |

### `src/lstm/stridemap.cpp`

Lines: 79/98 (80.6%).

Unexecuted branches (line: unhit/total): 54: 3/6, 59: 3/6, 93: 2/2, 94: 2/2, 96: 2/2, 116: 2/2, 137: 1/2, 138: 1/2, 139: 1/2, 142: 1/2, 167: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 92-110 | `tesseract::StrideMap::Index::Decrement()` |
| 114-120 | `tesseract::StrideMap::Index::InitToLastOfBatch(int)` |

### `src/lstm/stridemap.h`

Lines: 25/28 (89.3%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 68-70 | `tesseract::StrideMap::Index::InitToLast()` |

### `src/lstm/weightmatrix.cpp`

Lines: 75/285 (26.3%).

Unexecuted branches (line: unhit/total): 70: 1/2, 84: 2/2, 87: 2/2, 96: 2/4, 99: 1/2, 108: 2/2, 109: 2/2, 127: 1/2, 131: 1/2, 143: 2/2, 159: 2/2, 160: 2/2, 161: 2/2, 162: 2/2, 178: 2/2, 182: 2/2, 183: 2/2, 184: 2/2, 185: 2/2, 189: 2/2, 192: 2/2, 193: 2/2, 194: 2/2, 196: 4/4, 197: 2/2, 214: 2/2, 218: 2/2, 220: 2/2, 225: 2/2, 226: 2/2, 229: 2/2, 233: 2/2, 235: 2/2, 237: 2/2, 238: 2/2, 245: 2/2, 246: 2/2, 247: 2/2, 248: 2/2, 250: 2/2, 251: 2/2, 268: 4/4, 269: 4/4, 272: 2/2, 273: 4/4, 277: 4/4, 280: 2/2, 285: 4/4, 290: 4/4, 293: 2/2, 294: 4/4, 297: 8/8, 310: 2/4, 315: 1/2, 316: 2/2, 319: 2/4, 325: 1/2, 333: 1/2, 337: 2/4, 341: 1/2, 347: 1/2, 356: 1/2, 360: 1/2, 364: 4/8, 367: 1/2, 378: 1/2, 380: 1/2, 381: 1/2, 384: 2/4, 387: 1/2, 388: 2/2, 389: 4/4, 392: 2/2, 393: 4/4, 488: 1/4, 508: 1/2, 523: 2/2, 555: 4/4, 559: 2/2, 561: 6/6, 563: 2/2, 565: 2/2, 567: 2/2, 570: 2/2, 580: 8/8, 584: 6/6, 586: 2/2, 589: 2/2, 593: 2/2, 596: 2/2, 619: 2/2, 622: 2/2, 624: 2/2, 638: 2/2, 646: 2/2, 647: 2/2, 648: 2/2, 649: 2/2, 650: 4/4, 654: 2/2, 655: 2/2, 656: 4/4, 660: 2/2, 661: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 80-91 | `tesseract::FloatToDouble(tesseract::GENERIC_2D_ARRAY<float> const&, tesseract::GENERIC_2D_ARRAY<double>&)` |
| 105-113 | `tesseract::Serialize(tesseract::TFile*, tesseract::GENERIC_2D_ARRAY<float> const&)` |
| 139-146 | `tesseract::TransposedArray::Transpose(tesseract::GENERIC_2D_ARRAY<float> const&)` |
| 151-151 | `tesseract::TransposedArray::~TransposedArray()` |
| 155-170 | `tesseract::WeightMatrix::InitWeightsFloat(int, int, bool, float, tesseract::TRand*)` |
| 177-200 | `tesseract::WeightMatrix::RemapOutputs(std::vector<int, std::allocator<int> > const&)` |
| 209-240 | `tesseract::WeightMatrix::ConvertToInt()` |
| 244-253 | `tesseract::WeightMatrix::InitBackward()` |
| 265-303 | `tesseract::WeightMatrix::Serialize(bool, tesseract::TFile*) const` |
| 404-470 | `tesseract::WeightMatrix::DeSerializeOld(bool, tesseract::TFile*)` |
| 518-526 | `tesseract::WeightMatrix::MultiplyAccumulate(float const*, float*)` |
| 532-535 | `tesseract::WeightMatrix::VectorDotMatrix(float const*, float*) const` |
| 542-573 | `tesseract::WeightMatrix::SumOuterTransposed(tesseract::TransposedArray const&, tesseract::TransposedArray const&, bool)` |
| 578-601 | `tesseract::WeightMatrix::Update(float, float, float, int)` |
| 604-608 | `tesseract::WeightMatrix::AddDeltas(tesseract::WeightMatrix const&)` |
| 613-631 | `tesseract::WeightMatrix::CountAlternators(tesseract::WeightMatrix const&, float*, float*) const` |
| 636-643 | `tesseract::HistogramWeight(float, tesseract::STATS*)` |
| 645-662 | `tesseract::WeightMatrix::Debug2D(char const*)` |

### `src/lstm/weightmatrix.h`

Lines: 13/18 (72.2%).

Unexecuted branches (line: unhit/total): 42: 2/2, 72: 1/2, 97: 1/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 40-45 | `tesseract::TransposedArray::WriteStrided(int, float const*)` |

### `src/textord/alignedblob.cpp`

Lines: 214/246 (87.0%).

Unexecuted branches (line: unhit/total): 111: 1/2, 155: 1/2, 158: 4/4, 159: 4/4, 215: 1/2, 217: 1/4, 218: 1/2, 240: 1/2, 241: 1/2, 242: 1/2, 243: 1/2, 244: 1/2, 248: 1/2, 257: 1/2, 259: 2/6, 263: 2/6, 278: 1/2, 279: 2/2, 283: 2/6, 290: 1/2, 291: 2/2, 296: 1/2, 299: 1/2, 300: 2/2, 301: 2/2, 304: 1/2, 305: 2/2, 307: 1/2, 312: 2/2, 324: 1/2, 327: 1/2, 328: 1/2, 329: 2/2, 330: 2/2, 338: 1/6, 340: 1/2, 342: 1/2, 350: 1/2, 358: 1/2, 359: 2/2, 360: 2/2, 382: 2/4, 383: 2/2, 412: 1/2, 413: 2/4, 414: 2/2, 415: 2/2, 416: 2/2, 418: 1/2, 426: 1/4, 434: 2/4, 435: 2/2, 448: 1/8, 452: 1/2, 459: 3/6, 465: 2/4, 466: 2/2, 471: 1/6, 477: 2/4, 478: 2/2, 484: 1/6, 490: 2/4, 491: 2/2, 495: 2/6, 496: 1/4, 502: 2/4, 503: 2/2, 526: 2/4, 527: 2/2, 534: 2/4, 535: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 226-226 | `tesseract::AlignedBlob::~AlignedBlob()` |

### `src/textord/baselinedetect.cpp`

Lines: 384/445 (86.3%).

Unexecuted branches (line: unhit/total): 72: 1/2, 119: 2/4, 148: 1/2, 150: 1/2, 151: 1/2, 153: 2/6, 156: 1/2, 167: 2/4, 168: 1/2, 172: 1/2, 176: 1/4, 180: 1/2, 200: 1/2, 208: 1/2, 209: 1/2, 211: 1/2, 212: 1/2, 213: 1/2, 223: 1/2, 239: 1/2, 240: 2/2, 253: 1/2, 264: 1/4, 270: 1/2, 277: 1/2, 282: 1/2, 299: 1/2, 303: 2/6, 313: 1/2, 324: 1/2, 326: 1/2, 329: 1/2, 339: 1/2, 360: 1/2, 366: 1/2, 367: 2/2, 369: 2/2, 374: 1/4, 386: 1/2, 388: 2/2, 390: 1/2, 391: 2/2, 402: 1/2, 403: 2/2, 411: 1/2, 413: 2/6, 414: 1/2, 428: 1/2, 429: 1/4, 431: 1/2, 432: 6/10, 456: 1/4, 458: 1/2, 460: 1/2, 461: 2/2, 466: 1/2, 472: 1/2, 474: 2/2, 488: 1/2, 489: 2/2, 493: 1/2, 494: 1/2, 495: 2/2, 498: 1/8, 505: 1/2, 508: 1/2, 518: 1/2, 523: 1/2, 530: 1/2, 542: 1/2, 543: 1/4, 546: 1/2, 562: 1/2, 563: 2/2, 567: 1/2, 568: 1/2, 582: 1/2, 586: 1/2, 587: 1/4, 591: 1/2, 592: 2/4, 596: 1/2, 598: 1/2, 599: 1/2, 637: 2/2, 640: 2/2, 641: 6/6, 642: 2/2, 655: 1/2, 656: 1/2, 659: 1/2, 660: 1/2, 674: 1/2, 675: 6/6, 676: 4/4, 677: 4/4, 678: 4/4, 699: 1/2, 710: 1/2, 716: 1/4, 717: 2/4, 724: 1/2, 727: 1/2, 728: 1/2, 733: 1/2, 734: 1/2, 737: 1/2, 738: 2/2, 750: 1/2, 752: 1/2, 755: 1/2, 758: 1/2, 768: 1/2, 772: 1/2, 773: 2/2, 787: 3/6, 790: 2/2, 797: 1/2, 799: 1/2, 802: 1/2, 804: 1/2, 810: 1/2, 813: 1/2, 816: 1/2, 818: 1/2, 821: 1/2, 822: 2/2, 823: 2/2, 826: 1/2, 830: 1/2, 831: 4/4, 840: 2/4, 841: 1/2, 842: 2/2, 851: 1/2, 852: 1/4, 863: 6/10, 873: 1/2, 874: 2/2, 876: 1/4, 877: 1/2, 883: 1/2, 885: 1/2, 886: 2/2, 891: 1/2, 892: 1/2, 908: 1/2, 910: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 90-97 | `tesseract::BaselineRow::Print() const` |
| 636-644 | `tesseract::BaselineBlock::DrawPixSpline(tesseract::Image)` |

### `src/textord/baselinedetect.h`

Lines: 12/12 (100.0%).

Unexecuted branches (line: unhit/total): 131: 1/2, 245: 1/2

Unexecuted functions:

None.

### `src/textord/bbgrid.cpp`

Lines: 80/154 (51.9%).

Unexecuted branches (line: unhit/total): 54: 1/2, 57: 1/2, 81: 1/2, 85: 1/2, 92: 1/2, 93: 1/2, 111: 6/6, 116: 2/2, 117: 2/2, 120: 2/2, 125: 2/2, 127: 2/2, 128: 2/2, 130: 2/2, 135: 2/2, 143: 3/4, 151: 1/2, 152: 1/2, 167: 1/2, 168: 1/2, 172: 1/2, 175: 1/2, 176: 1/2, 180: 1/2, 186: 1/2, 187: 1/2, 190: 1/4, 202: 1/2, 206: 2/6, 207: 2/12, 208: 1/4, 209: 1/2, 226: 2/2, 238: 2/2, 239: 2/2, 240: 2/2, 243: 2/2, 247: 2/2, 263: 2/2, 264: 2/2, 265: 2/2, 266: 2/2, 267: 4/4, 269: 2/2, 274: 2/2, 276: 2/2, 282: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 32-34 | `tesseract::GridBase::GridBase(int, tesseract::ICOORD const&, tesseract::ICOORD const&)` |
| 39-39 | `tesseract::GridBase::~GridBase()` |
| 76-78 | `tesseract::IntGrid::IntGrid()` |
| 110-136 | `tesseract::IntGrid::Rotate(tesseract::FCOORD const&)` |
| 218-227 | `tesseract::GridReducedPix(tesseract::TBOX const&, int, tesseract::ICOORD, int*, int*)` |
| 235-250 | `tesseract::TraceOutlineOnReducedPix(tesseract::C_OUTLINE*, int, tesseract::ICOORD, int*, int*)` |
| 261-289 | `tesseract::TraceBlockOnReducedPix(tesseract::BLOCK*, int, tesseract::ICOORD, int*, int*)` |

### `src/textord/bbgrid.h`

Lines: 627/772 (81.2%).

Unexecuted branches (line: unhit/total): 124: 2/4, 125: 2/4, 368: 2/2, 372: 2/2, 376: 2/2, 376: 1/2, 393: 1/2, 428: 1/2, 438: 1/2, 442: 2/2, 446: 2/2, 461: 1/2, 461: 1/2, 461: 1/2, 467: 1/2, 467: 1/2, 467: 1/2, 467: 1/2, 475: 3/4, 475: 3/4, 476: 1/4, 476: 1/4, 476: 1/4, 476: 1/4, 491: 1/2, 491: 1/2, 494: 1/2, 494: 1/2, 495: 1/2, 495: 1/2, 498: 1/2, 498: 1/2, 499: 1/4, 499: 1/4, 500: 1/2, 500: 1/2, 502: 2/6, 502: 2/6, 503: 1/2, 503: 1/2, 516: 1/2, 516: 1/2, 516: 1/2, 516: 1/2, 517: 1/2, 517: 1/2, 517: 1/2, 517: 1/2, 518: 1/2, 518: 1/2, 518: 1/2, 521: 1/2, 521: 1/2, 521: 1/2, 527: 1/2, 527: 1/2, 527: 1/2, 527: 1/2, 562: 1/2, 562: 1/2, 562: 1/2, 563: 1/2, 563: 1/2, 563: 1/2, 567: 1/2, 567: 1/2, 567: 1/2, 568: 2/6, 568: 2/6, 569: 1/2, 570: 1/2, 570: 1/2, 589: 3/4, 662: 3/8, 666: 3/8, 667: 3/4, 699: 1/4, 699: 1/4, 708: 1/2, 708: 1/2, 708: 1/2, 710: 1/2, 710: 1/2, 710: 1/2, 712: 1/2, 712: 1/2, 712: 1/2, 735: 4/4, 737: 2/2, 740: 2/2, 742: 2/2, 748: 1/2, 748: 2/2, 750: 1/2, 750: 2/2, 753: 8/8, 754: 1/2, 754: 2/2, 757: 2/2, 757: 2/2, 758: 1/2, 758: 2/2, 761: 2/2, 761: 2/2, 762: 2/2, 762: 2/2, 788: 1/4, 802: 1/4, 802: 1/4, 803: 1/2, 803: 1/2, 806: 2/2, 806: 1/2, 807: 1/2, 810: 2/2, 810: 1/2, 811: 2/2, 835: 1/4, 835: 1/4, 849: 1/4, 849: 1/4, 850: 1/2, 850: 1/2, 853: 1/2, 853: 1/2, 854: 1/2, 854: 1/2, 857: 2/2, 857: 2/2, 858: 2/2, 858: 2/2, 882: 1/4, 882: 1/4, 882: 4/4, 884: 2/2, 887: 2/2, 891: 1/2, 891: 1/2, 891: 1/2, 891: 2/2, 893: 1/2, 893: 1/2, 893: 1/2, 893: 2/2, 894: 1/2, 894: 2/2, 897: 1/2, 897: 2/2, 900: 1/2, 900: 1/2, 900: 2/2, 900: 2/2, 901: 2/2, 901: 2/2, 913: 1/2, 913: 1/2, 921: 1/2, 925: 1/2, 949: 2/6, 954: 1/6, 972: 2/2, 981: 1/2, 981: 2/2, 997: 1/2, 997: 1/2, 997: 1/2, 997: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 366-380 | `int tesseract::SortByBoxLeft<tesseract::ColSegment>(tesseract::ColSegment const*, tesseract::ColSegment const*)` |
| 465-467 | `tesseract::BBGrid<tesseract::BLOBNBOX, tesseract::BLOBNBOX_CLIST, tesseract::ConsList<tesseract::BLOBNBOX>::Iterator>::~BBGrid()` |
| 465-467 | `tesseract::BBGrid<tesseract::ColPartition, tesseract::ColPartition_CLIST, tesseract::ConsList<tesseract::ColPartition>::Iterator>::~BBGrid()` |
| 465-467 | `tesseract::BBGrid<tesseract::ColSegment, tesseract::ColSegment_CLIST, tesseract::ConsList<tesseract::ColSegment>::Iterator>::~BBGrid()` |
| 465-467 | `tesseract::BBGrid<tesseract::WordWithBox, tesseract::WordWithBox_CLIST, tesseract::ConsList<tesseract::WordWithBox>::Iterator>::~BBGrid()` |
| 675-677 | `tesseract::BBGrid<tesseract::BLOBNBOX, tesseract::BLOBNBOX_CLIST, tesseract::ConsList<tesseract::BLOBNBOX>::Iterator>::HandleClick(int, int)` |
| 675-677 | `tesseract::BBGrid<tesseract::ColPartition, tesseract::ColPartition_CLIST, tesseract::ConsList<tesseract::ColPartition>::Iterator>::HandleClick(int, int)` |
| 675-677 | `tesseract::BBGrid<tesseract::ColSegment, tesseract::ColSegment_CLIST, tesseract::ConsList<tesseract::ColSegment>::Iterator>::HandleClick(int, int)` |
| 675-677 | `tesseract::BBGrid<tesseract::WordWithBox, tesseract::WordWithBox_CLIST, tesseract::ConsList<tesseract::WordWithBox>::Iterator>::HandleClick(int, int)` |
| 719-728 | `tesseract::GridSearch<tesseract::ColPartition, tesseract::ColPartition_CLIST, tesseract::ConsList<tesseract::ColPartition>::Iterator>::StartRadSearch(int, int, int)` |
| 733-767 | `tesseract::GridSearch<tesseract::ColPartition, tesseract::ColPartition_CLIST, tesseract::ConsList<tesseract::ColPartition>::Iterator>::NextRadSearch()` |
| 868-876 | `tesseract::GridSearch<tesseract::WordWithBox, tesseract::WordWithBox_CLIST, tesseract::ConsList<tesseract::WordWithBox>::Iterator>::StartRectSearch(tesseract::TBOX const&)` |
| 880-906 | `tesseract::GridSearch<tesseract::WordWithBox, tesseract::WordWithBox_CLIST, tesseract::ConsList<tesseract::WordWithBox>::Iterator>::NextRectSearch()` |
| 966-974 | `tesseract::GridSearch<tesseract::WordWithBox, tesseract::WordWithBox_CLIST, tesseract::ConsList<tesseract::WordWithBox>::Iterator>::CommonStart(int, int)` |
| 978-983 | `tesseract::GridSearch<tesseract::WordWithBox, tesseract::WordWithBox_CLIST, tesseract::ConsList<tesseract::WordWithBox>::Iterator>::CommonNext()` |
| 987-991 | `tesseract::GridSearch<tesseract::WordWithBox, tesseract::WordWithBox_CLIST, tesseract::ConsList<tesseract::WordWithBox>::Iterator>::CommonEnd()` |
| 996-999 | `tesseract::GridSearch<tesseract::WordWithBox, tesseract::WordWithBox_CLIST, tesseract::ConsList<tesseract::WordWithBox>::Iterator>::SetIterator()` |

### `src/textord/blkocc.cpp`

Lines: 45/52 (86.5%).

Unexecuted branches (line: unhit/total): 56: 1/2, 57: 2/4, 58: 1/2, 59: 1/2, 66: 2/2, 67: 4/4, 68: 4/4, 70: 1/2, 91: 1/2, 92: 2/2, 94: 1/6, 95: 2/2, 97: 2/2, 118: 1/2, 121: 1/2, 140: 1/2, 145: 1/2, 147: 1/2, 149: 1/2, 154: 1/2, 155: 2/2

Unexecuted functions:

None.

### `src/textord/blobgrid.cpp`

Lines: 10/10 (100.0%).

Unexecuted branches (line: unhit/total): 36: 1/2, 37: 2/6, 39: 1/2, 40: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 30-30 | `tesseract::BlobGrid::~BlobGrid()` |

### `src/textord/ccnontextdetect.cpp`

Lines: 110/118 (93.2%).

Unexecuted branches (line: unhit/total): 68: 1/2, 82: 1/2, 83: 1/2, 87: 1/2, 88: 1/2, 89: 2/6, 91: 1/2, 93: 1/8, 94: 1/2, 96: 1/2, 99: 1/2, 100: 1/2, 101: 1/2, 102: 1/2, 103: 2/2, 113: 1/2, 115: 1/2, 118: 1/2, 119: 1/2, 120: 1/2, 123: 1/2, 124: 1/2, 125: 1/2, 126: 1/2, 127: 1/2, 131: 2/2, 166: 1/4, 167: 1/2, 170: 6/8, 181: 1/2, 182: 1/2, 192: 1/4, 197: 1/4, 202: 1/4, 207: 2/4, 212: 4/4, 236: 1/2, 238: 1/2, 239: 2/6, 242: 1/8, 243: 1/4, 251: 1/4, 254: 1/2, 255: 3/6, 257: 1/2, 259: 1/4, 263: 1/2, 266: 3/6, 278: 1/2, 279: 2/4, 289: 1/2, 291: 1/2, 295: 2/8, 296: 1/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 67-69 | `tesseract::CCNonTextDetect::~CCNonTextDetect()` |

### `src/textord/cjkpitch.cpp`

Lines: 0/586 (0.0%).

Unexecuted branches (line: unhit/total): 47: 2/2, 73: 2/2, 76: 2/2, 79: 2/2, 82: 6/6, 96: 2/2, 99: 2/2, 145: 2/2, 150: 2/2, 154: 6/6, 157: 6/6, 163: 2/2, 171: 2/2, 176: 2/2, 218: 2/2, 359: 2/2, 418: 6/6, 421: 4/4, 429: 6/6, 433: 4/4, 444: 2/2, 445: 6/6, 446: 2/2, 451: 2/2, 455: 2/2, 458: 8/8, 466: 4/4, 472: 2/2, 473: 2/2, 474: 2/2, 507: 4/4, 508: 4/4, 512: 2/2, 515: 6/6, 516: 2/2, 520: 8/8, 521: 2/2, 523: 2/2, 526: 6/6, 527: 4/4, 531: 2/2, 532: 2/2, 536: 2/2, 542: 2/2, 548: 2/2, 551: 2/2, 560: 2/2, 569: 2/2, 574: 4/4, 581: 2/2, 582: 2/2, 591: 2/2, 592: 6/6, 593: 2/2, 596: 2/2, 601: 6/6, 602: 4/4, 603: 6/6, 604: 2/2, 605: 2/2, 607: 6/6, 608: 2/2, 612: 6/6, 613: 2/2, 617: 6/6, 618: 2/2, 631: 2/2, 640: 2/2, 643: 2/2, 648: 2/2, 651: 2/2, 658: 6/6, 659: 2/2, 661: 6/6, 680: 2/2, 683: 2/2, 687: 2/2, 691: 2/2, 697: 2/2, 705: 2/2, 714: 2/2, 718: 2/2, 719: 2/2, 720: 4/4, 721: 2/2, 726: 2/2, 727: 2/2, 738: 6/6, 741: 2/2, 742: 2/2, 750: 6/6, 756: 2/2, 761: 4/4, 767: 8/8, 768: 8/8, 769: 2/2, 773: 8/8, 776: 2/2, 781: 2/2, 784: 2/2, 786: 2/2, 792: 4/4, 793: 2/2, 799: 2/2, 806: 6/6, 812: 2/2, 817: 4/4, 821: 8/8, 822: 8/8, 823: 2/2, 827: 8/8, 828: 2/2, 833: 2/2, 834: 2/2, 835: 2/2, 838: 4/4, 839: 2/2, 845: 2/2, 855: 4/4, 858: 6/6, 869: 2/2, 870: 2/2, 884: 2/2, 885: 2/2, 890: 10/10, 897: 2/2, 901: 4/4, 904: 2/2, 906: 2/2, 907: 4/4, 915: 2/2, 916: 4/4, 919: 2/2, 921: 2/2, 922: 4/4, 935: 2/2, 936: 2/2, 941: 6/6, 942: 2/2, 948: 6/6, 949: 2/2, 955: 4/4, 957: 4/4, 969: 2/2, 970: 2/2, 980: 6/6, 987: 2/2, 988: 2/2, 993: 2/2, 994: 2/2, 1000: 2/2, 1001: 4/4, 1009: 2/2, 1010: 2/2, 1017: 2/2, 1049: 2/2, 1051: 6/6, 1053: 2/2, 1054: 4/4, 1055: 2/2, 1059: 6/6, 1060: 2/2, 1061: 6/6, 1063: 2/2, 1064: 2/2, 1066: 2/2, 1069: 2/2, 1082: 2/2, 1083: 2/2, 1084: 2/2, 1085: 2/2, 1086: 4/4, 1094: 2/2, 1095: 2/2, 1096: 2/2, 1100: 2/2, 1101: 2/2, 1106: 6/6, 1116: 2/2, 1117: 2/2, 1121: 2/2, 1122: 2/2, 1126: 2/2, 1127: 2/2, 1130: 2/2, 1131: 2/2, 1132: 2/2, 1139: 2/2, 1140: 2/2, 1141: 2/2, 1143: 8/8, 1145: 2/2, 1146: 2/2, 1150: 2/2, 1151: 2/2, 1152: 2/2, 1154: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 44-49 | `tesseract::ToTDimension(float)` |
| 54-54 | `tesseract::SimpleStats::SimpleStats()` |
| 55-55 | `tesseract::SimpleStats::~SimpleStats()` |
| 57-60 | `tesseract::SimpleStats::Clear()` |
| 62-65 | `tesseract::SimpleStats::Add(float)` |
| 67-70 | `tesseract::SimpleStats::Finish()` |
| 72-89 | `tesseract::SimpleStats::ile(double)` |
| 91-93 | `tesseract::SimpleStats::median()` |
| 95-103 | `tesseract::SimpleStats::minimum()` |
| 105-107 | `tesseract::SimpleStats::empty() const` |
| 109-111 | `tesseract::SimpleStats::size() const` |
| 128-128 | `tesseract::LocalCorrelation::LocalCorrelation()` |
| 129-129 | `tesseract::LocalCorrelation::~LocalCorrelation()` |
| 131-134 | `tesseract::LocalCorrelation::Finish()` |
| 136-138 | `tesseract::LocalCorrelation::Clear()` |
| 140-147 | `tesseract::LocalCorrelation::Add(float, float, int)` |
| 149-177 | `tesseract::LocalCorrelation::EstimateYFor(float, float)` |
| 180-182 | `tesseract::LocalCorrelation::float_pair_compare(tesseract::LocalCorrelation::float_pair, tesseract::LocalCorrelation::float_pair)` |
| 194-204 | `tesseract::FPChar::FPChar()` |
| 207-212 | `tesseract::FPChar::Init(tesseract::BLOBNBOX*)` |
| 216-226 | `tesseract::FPChar::Merge(tesseract::FPChar const&)` |
| 229-231 | `tesseract::FPChar::box() const` |
| 232-234 | `tesseract::FPChar::set_box(tesseract::TBOX const&)` |
| 235-237 | `tesseract::FPChar::real_body() const` |
| 239-241 | `tesseract::FPChar::is_final() const` |
| 242-244 | `tesseract::FPChar::set_final(bool)` |
| 246-248 | `tesseract::FPChar::alignment() const` |
| 249-251 | `tesseract::FPChar::set_alignment(tesseract::FPChar::Alignment)` |
| 253-255 | `tesseract::FPChar::merge_to_prev() const` |
| 256-258 | `tesseract::FPChar::set_merge_to_prev(bool)` |
| 260-262 | `tesseract::FPChar::delete_flag() const` |
| 263-265 | `tesseract::FPChar::set_delete_flag(bool)` |
| 267-269 | `tesseract::FPChar::max_gap() const` |
| 271-273 | `tesseract::FPChar::num_blobs() const` |
| 300-300 | `tesseract::FPRow::FPRow()` |
| 302-302 | `tesseract::FPRow::~FPRow()` |
| 338-340 | `tesseract::FPRow::good_pitches()` |
| 342-344 | `tesseract::FPRow::pitch()` |
| 346-348 | `tesseract::FPRow::estimated_pitch()` |
| 350-352 | `tesseract::FPRow::set_estimated_pitch(float)` |
| 354-356 | `tesseract::FPRow::height()` |
| 358-363 | `tesseract::FPRow::height_pitch_ratio()` |
| 365-367 | `tesseract::FPRow::gap()` |
| 369-371 | `tesseract::FPRow::num_chars()` |
| 372-374 | `tesseract::FPRow::character(int)` |
| 376-378 | `tesseract::FPRow::box(int)` |
| 380-382 | `tesseract::FPRow::real_body(int)` |
| 384-386 | `tesseract::FPRow::is_box_modified(int)` |
| 388-390 | `tesseract::FPRow::center_x(int)` |
| 392-394 | `tesseract::FPRow::is_final(int)` |
| 396-398 | `tesseract::FPRow::finalize(int)` |
| 400-402 | `tesseract::FPRow::is_good(int)` |
| 404-406 | `tesseract::FPRow::mark_good(int)` |
| 408-410 | `tesseract::FPRow::mark_bad(int)` |
| 412-414 | `tesseract::FPRow::clear_alignment(int)` |
| 417-422 | `tesseract::FPRow::x_overlap_fraction(tesseract::TBOX const&, tesseract::TBOX const&)` |
| 424-426 | `tesseract::FPRow::mostly_overlap(tesseract::TBOX const&, tesseract::TBOX const&)` |
| 428-434 | `tesseract::FPRow::significant_overlap(tesseract::TBOX const&, tesseract::TBOX const&)` |
| 436-438 | `tesseract::FPRow::box_pitch(tesseract::TBOX const&, tesseract::TBOX const&)` |
| 441-463 | `tesseract::FPRow::is_good_pitch(float, tesseract::TBOX const&, tesseract::TBOX const&)` |
| 465-467 | `tesseract::FPRow::is_interesting_blob(tesseract::BLOBNBOX const*)` |
| 470-481 | `tesseract::FPRow::DeleteChars()` |
| 506-533 | `tesseract::FPRow::Init(tesseract::TO_ROW*)` |
| 535-623 | `tesseract::FPRow::OutputEstimations()` |
| 625-694 | `tesseract::FPRow::EstimatePitch(bool)` |
| 696-711 | `tesseract::FPRow::DebugOutputResult(int)` |
| 713-734 | `tesseract::FPRow::Pass1Analyze()` |
| 736-864 | `tesseract::FPRow::Pass2Analyze()` |
| 866-880 | `tesseract::FPRow::MergeFragments()` |
| 882-961 | `tesseract::FPRow::FinalizeLargeChars()` |
| 966-966 | `tesseract::FPAnalyzer::~FPAnalyzer()` |
| 968-972 | `tesseract::FPAnalyzer::Pass1Analyze()` |
| 979-984 | `tesseract::FPAnalyzer::maybe_fixed_pitch()` |
| 986-990 | `tesseract::FPAnalyzer::MergeFragments()` |
| 992-996 | `tesseract::FPAnalyzer::FinalizeLargeChars()` |
| 998-1006 | `tesseract::FPAnalyzer::Pass2Analyze()` |
| 1008-1013 | `tesseract::FPAnalyzer::OutputEstimations()` |
| 1015-1020 | `tesseract::FPAnalyzer::DebugOutputResult()` |
| 1022-1024 | `tesseract::FPAnalyzer::num_rows()` |
| 1027-1031 | `tesseract::FPAnalyzer::max_iteration()` |
| 1043-1074 | `tesseract::FPAnalyzer::FPAnalyzer(tesseract::ICOORD, tesseract::TO_BLOCK_LIST*)` |
| 1076-1113 | `tesseract::FPAnalyzer::EstimatePitch(bool)` |
| 1115-1154 | `tesseract::compute_fixed_pitch_cjk(tesseract::ICOORD, tesseract::TO_BLOCK_LIST*)` |

### `src/textord/colfind.cpp`

Lines: 704/936 (75.2%).

Unexecuted branches (line: unhit/total): 93: 1/2, 95: 1/2, 98: 1/2, 99: 1/2, 104: 1/2, 107: 1/2, 115: 1/2, 138: 1/2, 140: 2/2, 153: 1/2, 154: 1/2, 155: 4/6, 157: 1/2, 164: 1/2, 165: 1/2, 167: 1/2, 168: 1/2, 171: 1/2, 172: 1/2, 174: 1/2, 213: 1/2, 215: 1/2, 217: 1/2, 224: 1/2, 232: 1/2, 233: 1/2, 237: 1/6, 239: 1/2, 240: 1/2, 241: 1/2, 242: 1/2, 243: 1/2, 244: 1/2, 247: 1/2, 248: 1/2, 249: 1/2, 251: 1/2, 252: 2/2, 257: 3/4, 258: 4/6, 259: 1/2, 288: 1/2, 289: 1/2, 290: 1/2, 291: 1/2, 292: 1/2, 294: 1/2, 297: 1/2, 299: 1/2, 300: 1/2, 303: 1/2, 304: 1/2, 305: 1/2, 307: 1/2, 309: 1/2, 311: 1/2, 312: 1/2, 318: 1/2, 337: 1/2, 339: 1/2, 340: 1/2, 346: 1/2, 348: 1/2, 351: 1/2, 354: 4/6, 355: 1/2, 359: 1/2, 360: 1/2, 363: 1/4, 364: 1/2, 365: 1/2, 371: 1/2, 378: 1/2, 379: 1/2, 381: 1/2, 383: 1/2, 386: 1/2, 387: 1/2, 390: 1/2, 392: 1/2, 393: 1/2, 395: 1/2, 396: 1/2, 411: 1/2, 412: 1/2, 413: 1/2, 415: 1/2, 418: 1/2, 420: 2/4, 422: 1/2, 423: 1/2, 427: 1/2, 428: 1/2, 429: 1/2, 430: 1/2, 446: 1/2, 451: 1/2, 457: 1/2, 459: 1/2, 460: 1/2, 462: 1/2, 463: 2/2, 471: 1/2, 554: 1/2, 555: 1/4, 558: 3/4, 563: 1/2, 564: 1/8, 565: 1/2, 567: 2/4, 573: 1/2, 574: 2/2, 577: 1/2, 578: 1/2, 579: 2/2, 582: 1/2, 584: 2/4, 588: 2/4, 590: 1/2, 591: 2/2, 596: 1/2, 602: 1/2, 606: 1/2, 607: 1/2, 619: 1/2, 629: 1/2, 630: 3/4, 631: 1/2, 633: 2/4, 634: 2/4, 641: 1/2, 645: 1/2, 654: 2/2, 655: 2/2, 673: 3/4, 675: 2/4, 689: 1/2, 690: 2/4, 691: 2/4, 695: 1/2, 696: 2/6, 698: 2/4, 703: 5/14, 704: 2/4, 708: 1/2, 709: 2/2, 719: 1/4, 720: 1/2, 721: 2/2, 724: 1/2, 725: 1/2, 726: 2/2, 727: 4/4, 730: 1/2, 732: 1/2, 733: 2/2, 738: 1/2, 741: 1/2, 744: 1/2, 745: 2/2, 748: 1/2, 749: 2/6, 755: 1/2, 756: 2/2, 760: 1/2, 762: 1/2, 763: 1/2, 764: 1/2, 788: 1/2, 796: 1/4, 809: 1/2, 813: 1/2, 817: 3/4, 818: 1/2, 837: 1/2, 838: 1/2, 839: 2/2, 848: 1/2, 853: 2/4, 867: 1/2, 870: 1/2, 881: 1/2, 885: 1/2, 889: 1/2, 892: 1/2, 895: 1/2, 902: 2/2, 903: 2/2, 905: 2/2, 909: 2/2, 913: 2/2, 916: 2/2, 936: 3/4, 937: 1/2, 940: 1/2, 942: 1/2, 951: 3/8, 952: 1/2, 954: 1/2, 973: 1/2, 974: 1/2, 977: 1/4, 978: 1/6, 985: 1/2, 1001: 1/2, 1002: 1/2, 1003: 2/2, 1004: 2/2, 1006: 1/2, 1007: 1/2, 1011: 1/2, 1019: 1/2, 1020: 1/2, 1021: 2/2, 1023: 2/2, 1025: 1/2, 1027: 2/4, 1028: 1/2, 1032: 1/2, 1034: 2/2, 1036: 2/2, 1037: 2/2, 1038: 2/2, 1040: 2/2, 1041: 2/2, 1042: 2/2, 1043: 2/2, 1044: 2/2, 1045: 2/2, 1047: 2/2, 1050: 2/2, 1051: 2/2, 1055: 2/2, 1056: 2/2, 1057: 1/2, 1058: 2/2, 1069: 1/2, 1070: 1/2, 1072: 1/4, 1079: 1/2, 1080: 1/2, 1081: 2/2, 1082: 2/2, 1085: 1/2, 1086: 1/2, 1088: 1/2, 1089: 2/2, 1097: 1/2, 1099: 1/2, 1102: 1/4, 1107: 1/2, 1108: 2/2, 1109: 2/2, 1111: 3/6, 1114: 3/10, 1127: 1/6, 1134: 2/12, 1135: 1/2, 1136: 2/2, 1137: 2/2, 1138: 2/2, 1140: 1/2, 1143: 1/2, 1144: 1/2, 1147: 2/4, 1148: 1/2, 1149: 2/2, 1151: 1/2, 1152: 2/2, 1162: 1/2, 1163: 1/2, 1171: 1/2, 1172: 2/6, 1178: 1/2, 1181: 1/2, 1183: 1/2, 1187: 1/4, 1192: 1/2, 1201: 1/2, 1202: 2/2, 1204: 2/2, 1205: 2/2, 1206: 2/2, 1208: 1/2, 1209: 1/2, 1210: 1/2, 1220: 1/2, 1228: 1/2, 1229: 2/2, 1241: 1/2, 1242: 2/6, 1244: 1/2, 1247: 1/2, 1249: 1/2, 1250: 1/2, 1252: 1/2, 1257: 1/4, 1258: 1/2, 1264: 1/6, 1267: 1/4, 1269: 2/4, 1273: 5/6, 1274: 2/2, 1275: 2/2, 1282: 1/2, 1283: 2/6, 1285: 1/2, 1287: 1/2, 1291: 1/2, 1293: 1/2, 1295: 1/4, 1296: 1/2, 1301: 1/2, 1302: 1/2, 1304: 2/2, 1311: 1/2, 1312: 2/6, 1314: 1/2, 1320: 2/2, 1321: 2/2, 1328: 2/2, 1331: 2/2, 1333: 2/2, 1335: 4/4, 1336: 2/2, 1341: 2/2, 1342: 2/2, 1344: 2/2, 1352: 1/2, 1353: 1/2, 1355: 1/4, 1356: 1/2, 1364: 1/2, 1365: 1/2, 1367: 1/4, 1368: 1/2, 1370: 2/4, 1371: 2/2, 1372: 2/2, 1373: 2/2, 1374: 2/2, 1375: 2/2, 1376: 4/4, 1377: 2/2, 1379: 4/4, 1382: 4/6, 1383: 1/4, 1385: 1/2, 1386: 1/2, 1395: 1/2, 1396: 2/6, 1398: 3/6, 1401: 1/4, 1410: 1/6, 1414: 1/4, 1415: 1/2, 1417: 1/2, 1423: 1/2, 1424: 1/4, 1425: 2/4, 1426: 1/2, 1434: 1/2, 1440: 1/2, 1441: 1/2, 1444: 1/4, 1447: 1/2, 1453: 3/4, 1454: 1/2, 1455: 1/2, 1456: 2/2, 1461: 1/2, 1463: 1/2, 1466: 1/2, 1468: 1/2, 1469: 1/4, 1470: 1/2, 1471: 1/2, 1473: 1/2, 1474: 1/2, 1481: 1/2, 1482: 2/6, 1483: 1/2, 1501: 3/4, 1511: 1/2, 1512: 2/6, 1516: 1/2, 1517: 1/2, 1520: 2/2, 1522: 2/2, 1526: 2/2, 1528: 2/2, 1529: 2/2, 1531: 1/6, 1532: 1/2, 1534: 1/2, 1535: 2/4, 1536: 2/4, 1551: 1/2, 1552: 4/6, 1553: 2/2, 1555: 2/2, 1556: 2/2, 1561: 2/2, 1562: 2/2, 1564: 2/2, 1567: 1/2, 1574: 1/2, 1577: 2/2, 1579: 8/8, 1580: 10/10, 1584: 2/2, 1585: 2/2, 1586: 2/2, 1588: 2/2, 1590: 2/2, 1592: 1/2, 1593: 2/2, 1594: 2/2, 1595: 2/2, 1600: 6/6, 1601: 6/6, 1602: 6/6, 1603: 2/2, 1604: 4/4, 1605: 2/2, 1606: 4/4, 1607: 2/2, 1609: 2/2, 1610: 2/2, 1611: 2/2, 1612: 2/2, 1613: 2/2, 1614: 2/2, 1623: 2/2, 1624: 6/6, 1627: 10/10, 1628: 2/2, 1632: 6/6, 1636: 2/2, 1639: 6/6, 1640: 2/2, 1641: 4/4, 1648: 2/2, 1649: 2/2, 1651: 6/6, 1652: 2/2, 1653: 2/2, 1658: 2/2, 1660: 8/8, 1661: 2/2, 1662: 2/2, 1663: 2/2, 1668: 2/2, 1669: 2/2, 1693: 1/2, 1695: 2/6, 1701: 1/2, 1703: 1/2, 1709: 1/2, 1712: 2/4, 1713: 2/4, 1714: 1/2, 1715: 1/2, 1716: 2/6, 1718: 1/2, 1721: 2/4, 1722: 1/2, 1723: 2/2, 1744: 1/2, 1749: 2/2, 1754: 2/2, 1757: 1/2, 1765: 1/2, 1766: 2/2, 1769: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 651-660 | `tesseract::ColumnFinder::PrintColumnCandidates(char const*)` |
| 1567-1569 | `tesseract::ColumnFinder::AddSmallWordBlocks(tesseract::TO_BLOCK*, tesseract::BLOCK_LIST*, tesseract::TO_BLOCK_LIST*)::{lambda(tesseract::BLOBNBOX const*, tesseract::BLOBNBOX const*)#1}::operator()(tesseract::BLOBNBOX const*, tesseract::BLOBNBOX const*) const` |

### `src/textord/colpartition.cpp`

Lines: 1168/1560 (74.9%).

Unexecuted branches (line: unhit/total): 112: 3/4, 115: 5/8, 132: 3/4, 139: 1/2, 140: 1/2, 141: 1/2, 164: 3/4, 186: 1/2, 191: 1/2, 194: 1/2, 196: 1/2, 197: 2/2, 200: 1/2, 208: 2/4, 209: 2/2, 217: 1/2, 218: 1/2, 221: 1/2, 231: 1/2, 234: 1/2, 235: 4/4, 236: 6/6, 241: 2/6, 252: 1/2, 255: 1/2, 264: 1/2, 268: 1/2, 272: 4/4, 280: 1/2, 283: 5/6, 293: 1/2, 296: 1/2, 307: 2/2, 308: 2/2, 310: 2/2, 311: 2/2, 317: 2/2, 321: 2/2, 330: 1/4, 333: 1/2, 334: 1/2, 344: 1/2, 346: 1/2, 348: 1/2, 350: 1/2, 351: 4/6, 355: 1/2, 365: 1/2, 366: 2/2, 373: 1/2, 374: 1/2, 380: 3/6, 381: 2/2, 394: 2/2, 398: 2/2, 407: 2/2, 408: 2/2, 422: 4/4, 423: 4/4, 429: 2/4, 463: 1/2, 464: 1/2, 467: 1/6, 468: 2/4, 488: 1/2, 494: 1/2, 495: 2/2, 496: 2/2, 500: 1/2, 503: 1/2, 510: 2/4, 511: 1/2, 512: 2/2, 513: 2/2, 516: 2/2, 526: 1/2, 539: 1/2, 553: 1/2, 567: 1/2, 581: 1/2, 586: 1/2, 592: 2/2, 597: 4/4, 598: 2/2, 600: 2/2, 603: 2/2, 613: 2/2, 619: 2/2, 623: 2/2, 624: 2/2, 630: 2/2, 654: 1/4, 655: 2/6, 657: 1/2, 669: 1/2, 677: 3/4, 680: 1/2, 681: 2/4, 682: 2/4, 684: 2/2, 685: 2/2, 686: 2/2, 696: 2/4, 697: 4/4, 703: 1/2, 704: 1/2, 708: 3/4, 712: 5/6, 713: 1/2, 716: 1/2, 734: 1/2, 736: 1/2, 739: 1/2, 742: 1/2, 747: 1/2, 748: 1/4, 750: 3/8, 751: 1/2, 752: 1/2, 753: 1/2, 754: 1/2, 757: 1/2, 759: 1/2, 778: 1/2, 779: 2/2, 784: 2/4, 785: 2/2, 786: 2/2, 787: 4/4, 793: 1/2, 797: 1/2, 798: 2/2, 809: 1/6, 812: 1/2, 814: 2/4, 816: 1/2, 829: 1/2, 830: 1/2, 831: 1/2, 835: 6/8, 837: 1/2, 838: 3/6, 843: 3/4, 844: 2/4, 847: 2/2, 852: 1/2, 856: 1/2, 866: 3/6, 869: 1/2, 870: 1/2, 871: 1/2, 875: 7/8, 878: 1/2, 879: 4/6, 884: 1/2, 886: 2/2, 888: 3/4, 889: 2/4, 892: 2/2, 899: 1/2, 900: 1/2, 907: 1/2, 918: 1/2, 919: 1/2, 927: 2/6, 930: 2/2, 931: 2/2, 936: 2/6, 937: 2/2, 938: 2/2, 943: 1/8, 947: 1/2, 950: 1/2, 952: 1/2, 953: 1/2, 954: 2/4, 955: 1/2, 956: 1/2, 957: 2/4, 962: 1/2, 967: 3/6, 969: 1/2, 970: 1/2, 971: 1/2, 972: 2/4, 973: 1/2, 974: 1/2, 975: 2/4, 978: 1/2, 979: 1/2, 980: 1/2, 981: 1/2, 982: 1/2, 983: 1/2, 986: 4/6, 987: 2/2, 989: 2/2, 991: 2/6, 992: 2/2, 994: 2/2, 1001: 1/2, 1002: 1/4, 1003: 3/8, 1004: 1/2, 1005: 1/2, 1006: 1/2, 1009: 2/4, 1011: 2/2, 1012: 2/2, 1018: 1/2, 1033: 1/2, 1035: 2/4, 1047: 1/2, 1056: 1/2, 1065: 2/4, 1066: 1/4, 1072: 3/6, 1081: 2/4, 1097: 1/4, 1117: 1/2, 1119: 2/4, 1121: 1/2, 1141: 1/2, 1142: 1/2, 1143: 1/2, 1144: 1/2, 1147: 2/4, 1149: 1/4, 1153: 1/2, 1154: 1/2, 1159: 1/2, 1160: 1/2, 1163: 2/4, 1164: 1/2, 1165: 2/2, 1170: 1/4, 1182: 6/6, 1183: 2/2, 1187: 2/2, 1188: 2/2, 1193: 2/2, 1195: 6/6, 1199: 2/2, 1202: 4/4, 1205: 4/4, 1211: 2/2, 1214: 4/4, 1223: 2/2, 1224: 2/2, 1228: 2/2, 1229: 2/2, 1230: 2/2, 1232: 2/2, 1236: 2/2, 1254: 1/2, 1258: 1/2, 1259: 1/2, 1260: 1/2, 1263: 1/2, 1269: 1/2, 1272: 1/2, 1279: 1/2, 1280: 1/2, 1283: 1/2, 1284: 1/2, 1309: 3/6, 1315: 1/2, 1320: 2/4, 1322: 2/2, 1325: 2/2, 1326: 2/2, 1328: 1/2, 1334: 1/2, 1337: 1/2, 1340: 1/2, 1344: 3/6, 1352: 2/2, 1360: 2/2, 1365: 2/2, 1370: 2/2, 1371: 2/2, 1375: 2/2, 1376: 2/2, 1377: 2/2, 1382: 2/2, 1391: 2/2, 1392: 2/2, 1396: 2/2, 1397: 2/2, 1398: 2/2, 1403: 2/2, 1407: 2/2, 1412: 2/2, 1413: 4/4, 1422: 1/2, 1426: 1/2, 1428: 1/2, 1431: 1/2, 1434: 2/6, 1435: 2/2, 1436: 2/2, 1437: 2/2, 1441: 1/2, 1443: 2/8, 1444: 1/2, 1447: 1/2, 1448: 4/4, 1449: 2/2, 1451: 5/8, 1452: 2/2, 1454: 4/6, 1458: 3/10, 1462: 2/8, 1463: 1/2, 1465: 1/2, 1468: 1/2, 1471: 1/2, 1488: 1/2, 1498: 3/4, 1499: 2/4, 1500: 1/4, 1501: 1/2, 1503: 1/2, 1505: 1/4, 1512: 1/2, 1515: 1/2, 1525: 1/2, 1526: 2/2, 1527: 4/4, 1532: 1/2, 1536: 1/2, 1539: 1/2, 1540: 1/2, 1542: 1/2, 1545: 1/2, 1546: 1/2, 1549: 1/4, 1557: 1/2, 1558: 4/4, 1568: 1/2, 1571: 1/2, 1575: 2/4, 1578: 1/2, 1579: 2/6, 1582: 2/4, 1584: 1/2, 1585: 2/2, 1590: 1/2, 1591: 1/2, 1592: 1/2, 1593: 1/2, 1595: 1/2, 1597: 4/6, 1599: 2/2, 1610: 1/2, 1613: 1/2, 1616: 1/2, 1619: 1/2, 1636: 3/6, 1638: 1/2, 1639: 4/6, 1640: 1/2, 1641: 1/2, 1642: 1/4, 1643: 1/2, 1647: 1/4, 1649: 1/2, 1650: 2/2, 1651: 2/2, 1652: 2/2, 1653: 2/2, 1654: 2/2, 1655: 2/2, 1657: 2/2, 1658: 2/2, 1661: 3/4, 1665: 3/6, 1667: 1/2, 1668: 3/6, 1669: 1/2, 1670: 4/4, 1672: 2/4, 1674: 1/2, 1676: 1/2, 1678: 3/8, 1679: 2/2, 1680: 2/2, 1683: 1/2, 1684: 1/2, 1685: 2/2, 1686: 2/2, 1692: 1/2, 1707: 1/2, 1713: 1/2, 1714: 1/2, 1717: 1/2, 1718: 2/2, 1725: 1/2, 1728: 1/2, 1737: 1/2, 1739: 1/2, 1743: 5/8, 1744: 5/8, 1749: 1/12, 1754: 1/2, 1755: 2/2, 1757: 4/6, 1758: 4/6, 1759: 1/2, 1766: 2/2, 1769: 2/2, 1772: 2/2, 1774: 2/2, 1775: 2/2, 1777: 2/2, 1778: 2/2, 1779: 2/2, 1782: 6/6, 1783: 6/6, 1784: 2/2, 1790: 1/2, 1792: 1/2, 1800: 2/2, 1802: 2/4, 1804: 1/2, 1814: 3/4, 1841: 1/2, 1842: 1/2, 1843: 1/2, 1844: 1/2, 1847: 1/2, 1869: 2/2, 1873: 2/2, 1876: 2/2, 1892: 1/2, 1893: 1/2, 1896: 1/4, 1897: 1/2, 1898: 1/2, 1901: 1/2, 1902: 1/2, 1903: 1/2, 1917: 1/4, 1919: 1/2, 1974: 2/6, 1977: 2/6, 1996: 1/6, 2001: 1/6, 2006: 1/6, 2019: 1/2, 2021: 1/2, 2022: 4/4, 2024: 2/2, 2026: 1/2, 2032: 2/6, 2035: 1/2, 2036: 2/2, 2037: 2/2, 2039: 1/2, 2040: 1/2, 2041: 1/2, 2042: 2/2, 2043: 2/2, 2048: 2/6, 2052: 1/2, 2053: 2/2, 2054: 2/2, 2056: 1/2, 2057: 1/2, 2058: 1/2, 2059: 2/2, 2060: 2/2, 2076: 1/2, 2077: 2/6, 2081: 1/4, 2082: 2/6, 2084: 1/2, 2086: 2/2, 2087: 2/2, 2090: 1/2, 2091: 2/6, 2095: 1/2, 2096: 1/2, 2111: 1/8, 2127: 1/2, 2128: 2/2, 2132: 1/6, 2135: 1/2, 2140: 1/2, 2141: 3/8, 2143: 1/2, 2144: 1/2, 2145: 1/2, 2149: 1/2, 2151: 1/6, 2152: 1/2, 2153: 6/6, 2158: 1/2, 2159: 1/2, 2160: 1/2, 2162: 1/2, 2176: 1/2, 2178: 1/2, 2179: 4/4, 2181: 2/2, 2183: 1/2, 2187: 2/6, 2198: 2/6, 2201: 1/2, 2202: 2/2, 2203: 2/2, 2205: 1/2, 2206: 1/2, 2218: 4/4, 2221: 4/4, 2232: 4/4, 2233: 2/2, 2238: 2/2, 2241: 2/2, 2244: 2/2, 2247: 2/2, 2258: 1/2, 2262: 1/2, 2263: 1/2, 2265: 1/2, 2279: 2/2, 2280: 2/2, 2295: 1/2, 2302: 1/2, 2339: 1/4, 2341: 1/4, 2343: 1/2, 2344: 1/4, 2345: 2/4, 2346: 1/2, 2348: 1/4, 2349: 2/4, 2370: 1/2, 2371: 2/2, 2372: 2/2, 2373: 2/2, 2375: 2/2, 2376: 2/2, 2377: 2/2, 2378: 2/2, 2379: 4/4, 2380: 4/4, 2382: 2/2, 2383: 4/4, 2385: 2/2, 2388: 2/2, 2391: 2/2, 2397: 2/2, 2404: 1/2, 2405: 2/2, 2406: 2/2, 2416: 1/2, 2445: 1/2, 2462: 2/4, 2464: 2/4, 2477: 2/4, 2479: 2/4, 2482: 2/2, 2483: 1/4, 2541: 1/4, 2552: 1/2, 2556: 1/6, 2557: 1/4, 2563: 1/2, 2569: 1/6, 2570: 1/4, 2577: 1/4, 2583: 1/8, 2590: 6/8, 2591: 2/2, 2679: 4/6, 2680: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 306-323 | `tesseract::ColPartition::ReleaseNonLeaderBoxes()` |
| 392-403 | `tesseract::ColPartition::MatchingColumns(tesseract::ColPartition const&) const` |
| 406-424 | `tesseract::ColPartition::MatchingTextColor(tesseract::ColPartition const&) const` |
| 591-594 | `tesseract::ColPartition::SpecialBlobsDensity(tesseract::BlobSpecialTextType) const` |
| 596-609 | `tesseract::ColPartition::SpecialBlobsCount(tesseract::BlobSpecialTextType)` |
| 611-615 | `tesseract::ColPartition::SetSpecialBlobsDensity(tesseract::BlobSpecialTextType, float)` |
| 617-633 | `tesseract::ColPartition::ComputeSpecialBlobsDensity()` |
| 1350-1414 | `tesseract::ColPartition::HasGoodBaseline()` |
| 1764-1785 | `tesseract::ColPartition::MakeVerticalTextBlock(tesseract::ColPartition_LIST*, tesseract::ColPartition_LIST*)` |
| 1867-1881 | `tesseract::ColPartition::Print() const` |
| 1884-1888 | `tesseract::ColPartition::PrintColors()` |
| 2212-2251 | `tesseract::ColPartition::ThisPartitionBetter(tesseract::BLOBNBOX*, tesseract::ColPartition const&)` |
| 2275-2281 | `tesseract::ColPartition::IsInSameColumnAs(tesseract::ColPartition const&) const` |

### `src/textord/colpartition.h`

Lines: 204/215 (94.9%).

Unexecuted branches (line: unhit/total): 233: 1/2, 297: 1/2, 376: 2/4, 391: 2/4, 404: 1/4, 414: 2/6, 421: 1/2, 442: 1/4, 446: 1/4, 455: 4/4, 460: 1/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 192-194 | `tesseract::ColPartition::set_vertical(tesseract::ICOORD const&)` |
| 312-314 | `tesseract::ColPartition::MidX() const` |
| 370-372 | `tesseract::ColPartition::VOverlaps(tesseract::ColPartition const&) const` |
| 454-456 | `tesseract::ColPartition::IsVerticalLine() const` |

### `src/textord/colpartitiongrid.cpp`

Lines: 808/996 (81.1%).

Unexecuted branches (line: unhit/total): 74: 2/2, 77: 2/2, 79: 2/2, 82: 4/4, 84: 2/2, 85: 2/2, 86: 2/2, 87: 2/2, 104: 1/2, 105: 1/2, 107: 1/4, 108: 1/4, 109: 1/2, 124: 1/2, 133: 1/2, 134: 1/2, 135: 2/2, 136: 2/2, 139: 2/4, 144: 1/2, 147: 1/2, 150: 1/2, 151: 6/6, 156: 1/2, 159: 1/2, 160: 1/2, 161: 1/2, 165: 1/2, 166: 2/2, 167: 2/2, 169: 1/2, 170: 2/2, 187: 3/6, 192: 1/2, 199: 2/6, 200: 1/2, 208: 2/6, 209: 1/2, 217: 1/6, 219: 1/2, 236: 4/6, 238: 1/2, 240: 1/2, 241: 2/6, 243: 1/4, 248: 2/4, 250: 1/4, 253: 2/4, 257: 1/2, 258: 1/2, 262: 1/2, 263: 1/2, 264: 1/2, 296: 1/2, 297: 2/6, 299: 2/4, 301: 2/6, 304: 1/4, 305: 1/2, 306: 2/2, 307: 2/2, 308: 2/2, 309: 2/2, 325: 1/2, 326: 1/2, 328: 1/4, 331: 1/2, 332: 1/2, 334: 1/4, 336: 2/4, 339: 4/6, 341: 2/4, 343: 2/4, 347: 1/2, 359: 1/2, 360: 1/2, 362: 1/4, 364: 1/2, 415: 1/2, 428: 1/2, 432: 2/6, 434: 1/2, 440: 1/2, 441: 1/2, 442: 2/2, 444: 2/2, 452: 1/2, 457: 2/6, 459: 1/8, 460: 1/2, 461: 2/2, 462: 2/2, 466: 1/2, 471: 3/6, 472: 1/2, 473: 2/2, 475: 2/2, 476: 2/2, 479: 3/6, 485: 1/2, 499: 1/4, 503: 1/2, 528: 1/2, 529: 1/2, 531: 1/4, 534: 1/2, 536: 1/2, 540: 1/4, 545: 1/6, 546: 1/4, 554: 1/4, 555: 1/2, 556: 1/2, 558: 1/2, 559: 1/4, 561: 1/2, 562: 1/2, 563: 1/2, 564: 1/2, 571: 1/4, 572: 1/2, 573: 1/2, 575: 1/2, 576: 1/4, 578: 1/2, 579: 1/2, 580: 1/2, 581: 1/2, 585: 1/2, 586: 1/2, 589: 1/4, 591: 1/2, 593: 1/2, 594: 1/2, 595: 1/2, 596: 3/4, 600: 1/2, 601: 1/2, 602: 1/2, 603: 1/2, 604: 1/2, 605: 3/4, 609: 1/2, 610: 1/2, 611: 1/2, 615: 2/8, 617: 1/2, 618: 1/2, 620: 1/2, 621: 1/2, 640: 1/2, 641: 1/2, 644: 1/4, 645: 1/6, 650: 1/2, 651: 1/4, 662: 1/2, 664: 1/2, 665: 1/2, 667: 1/4, 674: 1/2, 675: 1/4, 676: 1/2, 677: 1/2, 678: 1/2, 690: 1/2, 691: 1/2, 694: 1/2, 696: 1/2, 697: 1/2, 699: 1/4, 703: 1/6, 704: 1/4, 706: 1/2, 712: 1/2, 713: 1/2, 715: 2/2, 719: 4/6, 720: 4/6, 721: 4/6, 722: 1/2, 723: 1/2, 726: 1/2, 728: 2/2, 729: 2/2, 732: 1/2, 733: 1/2, 735: 1/2, 738: 1/2, 739: 1/2, 742: 1/2, 745: 1/2, 753: 1/2, 755: 1/2, 756: 1/2, 758: 1/4, 762: 1/2, 763: 1/2, 764: 1/2, 767: 1/4, 768: 1/2, 769: 1/2, 770: 1/2, 777: 1/2, 778: 1/2, 780: 1/4, 782: 1/2, 785: 1/2, 788: 1/2, 790: 1/2, 792: 1/2, 795: 1/2, 797: 2/4, 804: 2/6, 805: 1/2, 808: 1/2, 809: 1/2, 812: 1/4, 814: 1/6, 818: 1/2, 819: 1/2, 820: 1/2, 828: 4/6, 830: 1/2, 833: 1/2, 845: 1/2, 846: 1/2, 848: 1/4, 850: 1/6, 855: 1/4, 859: 1/2, 862: 1/2, 863: 1/2, 866: 1/2, 869: 1/2, 878: 1/2, 879: 4/6, 887: 2/2, 888: 2/2, 890: 4/4, 891: 2/2, 899: 1/2, 901: 1/2, 903: 1/2, 904: 1/2, 906: 1/4, 911: 1/2, 914: 1/2, 916: 1/2, 918: 1/2, 921: 1/2, 924: 6/6, 930: 1/2, 936: 3/6, 937: 2/2, 938: 2/2, 939: 2/2, 940: 2/2, 941: 2/2, 943: 4/4, 946: 2/2, 948: 2/2, 951: 1/2, 952: 2/2, 953: 2/2, 954: 2/2, 955: 2/2, 966: 2/2, 968: 2/2, 969: 2/2, 971: 4/4, 972: 2/2, 975: 2/2, 977: 4/4, 978: 2/2, 980: 2/2, 981: 2/2, 992: 1/2, 993: 1/2, 995: 1/4, 998: 1/2, 999: 1/2, 1001: 2/4, 1002: 2/2, 1003: 2/2, 1015: 2/2, 1016: 2/2, 1019: 2/2, 1023: 2/2, 1026: 2/2, 1033: 1/2, 1034: 1/2, 1035: 1/2, 1037: 1/4, 1038: 1/2, 1039: 1/2, 1041: 1/2, 1047: 1/2, 1048: 1/2, 1050: 1/4, 1052: 1/2, 1056: 1/2, 1057: 1/2, 1058: 1/2, 1061: 1/2, 1066: 2/2, 1067: 2/2, 1069: 4/4, 1070: 2/2, 1071: 2/2, 1072: 4/4, 1073: 2/2, 1074: 2/2, 1076: 2/2, 1086: 1/2, 1087: 1/2, 1089: 1/4, 1093: 1/2, 1100: 1/4, 1102: 1/4, 1103: 1/2, 1109: 1/4, 1113: 1/4, 1114: 1/2, 1120: 1/2, 1121: 2/2, 1122: 2/2, 1123: 2/2, 1124: 2/2, 1128: 1/2, 1129: 3/4, 1138: 1/2, 1139: 2/2, 1140: 2/2, 1153: 1/4, 1155: 1/2, 1160: 1/2, 1161: 1/2, 1164: 1/2, 1174: 1/2, 1175: 1/2, 1180: 1/2, 1181: 2/2, 1183: 2/2, 1184: 2/2, 1185: 2/2, 1188: 2/4, 1191: 1/2, 1194: 1/4, 1197: 1/2, 1198: 1/2, 1199: 2/2, 1200: 2/2, 1202: 1/2, 1215: 1/2, 1216: 1/2, 1218: 1/4, 1219: 1/2, 1220: 2/2, 1221: 2/2, 1223: 1/2, 1224: 1/2, 1240: 1/2, 1242: 1/2, 1246: 1/4, 1259: 1/4, 1276: 1/2, 1284: 2/2, 1290: 2/2, 1292: 2/2, 1294: 2/2, 1298: 4/4, 1299: 6/6, 1305: 2/2, 1308: 4/4, 1311: 4/4, 1314: 2/2, 1315: 2/2, 1316: 4/4, 1326: 2/2, 1327: 2/2, 1335: 1/2, 1340: 1/2, 1342: 1/4, 1343: 1/2, 1346: 1/2, 1363: 1/2, 1365: 1/2, 1367: 1/4, 1368: 1/4, 1387: 1/2, 1388: 1/2, 1390: 1/2, 1392: 1/4, 1396: 1/4, 1404: 1/8, 1405: 1/4, 1410: 1/2, 1411: 2/2, 1415: 2/2, 1416: 2/2, 1417: 2/2, 1418: 2/2, 1419: 2/2, 1420: 2/2, 1421: 2/2, 1426: 1/2, 1427: 2/2, 1428: 2/2, 1431: 1/2, 1450: 1/2, 1456: 2/4, 1464: 1/2, 1466: 1/2, 1467: 2/2, 1482: 1/6, 1487: 1/4, 1490: 3/4, 1493: 1/2, 1497: 2/6, 1501: 1/2, 1520: 2/4, 1526: 1/5, 1544: 2/2, 1575: 1/2, 1577: 1/2, 1580: 1/2, 1607: 1/2, 1608: 2/2, 1622: 1/2, 1631: 1/4, 1636: 3/4, 1642: 2/4, 1656: 1/2, 1658: 1/2, 1662: 1/4, 1664: 2/10, 1671: 1/4, 1675: 3/6, 1680: 1/2, 1681: 1/2, 1683: 1/2, 1684: 2/2, 1685: 2/2, 1688: 1/2, 1692: 1/2, 1697: 1/2, 1698: 4/4, 1701: 1/2, 1708: 1/2, 1709: 2/2, 1713: 1/2, 1714: 2/2, 1717: 1/2, 1719: 1/2, 1722: 1/2, 1723: 2/2, 1727: 1/2, 1743: 1/2, 1744: 1/2, 1748: 1/2, 1756: 2/4, 1760: 2/4, 1773: 1/2, 1775: 1/2, 1777: 1/4, 1785: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 73-90 | `tesseract::ColPartitionGrid::HandleClick(int, int)` |
| 885-893 | `tesseract::ColPartitionGrid::ClaimBoxes()` |
| 962-983 | `tesseract::ColPartitionGrid::RecomputeBounds(int, tesseract::ICOORD const&, tesseract::ICOORD const&, tesseract::ICOORD const&)` |
| 1013-1028 | `tesseract::ColPartitionGrid::ListFindMargins(tesseract::ColPartitionSet**, tesseract::ColPartition_LIST*)` |
| 1065-1080 | `tesseract::ColPartitionGrid::DeleteNonLeaderParts()` |
| 1282-1329 | `tesseract::ColPartitionGrid::FindVPartitionPartners(bool, tesseract::ColPartition*)` |

### `src/textord/colpartitiongrid.h`

Lines: 2/2 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/textord/colpartitionset.cpp`

Lines: 323/384 (84.1%).

Unexecuted branches (line: unhit/total): 34: 1/2, 35: 1/2, 36: 1/2, 40: 1/2, 42: 1/2, 49: 1/2, 60: 1/2, 62: 1/6, 73: 1/2, 85: 1/2, 87: 1/2, 99: 1/2, 105: 1/2, 106: 3/4, 109: 1/2, 128: 2/4, 132: 1/2, 133: 1/4, 137: 1/2, 138: 1/2, 142: 1/2, 143: 1/2, 144: 1/4, 147: 2/2, 148: 2/2, 157: 1/2, 158: 1/2, 159: 1/4, 162: 1/2, 163: 1/2, 164: 4/4, 165: 2/2, 168: 2/2, 169: 2/2, 183: 1/2, 188: 1/2, 192: 1/2, 208: 1/2, 211: 1/2, 215: 1/2, 218: 1/2, 222: 1/2, 225: 1/2, 232: 1/2, 233: 2/2, 234: 2/2, 235: 2/2, 237: 1/2, 238: 2/2, 239: 2/2, 243: 1/2, 247: 1/2, 248: 2/2, 249: 2/2, 256: 1/2, 257: 1/2, 259: 1/2, 260: 2/2, 261: 2/2, 265: 3/8, 266: 2/2, 267: 2/2, 268: 2/2, 281: 1/2, 285: 1/2, 294: 1/2, 296: 2/2, 297: 2/2, 299: 2/2, 307: 1/2, 308: 2/2, 318: 1/2, 325: 1/2, 331: 1/2, 333: 1/2, 343: 1/2, 344: 1/2, 351: 1/4, 369: 1/2, 370: 1/2, 375: 1/2, 381: 4/6, 387: 1/2, 388: 1/2, 389: 1/2, 394: 4/6, 395: 2/4, 396: 1/2, 429: 1/2, 434: 1/6, 441: 1/2, 493: 4/6, 494: 3/4, 495: 1/4, 501: 2/6, 523: 1/2, 524: 1/2, 525: 1/2, 526: 1/2, 533: 1/2, 537: 5/8, 538: 2/2, 540: 2/2, 541: 2/2, 543: 2/2, 544: 2/2, 547: 4/6, 548: 1/2, 554: 2/4, 555: 2/4, 556: 4/4, 558: 4/4, 559: 2/2, 560: 2/2, 564: 4/6, 565: 1/2, 569: 2/4, 570: 2/2, 571: 2/2, 573: 2/2, 574: 2/2, 577: 4/6, 578: 1/2, 579: 1/2, 583: 1/2, 591: 1/2, 609: 2/2, 610: 2/2, 616: 2/2, 618: 2/2, 655: 1/2, 662: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 608-620 | `tesseract::ColPartitionSet::Print()` |

### `src/textord/colpartitionset.h`

Lines: 5/5 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/textord/devanagari_processing.cpp`

Lines: 183/257 (71.2%).

Unexecuted branches (line: unhit/total): 69: 1/2, 85: 5/6, 86: 3/4, 87: 1/2, 88: 2/2, 89: 4/4, 90: 4/4, 93: 1/2, 94: 1/2, 97: 1/2, 98: 2/2, 99: 2/2, 104: 1/2, 105: 5/6, 106: 2/2, 107: 2/2, 111: 2/2, 112: 2/2, 113: 2/2, 116: 1/2, 117: 1/2, 118: 1/2, 123: 1/2, 125: 1/2, 126: 1/2, 129: 1/2, 130: 1/2, 131: 3/4, 132: 1/2, 133: 5/8, 134: 2/2, 141: 1/2, 142: 5/6, 143: 1/2, 144: 2/2, 145: 2/2, 147: 1/2, 148: 1/2, 151: 1/4, 152: 1/2, 153: 1/2, 154: 1/2, 156: 1/2, 157: 1/2, 158: 4/6, 159: 4/4, 173: 1/2, 178: 2/2, 179: 2/2, 180: 2/2, 182: 2/2, 183: 6/6, 186: 2/2, 187: 6/6, 189: 4/4, 199: 2/2, 203: 4/4, 230: 1/2, 233: 1/2, 234: 1/2, 237: 1/2, 247: 1/2, 248: 2/2, 255: 1/2, 256: 2/2, 263: 1/2, 264: 1/2, 265: 1/2, 270: 1/2, 277: 1/2, 278: 1/2, 279: 1/2, 282: 1/2, 283: 1/2, 314: 1/2, 315: 1/2, 316: 2/6, 319: 1/2, 320: 1/2, 321: 1/2, 323: 1/2, 324: 2/2, 326: 1/2, 344: 3/4, 345: 1/2, 346: 2/2, 347: 2/2, 348: 2/2, 352: 2/4, 354: 2/2, 356: 1/2, 357: 2/2, 358: 2/2, 360: 4/6, 363: 2/2, 364: 6/6, 366: 2/2, 367: 2/2, 368: 2/2, 369: 2/2, 373: 2/2, 374: 6/6, 376: 4/4, 377: 2/2, 378: 2/2, 393: 2/2, 394: 4/4, 395: 2/2, 396: 4/4, 397: 2/2, 399: 2/2, 400: 4/4, 401: 2/2, 403: 2/2, 405: 2/2, 406: 2/2, 415: 1/2, 428: 1/8, 432: 1/2, 435: 1/2, 438: 1/2, 452: 1/2, 463: 1/2, 482: 1/2, 483: 1/2, 484: 2/4, 487: 1/2, 490: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 52-54 | `tesseract::ShiroRekhaSplitter::~ShiroRekhaSplitter()` |
| 166-168 | `tesseract::ShiroRekhaSplitter::PerformClose(tesseract::Image, int)` |
| 385-388 | `tesseract::ShiroRekhaSplitter::GetBoxForTBOX(tesseract::TBOX const&) const` |
| 392-407 | `tesseract::ShiroRekhaSplitter::GetModeHeight(tesseract::Image)` |

### `src/textord/devanagari_processing.h`

Lines: 28/28 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/textord/edgblob.cpp`

Lines: 141/195 (72.3%).

Unexecuted branches (line: unhit/total): 68: 1/2, 130: 2/2, 139: 2/2, 143: 2/2, 144: 2/2, 145: 2/2, 146: 2/2, 149: 2/2, 152: 8/8, 157: 2/2, 158: 2/2, 159: 2/2, 170: 2/2, 172: 2/2, 174: 2/2, 175: 2/2, 176: 2/2, 210: 1/2, 224: 1/2, 231: 1/8, 238: 1/2, 241: 1/2, 244: 1/2, 248: 1/2, 249: 2/2, 255: 1/2, 259: 1/2, 265: 3/4, 266: 2/2, 267: 1/2, 271: 1/2, 272: 2/2, 276: 2/2, 277: 2/2, 278: 2/2, 288: 2/2, 289: 2/2, 290: 2/2, 298: 1/4, 299: 1/2, 300: 4/4, 329: 1/2, 338: 1/2, 341: 1/4, 342: 1/2, 354: 1/2, 356: 1/2, 361: 1/2, 369: 1/2, 370: 1/2, 373: 1/2, 376: 1/2, 377: 1/2, 396: 1/2, 423: 1/2, 424: 1/2, 425: 1/2, 428: 1/2, 429: 1/2, 430: 1/2, 432: 1/2, 433: 1/2, 434: 1/2, 439: 1/6, 440: 1/4, 441: 1/4, 444: 1/2, 446: 1/2, 447: 1/2, 450: 1/4, 451: 1/2, 455: 1/2, 467: 1/2, 469: 1/2, 470: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 121-187 | `tesseract::OL_BUCKETS::outline_complexity(tesseract::C_OUTLINE*, int, short)` |

### `src/textord/edgloop.cpp`

Lines: 56/58 (96.6%).

Unexecuted branches (line: unhit/total): 47: 1/2, 51: 4/6, 53: 1/2, 97: 1/8, 100: 1/2, 103: 2/2

Unexecuted functions:

None.

### `src/textord/equationdetectbase.cpp`

Lines: 0/25 (0.0%).

Unexecuted branches (line: unhit/total): 36: 10/10, 38: 2/2, 43: 6/6, 44: 5/5, 46: 2/2, 49: 2/2, 52: 2/2, 55: 2/2, 60: 2/2, 63: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 33-33 | `tesseract::EquationDetectBase::~EquationDetectBase()` |
| 33-33 | `tesseract::EquationDetectBase::~EquationDetectBase()` |
| 35-64 | `tesseract::EquationDetectBase::RenderSpecialText(tesseract::Image, tesseract::BLOBNBOX*)` |

### `src/textord/fpchop.cpp`

Lines: 319/383 (83.3%).

Unexecuted branches (line: unhit/total): 78: 1/2, 80: 1/2, 82: 1/2, 87: 1/2, 89: 1/2, 100: 2/4, 103: 2/2, 105: 2/4, 109: 1/2, 112: 4/8, 113: 2/2, 114: 2/2, 118: 5/8, 121: 1/2, 123: 2/2, 126: 1/2, 127: 1/2, 129: 2/6, 131: 1/8, 135: 2/4, 137: 1/2, 138: 3/8, 139: 4/4, 140: 2/2, 143: 4/6, 144: 2/2, 148: 5/8, 150: 1/2, 151: 2/2, 158: 1/2, 165: 2/4, 166: 7/10, 169: 4/6, 170: 1/2, 171: 1/2, 172: 1/2, 173: 1/2, 174: 1/2, 181: 1/2, 182: 2/2, 186: 1/2, 190: 2/4, 191: 4/6, 192: 1/2, 193: 1/2, 194: 1/2, 195: 2/2, 198: 3/4, 199: 2/4, 200: 2/2, 203: 1/2, 204: 1/2, 208: 2/2, 209: 2/4, 210: 1/2, 212: 1/2, 213: 1/2, 234: 2/2, 239: 2/2, 243: 2/2, 246: 2/2, 272: 2/6, 296: 1/2, 298: 1/2, 299: 1/2, 300: 1/2, 304: 1/2, 306: 1/2, 308: 1/2, 311: 1/2, 313: 2/4, 315: 1/2, 340: 1/2, 342: 1/2, 344: 1/2, 359: 2/4, 361: 1/2, 366: 1/2, 372: 4/4, 373: 2/2, 375: 2/2, 383: 1/2, 384: 1/2, 385: 4/6, 387: 1/2, 390: 2/2, 438: 1/2, 444: 2/4, 454: 1/2, 461: 1/2, 467: 3/4, 469: 1/2, 475: 1/4, 476: 1/2, 478: 1/2, 484: 1/4, 486: 1/2, 492: 3/4, 493: 1/2, 494: 1/4, 495: 1/2, 497: 1/2, 504: 1/2, 505: 1/2, 529: 1/2, 530: 1/2, 539: 1/2, 543: 3/4, 544: 3/4, 568: 1/2, 580: 1/2, 587: 1/2, 613: 1/2, 618: 3/4, 624: 1/2, 641: 1/2, 646: 1/2, 647: 1/2, 650: 1/2, 652: 1/2, 655: 1/4, 656: 1/4, 657: 2/2, 661: 1/2, 663: 1/2, 664: 3/4, 666: 1/2, 667: 1/2, 668: 1/2, 671: 2/4, 672: 2/4, 675: 2/4, 678: 2/2, 683: 1/2, 684: 2/2, 708: 1/2, 709: 1/2, 713: 1/2, 716: 1/2, 721: 1/2, 722: 1/2, 742: 3/4, 752: 1/4, 756: 1/2, 775: 3/4, 785: 1/2, 788: 1/4, 791: 4/6, 792: 1/2, 805: 2/2, 808: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 223-250 | `tesseract::add_repeated_word(tesseract::WERD_IT*, short&, short&, unsigned char&, float, tesseract::WERD_IT*)` |
| 803-814 | `tesseract::C_OUTLINE_FRAG::operator=(tesseract::C_OUTLINE_FRAG const&)` |

### `src/textord/fpchop.h`

Lines: 3/3 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/textord/gap_map.cpp`

Lines: 75/95 (78.9%).

Unexecuted branches (line: unhit/total): 40: 1/2, 46: 1/2, 61: 1/2, 62: 2/6, 64: 1/2, 66: 1/2, 67: 1/2, 78: 1/4, 85: 1/2, 86: 1/2, 90: 2/4, 95: 2/6, 97: 1/2, 98: 1/2, 100: 1/2, 102: 1/2, 105: 6/6, 107: 2/2, 110: 2/2, 115: 1/4, 116: 1/2, 118: 1/6, 121: 1/2, 130: 1/2, 133: 6/6, 135: 2/2, 138: 2/2, 149: 1/4, 150: 1/4, 151: 6/8, 158: 4/6, 159: 2/2, 187: 1/2, 190: 1/2

Unexecuted functions:

None.

### `src/textord/gap_map.h`

Lines: 3/3 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/textord/imagefind.cpp`

Lines: 591/671 (88.1%).

Unexecuted branches (line: unhit/total): 63: 1/2, 100: 1/2, 118: 1/2, 137: 1/2, 165: 1/4, 178: 1/4, 185: 1/4, 195: 3/8, 215: 4/6, 224: 2/4, 231: 1/2, 232: 4/6, 233: 2/2, 235: 1/4, 237: 1/2, 238: 1/2, 239: 1/2, 241: 1/2, 242: 1/2, 245: 1/2, 246: 1/2, 247: 1/2, 249: 1/2, 259: 1/2, 260: 1/2, 265: 1/4, 266: 1/2, 270: 1/2, 271: 4/6, 272: 2/2, 277: 5/6, 278: 1/2, 279: 1/2, 280: 2/2, 281: 6/6, 282: 2/2, 284: 2/2, 285: 2/2, 287: 1/2, 288: 1/6, 289: 1/2, 292: 1/2, 296: 1/2, 297: 4/6, 298: 2/2, 300: 1/2, 303: 1/2, 304: 1/2, 305: 1/2, 308: 1/2, 309: 1/2, 310: 4/6, 311: 2/2, 313: 1/2, 314: 1/2, 315: 1/2, 316: 1/2, 317: 1/2, 318: 1/2, 319: 4/6, 320: 2/2, 323: 1/2, 324: 1/2, 326: 1/2, 327: 1/2, 328: 1/2, 329: 4/6, 330: 2/2, 333: 1/2, 334: 1/2, 335: 4/6, 336: 2/2, 339: 1/2, 340: 1/2, 341: 1/2, 350: 1/2, 352: 1/2, 356: 1/2, 361: 1/2, 363: 1/2, 374: 2/2, 391: 2/2, 395: 2/2, 446: 1/2, 447: 2/6, 448: 1/4, 454: 1/4, 460: 1/2, 468: 1/2, 469: 2/4, 472: 1/2, 474: 1/2, 475: 3/6, 476: 3/6, 479: 1/2, 480: 1/2, 491: 1/2, 493: 1/2, 498: 1/2, 504: 1/2, 535: 3/4, 536: 1/2, 549: 2/4, 550: 1/2, 551: 1/2, 556: 1/2, 562: 1/2, 565: 1/4, 566: 1/2, 567: 1/2, 572: 1/2, 578: 1/2, 581: 2/4, 582: 1/2, 583: 1/2, 588: 1/2, 591: 2/4, 592: 1/2, 593: 1/2, 597: 1/2, 598: 2/4, 601: 1/4, 616: 1/2, 617: 1/2, 620: 1/2, 622: 1/4, 624: 4/6, 626: 4/4, 627: 2/2, 628: 2/2, 629: 2/2, 633: 1/2, 635: 1/2, 636: 2/8, 639: 4/6, 642: 1/2, 648: 1/2, 657: 1/2, 660: 1/2, 661: 1/4, 662: 1/6, 664: 1/4, 665: 3/6, 675: 1/2, 676: 1/4, 677: 4/6, 679: 2/4, 680: 1/6, 693: 1/2, 696: 1/2, 697: 1/4, 698: 1/6, 700: 1/4, 701: 3/6, 711: 1/2, 712: 1/4, 715: 1/4, 729: 1/2, 732: 1/2, 733: 1/4, 734: 1/6, 736: 2/4, 737: 3/6, 747: 1/2, 748: 1/4, 749: 1/6, 751: 2/4, 752: 4/6, 765: 1/2, 768: 1/2, 769: 1/4, 770: 1/6, 772: 2/4, 773: 3/6, 783: 1/2, 784: 1/4, 785: 4/6, 787: 2/4, 788: 4/6, 805: 1/5, 843: 1/2, 903: 1/2, 926: 1/2, 927: 2/2, 928: 2/2, 929: 2/2, 930: 2/2, 932: 1/2, 936: 1/4, 937: 1/2, 938: 2/2, 939: 2/2, 940: 2/2, 941: 2/2, 942: 2/2, 943: 2/2, 944: 2/2, 945: 2/2, 947: 2/2, 950: 1/2, 951: 1/2, 952: 2/8, 956: 3/6, 959: 1/2, 960: 1/2, 963: 1/2, 964: 1/2, 966: 3/10, 969: 3/4, 979: 1/2, 980: 2/2, 981: 2/2, 982: 2/2, 983: 2/2, 985: 1/2, 986: 1/2, 987: 1/2, 988: 1/2, 989: 1/2, 990: 1/2, 1000: 1/2, 1004: 1/2, 1005: 1/2, 1044: 1/2, 1046: 1/2, 1047: 1/4, 1048: 1/4, 1050: 2/4, 1051: 2/2, 1052: 2/2, 1058: 1/2, 1062: 1/2, 1065: 1/4, 1067: 2/4, 1077: 1/2, 1080: 1/2, 1083: 1/4, 1084: 3/6, 1088: 2/2, 1093: 1/2, 1107: 1/2, 1108: 1/2, 1110: 1/2, 1112: 1/4, 1113: 1/4, 1115: 1/2, 1116: 1/2, 1117: 2/4, 1128: 1/2, 1131: 1/2, 1132: 1/2, 1134: 1/2, 1137: 7/10, 1142: 1/2, 1145: 1/2, 1146: 2/4, 1148: 1/2, 1151: 1/2, 1166: 1/2, 1167: 1/2, 1168: 1/2, 1170: 1/4, 1174: 1/2, 1178: 1/2, 1185: 1/2, 1188: 2/2, 1189: 2/2, 1191: 4/4, 1194: 2/2, 1196: 10/10, 1198: 2/2, 1199: 2/2, 1219: 1/2, 1224: 1/2, 1228: 2/4, 1229: 1/2, 1233: 1/2, 1234: 1/2, 1236: 1/2, 1239: 1/2, 1240: 1/2, 1243: 1/2, 1245: 1/2, 1248: 1/2, 1249: 4/6, 1250: 2/2, 1251: 2/2, 1253: 1/2, 1254: 1/2, 1255: 1/2, 1260: 1/2, 1262: 1/2, 1263: 1/4, 1267: 1/2, 1271: 1/2, 1273: 1/4, 1274: 1/2, 1276: 1/2, 1279: 1/2, 1280: 1/2, 1284: 1/2, 1286: 1/2, 1287: 1/2, 1288: 1/2, 1289: 1/2, 1290: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 370-399 | `tesseract::ImageFind::ColorDistanceFromLine(unsigned char const*, unsigned char const*, unsigned char const*)` |

### `src/textord/linefind.cpp`

Lines: 269/373 (72.1%).

Unexecuted branches (line: unhit/total): 64: 1/2, 65: 1/2, 66: 2/6, 71: 1/2, 76: 3/6, 81: 6/6, 83: 1/2, 84: 1/2, 96: 1/2, 98: 1/2, 100: 1/2, 102: 1/2, 104: 1/2, 105: 1/2, 106: 1/2, 112: 1/2, 113: 1/2, 114: 1/2, 115: 1/2, 116: 1/2, 128: 1/2, 137: 1/2, 138: 1/2, 139: 1/2, 140: 1/2, 143: 1/2, 144: 1/2, 153: 1/2, 156: 1/2, 161: 1/2, 165: 1/2, 166: 1/2, 167: 1/2, 169: 1/2, 170: 1/2, 187: 1/2, 189: 1/2, 192: 1/2, 194: 1/2, 195: 1/2, 196: 1/2, 197: 1/2, 202: 5/6, 207: 4/8, 209: 1/2, 216: 1/2, 219: 1/2, 221: 1/2, 222: 1/2, 234: 1/2, 236: 1/2, 239: 1/2, 247: 4/6, 253: 1/2, 256: 1/2, 258: 1/2, 259: 1/2, 261: 1/2, 272: 1/2, 273: 1/2, 274: 1/2, 275: 1/2, 276: 1/2, 283: 2/2, 288: 1/2, 289: 1/2, 291: 1/2, 292: 1/2, 293: 2/6, 295: 4/6, 296: 1/2, 299: 3/6, 300: 1/2, 301: 1/2, 306: 1/2, 328: 1/2, 332: 1/2, 333: 1/4, 340: 1/2, 341: 1/2, 343: 1/2, 348: 1/2, 350: 1/2, 353: 1/2, 354: 1/4, 357: 2/4, 358: 2/2, 360: 2/4, 362: 1/2, 364: 1/2, 365: 1/2, 369: 1/2, 379: 2/2, 380: 2/2, 382: 2/2, 384: 2/2, 385: 2/2, 387: 2/2, 388: 2/2, 391: 4/4, 393: 2/2, 394: 6/6, 396: 2/2, 398: 2/2, 400: 2/2, 401: 2/2, 402: 2/2, 406: 2/2, 410: 2/2, 412: 2/2, 413: 2/2, 414: 2/2, 415: 2/2, 417: 2/2, 418: 2/2, 419: 2/2, 421: 2/2, 422: 2/2, 423: 2/2, 425: 2/2, 427: 2/2, 429: 2/2, 430: 4/4, 431: 2/2, 433: 2/2, 434: 2/2, 436: 2/2, 437: 2/2, 464: 1/2, 465: 2/2, 473: 1/2, 474: 1/2, 475: 2/2, 480: 1/2, 481: 1/2, 482: 2/2, 484: 1/2, 486: 1/2, 490: 1/2, 491: 2/2, 493: 1/2, 494: 1/2, 496: 1/2, 499: 1/2, 500: 1/2, 501: 1/2, 502: 4/4, 504: 2/2, 509: 1/2, 515: 1/2, 516: 1/2, 517: 1/2, 519: 1/2, 522: 1/2, 524: 1/2, 525: 1/2, 526: 1/2, 528: 1/2, 529: 1/2, 531: 2/4, 532: 1/2, 536: 1/2, 539: 1/2, 543: 1/2, 545: 1/2, 549: 1/2, 550: 1/2, 552: 1/2, 553: 1/2, 555: 1/4, 556: 1/2, 559: 1/2, 560: 2/2, 561: 2/2, 563: 2/2, 564: 2/2, 566: 2/2, 567: 2/2, 569: 2/2, 570: 2/2, 572: 2/2, 573: 2/2, 575: 2/2, 576: 2/2, 578: 6/6, 579: 2/2, 582: 1/2, 598: 3/6, 603: 2/2, 604: 2/2, 605: 2/2, 608: 2/2, 609: 2/2, 610: 2/2, 611: 2/2, 613: 2/2, 614: 2/2, 616: 2/2, 633: 1/6, 638: 1/2, 639: 1/2, 640: 1/2, 643: 1/2, 645: 1/2, 646: 1/2, 648: 1/2, 649: 1/2, 653: 1/2, 658: 1/2, 677: 4/8, 678: 2/2, 686: 3/4, 687: 1/2, 690: 1/2, 692: 1/2, 695: 1/2, 696: 2/2, 698: 2/4, 699: 2/2, 702: 1/2, 704: 4/6, 705: 2/2, 707: 4/6, 708: 2/2, 710: 1/2, 711: 4/6, 714: 2/2, 717: 2/2, 718: 2/2, 720: 2/2, 721: 2/2, 724: 4/6, 725: 2/2, 726: 2/2, 728: 2/2, 730: 1/2, 731: 2/2, 734: 1/2, 735: 1/2, 736: 1/2, 737: 1/2, 738: 1/2, 739: 1/2, 740: 2/2, 741: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 376-441 | `tesseract::FilterMusic(int, tesseract::Image, tesseract::Image, tesseract::Image, bool&, bool&)` |

### `src/textord/makerow.cpp`

Lines: 973/1281 (76.0%).

Unexecuted branches (line: unhit/total): 113: 1/2, 145: 3/4, 153: 1/2, 160: 1/2, 161: 1/2, 163: 1/2, 164: 1/2, 167: 2/2, 169: 8/8, 171: 2/2, 172: 6/6, 176: 2/2, 179: 2/2, 191: 1/2, 192: 1/2, 195: 1/2, 196: 1/2, 197: 1/2, 199: 1/2, 200: 1/2, 201: 1/2, 204: 1/2, 206: 2/2, 208: 6/6, 209: 2/2, 211: 1/2, 213: 2/6, 214: 1/2, 219: 1/2, 231: 1/2, 233: 1/2, 234: 1/4, 235: 2/4, 238: 1/2, 239: 1/2, 240: 1/4, 241: 2/4, 259: 1/2, 271: 4/6, 272: 1/2, 273: 2/6, 274: 1/2, 297: 1/2, 298: 1/2, 300: 1/4, 302: 2/4, 304: 1/2, 324: 1/2, 328: 2/6, 335: 1/2, 336: 1/4, 337: 1/2, 340: 1/2, 346: 1/2, 348: 1/2, 351: 2/6, 356: 1/2, 357: 2/6, 364: 1/2, 371: 2/2, 381: 2/6, 383: 2/6, 386: 1/2, 387: 1/4, 391: 1/2, 397: 1/2, 398: 1/2, 401: 1/2, 402: 1/2, 419: 8/8, 420: 8/8, 425: 6/6, 436: 2/2, 438: 2/2, 448: 2/2, 449: 2/2, 453: 4/4, 456: 6/6, 458: 2/2, 459: 2/2, 462: 2/2, 469: 2/2, 471: 2/2, 472: 2/2, 479: 6/6, 481: 2/2, 482: 2/2, 485: 2/2, 492: 2/2, 494: 2/2, 495: 2/2, 508: 2/2, 509: 6/6, 511: 2/2, 514: 6/6, 516: 4/4, 517: 2/2, 520: 2/2, 521: 6/6, 523: 2/2, 524: 2/2, 525: 4/4, 528: 2/2, 531: 6/6, 534: 4/4, 536: 2/2, 537: 4/4, 541: 2/2, 543: 4/4, 548: 2/2, 549: 4/4, 571: 1/2, 572: 1/2, 582: 1/2, 583: 3/4, 584: 1/2, 585: 3/4, 586: 1/2, 587: 1/2, 588: 1/2, 589: 2/6, 590: 1/2, 593: 1/2, 595: 1/2, 596: 1/2, 597: 1/2, 599: 1/2, 601: 1/2, 602: 1/2, 603: 1/2, 627: 1/2, 628: 1/2, 630: 1/4, 633: 1/2, 638: 2/6, 643: 1/2, 648: 1/2, 652: 1/2, 654: 1/2, 656: 1/2, 669: 2/6, 673: 1/4, 680: 1/2, 681: 2/4, 684: 2/6, 685: 1/2, 709: 1/2, 720: 1/2, 730: 1/4, 734: 1/2, 741: 1/2, 749: 2/8, 751: 1/2, 772: 1/2, 775: 1/2, 779: 2/6, 781: 1/2, 782: 2/6, 785: 1/2, 786: 1/2, 810: 1/2, 812: 1/2, 823: 2/6, 825: 1/2, 826: 1/4, 829: 1/2, 832: 4/6, 836: 4/6, 837: 1/2, 913: 1/2, 989: 1/2, 990: 1/2, 1000: 1/2, 1001: 1/2, 1005: 4/6, 1007: 1/2, 1009: 1/2, 1012: 1/2, 1013: 3/4, 1014: 1/2, 1015: 6/6, 1028: 4/6, 1029: 2/2, 1033: 1/8, 1039: 1/2, 1040: 6/6, 1041: 2/2, 1043: 2/2, 1049: 2/2, 1050: 2/2, 1052: 4/4, 1058: 4/6, 1059: 2/2, 1064: 4/6, 1065: 2/2, 1074: 4/6, 1075: 2/2, 1078: 1/8, 1083: 1/2, 1084: 6/6, 1085: 2/2, 1088: 2/2, 1094: 2/2, 1096: 4/4, 1097: 2/2, 1102: 4/6, 1103: 2/2, 1108: 4/6, 1109: 2/2, 1120: 1/4, 1135: 1/2, 1137: 1/2, 1138: 2/2, 1141: 1/4, 1144: 1/2, 1145: 2/2, 1153: 1/2, 1170: 1/2, 1174: 1/2, 1183: 3/4, 1188: 1/2, 1189: 2/2, 1194: 1/4, 1197: 1/2, 1199: 2/2, 1202: 1/2, 1204: 1/2, 1207: 1/2, 1210: 1/2, 1212: 1/2, 1213: 2/2, 1216: 1/2, 1217: 4/4, 1218: 2/2, 1222: 2/2, 1227: 1/2, 1234: 1/2, 1242: 1/2, 1244: 2/2, 1282: 1/2, 1283: 1/4, 1290: 1/2, 1292: 1/2, 1295: 1/2, 1296: 1/2, 1297: 1/2, 1298: 1/2, 1299: 1/2, 1300: 2/6, 1304: 1/2, 1308: 1/2, 1309: 1/2, 1310: 1/2, 1312: 1/2, 1313: 1/2, 1315: 1/2, 1326: 1/2, 1327: 1/2, 1328: 1/2, 1331: 1/2, 1332: 1/2, 1341: 1/2, 1343: 3/4, 1345: 1/2, 1346: 1/2, 1365: 1/2, 1366: 2/2, 1370: 2/6, 1371: 1/2, 1391: 1/2, 1396: 1/2, 1397: 1/2, 1398: 1/2, 1401: 1/2, 1402: 3/4, 1407: 1/2, 1424: 1/2, 1425: 2/4, 1428: 2/4, 1434: 1/2, 1435: 1/2, 1436: 1/2, 1441: 1/2, 1443: 1/2, 1448: 4/6, 1450: 2/2, 1451: 8/8, 1452: 2/2, 1453: 2/2, 1454: 2/2, 1458: 1/2, 1460: 1/4, 1481: 1/2, 1483: 1/2, 1484: 2/2, 1486: 2/2, 1487: 2/2, 1497: 3/4, 1501: 1/2, 1502: 2/2, 1503: 2/2, 1504: 2/2, 1506: 2/2, 1524: 1/2, 1525: 2/2, 1544: 1/2, 1546: 1/2, 1548: 1/2, 1554: 1/2, 1555: 2/2, 1557: 1/2, 1558: 2/2, 1582: 1/2, 1583: 1/2, 1586: 1/2, 1607: 1/2, 1609: 1/2, 1610: 2/6, 1616: 1/2, 1620: 1/2, 1627: 1/2, 1628: 2/2, 1630: 2/2, 1704: 1/2, 1726: 1/2, 1737: 1/2, 1741: 1/2, 1747: 1/2, 1754: 1/2, 1755: 4/4, 1766: 1/2, 1776: 1/2, 1777: 2/6, 1780: 2/10, 1804: 1/2, 1806: 1/2, 1807: 1/2, 1808: 1/2, 1815: 1/2, 1816: 2/6, 1819: 1/2, 1820: 2/6, 1823: 1/4, 1824: 3/4, 1825: 1/2, 1826: 2/4, 1827: 1/2, 1832: 2/4, 1833: 3/6, 1834: 2/2, 1835: 4/4, 1836: 2/2, 1837: 2/2, 1839: 1/4, 1841: 2/4, 1842: 3/6, 1843: 4/4, 1845: 2/2, 1848: 1/2, 1872: 1/2, 1873: 1/2, 1874: 1/2, 1881: 2/6, 1883: 1/2, 1884: 2/6, 1901: 1/2, 1903: 1/2, 1905: 1/2, 1910: 1/2, 1951: 1/2, 1953: 1/2, 1954: 2/6, 1955: 1/2, 1956: 4/4, 1958: 1/2, 1973: 1/2, 1986: 1/2, 1987: 1/2, 1990: 2/6, 1991: 1/2, 1993: 1/2, 1997: 1/2, 1998: 1/2, 1999: 4/6, 2000: 2/2, 2020: 1/2, 2022: 1/2, 2023: 2/6, 2025: 2/4, 2027: 1/2, 2030: 1/2, 2043: 1/2, 2072: 2/4, 2073: 3/8, 2074: 1/2, 2075: 2/2, 2079: 1/2, 2084: 1/2, 2085: 1/2, 2086: 1/2, 2112: 1/2, 2114: 1/2, 2117: 1/2, 2121: 1/2, 2122: 2/2, 2126: 1/8, 2128: 1/2, 2136: 1/2, 2140: 1/2, 2141: 1/4, 2147: 1/2, 2150: 1/2, 2152: 1/2, 2170: 1/2, 2171: 1/2, 2174: 1/2, 2177: 1/4, 2183: 1/2, 2184: 2/2, 2208: 2/2, 2211: 2/2, 2214: 2/2, 2217: 4/4, 2219: 2/2, 2222: 2/2, 2227: 4/4, 2228: 2/2, 2229: 2/2, 2235: 2/2, 2236: 2/2, 2242: 2/2, 2243: 6/6, 2244: 2/2, 2246: 2/2, 2248: 4/4, 2252: 2/2, 2257: 2/2, 2262: 2/2, 2263: 6/6, 2264: 2/2, 2266: 2/2, 2268: 4/4, 2272: 2/2, 2277: 2/2, 2310: 1/2, 2311: 1/2, 2325: 1/2, 2329: 1/4, 2335: 2/6, 2341: 1/8, 2354: 1/4, 2355: 2/10, 2356: 1/2, 2362: 1/2, 2373: 1/2, 2399: 2/4, 2403: 5/8, 2406: 1/2, 2418: 5/8, 2425: 4/6, 2426: 2/2, 2427: 2/2, 2430: 2/2, 2434: 3/8, 2435: 2/2, 2437: 2/2, 2439: 3/8, 2440: 2/2, 2441: 2/2, 2445: 1/2, 2446: 1/2, 2448: 1/8, 2454: 2/6, 2455: 1/2, 2456: 4/4, 2480: 1/2, 2492: 4/6, 2493: 2/2, 2498: 1/4, 2499: 1/2, 2501: 1/6, 2505: 4/6, 2506: 2/2, 2510: 1/2, 2511: 1/2, 2512: 1/2, 2514: 2/4, 2515: 1/2, 2532: 4/6, 2533: 2/2, 2538: 2/10, 2544: 2/10, 2575: 1/2, 2577: 2/4, 2581: 6/8, 2583: 6/6, 2585: 2/2, 2588: 2/2, 2590: 6/6, 2597: 1/2, 2599: 4/4, 2605: 1/2, 2607: 1/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 413-505 | `tesseract::dot_of_i(tesseract::BLOBNBOX*, tesseract::BLOBNBOX*, tesseract::TO_ROW*)` |
| 507-555 | `tesseract::vigorous_noise_removal(tesseract::TO_BLOCK*)` |
| 2196-2279 | `tesseract::linear_spline_baseline(tesseract::TO_ROW*, int&, int*)` |

### `src/textord/makerow.h`

Lines: 13/13 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/textord/oldbasel.cpp`

Lines: 417/743 (56.1%).

Unexecuted branches (line: unhit/total): 84: 1/2, 85: 1/2, 88: 2/6, 90: 1/2, 92: 1/2, 98: 1/2, 99: 1/2, 100: 2/2, 105: 1/2, 121: 1/2, 123: 1/2, 130: 1/2, 132: 1/4, 134: 1/2, 138: 1/2, 140: 3/6, 142: 2/2, 145: 2/2, 149: 1/2, 171: 1/2, 174: 6/6, 175: 4/4, 180: 6/6, 181: 4/4, 185: 2/2, 186: 2/2, 188: 4/4, 189: 2/2, 191: 2/2, 192: 2/2, 193: 2/2, 194: 2/2, 195: 2/2, 203: 1/2, 236: 2/2, 238: 2/2, 246: 2/2, 253: 8/8, 258: 2/2, 266: 8/8, 273: 2/2, 279: 2/2, 282: 2/2, 284: 2/2, 285: 2/2, 290: 2/2, 291: 2/2, 302: 2/2, 306: 2/2, 307: 2/2, 308: 2/2, 343: 1/2, 345: 1/2, 347: 1/2, 349: 1/2, 351: 1/2, 353: 1/2, 361: 1/2, 362: 2/2, 366: 1/2, 368: 1/2, 377: 1/2, 381: 1/2, 385: 1/2, 386: 1/4, 387: 1/4, 389: 1/2, 396: 1/2, 399: 1/2, 400: 2/2, 401: 1/2, 402: 2/2, 405: 1/2, 424: 1/2, 429: 1/2, 431: 2/4, 439: 1/2, 440: 1/4, 441: 2/4, 443: 1/8, 444: 1/4, 448: 2/8, 449: 2/6, 461: 1/4, 468: 1/2, 470: 1/2, 512: 1/2, 515: 1/2, 516: 1/2, 520: 2/2, 528: 2/2, 530: 2/2, 535: 2/2, 536: 2/2, 537: 2/2, 540: 2/2, 542: 8/8, 548: 6/6, 550: 4/4, 551: 2/2, 558: 2/2, 561: 2/2, 564: 2/2, 575: 2/2, 577: 2/2, 578: 4/4, 580: 4/4, 581: 2/2, 588: 4/4, 590: 4/4, 600: 2/2, 604: 1/2, 606: 1/2, 607: 1/2, 632: 1/2, 642: 1/2, 645: 1/2, 651: 1/2, 652: 1/2, 653: 2/2, 655: 2/2, 656: 2/2, 657: 2/2, 659: 2/2, 660: 2/2, 694: 1/2, 702: 1/2, 703: 2/2, 707: 1/2, 720: 1/2, 721: 2/2, 725: 1/2, 736: 1/2, 737: 1/2, 767: 1/2, 779: 1/2, 783: 1/2, 785: 1/2, 788: 1/2, 789: 2/2, 794: 1/6, 803: 1/2, 804: 2/2, 819: 1/2, 820: 2/2, 829: 1/2, 830: 2/2, 930: 1/2, 963: 1/2, 1021: 1/2, 1028: 1/4, 1059: 1/2, 1063: 1/2, 1069: 1/2, 1073: 1/2, 1076: 1/6, 1078: 1/2, 1083: 2/6, 1093: 4/6, 1095: 2/2, 1119: 1/2, 1122: 2/2, 1175: 1/2, 1176: 2/2, 1191: 1/2, 1195: 1/2, 1202: 1/2, 1209: 1/2, 1212: 1/2, 1222: 1/2, 1296: 1/2, 1352: 2/2, 1362: 2/2, 1363: 2/2, 1366: 2/2, 1367: 6/6, 1368: 2/2, 1371: 2/2, 1372: 2/2, 1373: 2/2, 1374: 2/2, 1382: 2/2, 1387: 2/2, 1389: 2/2, 1391: 2/2, 1394: 2/2, 1399: 2/2, 1405: 2/2, 1410: 2/2, 1431: 2/2, 1443: 2/2, 1448: 2/2, 1450: 2/2, 1452: 4/4, 1454: 4/4, 1455: 6/6, 1456: 2/2, 1457: 2/2, 1458: 2/2, 1461: 6/6, 1471: 6/6, 1475: 2/2, 1476: 2/2, 1479: 2/2, 1480: 2/2, 1481: 2/2, 1483: 2/2, 1485: 2/2, 1487: 2/2, 1488: 2/2, 1490: 6/6, 1491: 2/2, 1494: 2/2, 1520: 2/2, 1522: 2/2, 1524: 2/2, 1525: 2/2, 1526: 6/6, 1527: 2/2, 1535: 2/2, 1560: 2/2, 1561: 2/2, 1563: 8/8, 1564: 2/2, 1565: 2/2, 1567: 4/4, 1575: 2/2, 1576: 4/4, 1577: 2/2, 1578: 2/2, 1580: 6/6, 1582: 2/2, 1589: 2/2, 1599: 2/2, 1600: 4/4, 1601: 2/2, 1602: 2/2, 1604: 6/6, 1606: 2/2, 1613: 2/2, 1628: 2/2, 1630: 4/4, 1631: 2/2, 1637: 2/2, 1641: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 218-317 | `tesseract::Textord::correlate_with_stats(tesseract::TO_ROW**, int, tesseract::TO_BLOCK*)` |
| 1342-1413 | `tesseract::old_first_xheight(tesseract::TO_ROW*, tesseract::TBOX*, int, int, tesseract::QSPLINE*, float)` |
| 1423-1497 | `tesseract::make_first_xheight(tesseract::TO_ROW*, tesseract::TBOX*, int, int, int, tesseract::QSPLINE*)` |
| 1509-1540 | `tesseract::find_top_modes(tesseract::STATS*, int, int*, int)` |
| 1548-1644 | `tesseract::pick_x_height(tesseract::TO_ROW*, int*, int*, int*, tesseract::STATS*, int)` |

### `src/textord/pithsync.cpp`

Lines: 207/353 (58.6%).

Unexecuted branches (line: unhit/total): 54: 1/2, 126: 1/2, 149: 1/2, 152: 1/4, 154: 1/2, 155: 1/2, 158: 2/2, 224: 2/2, 226: 2/2, 233: 2/2, 237: 2/2, 249: 2/2, 252: 4/4, 254: 2/2, 257: 2/2, 321: 1/2, 322: 1/2, 329: 1/2, 332: 1/2, 336: 1/2, 345: 1/6, 349: 1/6, 352: 3/4, 353: 1/2, 354: 1/2, 359: 2/2, 360: 2/2, 364: 2/2, 371: 2/2, 372: 2/2, 374: 2/2, 375: 6/6, 377: 2/2, 382: 2/2, 384: 2/2, 386: 2/2, 388: 6/6, 390: 2/2, 393: 2/2, 395: 4/4, 396: 2/2, 412: 2/2, 413: 2/2, 418: 2/2, 419: 4/4, 420: 4/4, 427: 8/8, 435: 4/4, 439: 6/6, 440: 2/2, 441: 2/2, 449: 6/6, 452: 2/2, 456: 6/6, 457: 2/2, 459: 2/2, 460: 2/2, 463: 2/2, 464: 2/2, 512: 1/2, 515: 1/2, 518: 1/2, 524: 1/6, 528: 1/6, 533: 1/2, 535: 1/2, 548: 2/4, 558: 2/4, 583: 1/4, 590: 1/4, 606: 5/8, 607: 2/2, 650: 3/4, 671: 4/6, 672: 1/2, 675: 1/2, 678: 1/2, 679: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 199-281 | `tesseract::FPCUTPT::assign_cheap(tesseract::FPCUTPT*, int, int, bool, bool, short, tesseract::STATS*, float, short, short)` |

### `src/textord/pithsync.h`

Lines: 14/14 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/textord/pitsync1.cpp`

Lines: 12/200 (6.0%).

Unexecuted branches (line: unhit/total): 94: 2/2, 102: 6/6, 104: 2/2, 108: 6/6, 116: 2/2, 125: 2/2, 167: 2/2, 168: 2/2, 169: 2/2, 171: 2/2, 174: 2/2, 180: 2/2, 183: 2/2, 187: 2/2, 194: 2/2, 195: 2/2, 206: 2/2, 207: 2/2, 208: 2/2, 209: 6/6, 211: 2/2, 214: 2/2, 220: 2/2, 224: 2/2, 225: 2/2, 228: 6/6, 230: 2/2, 235: 2/2, 236: 4/4, 237: 8/8, 240: 2/2, 242: 4/4, 243: 8/8, 244: 2/2, 245: 2/2, 247: 6/6, 250: 6/6, 251: 4/4, 257: 6/6, 260: 6/6, 262: 2/2, 263: 2/2, 264: 2/2, 266: 2/2, 273: 6/6, 278: 2/2, 281: 2/2, 282: 2/2, 285: 2/2, 288: 2/2, 291: 8/8, 292: 2/2, 295: 2/2, 302: 2/2, 304: 2/2, 305: 4/4, 307: 6/6, 309: 2/2, 323: 8/8, 324: 2/2, 327: 2/2, 329: 2/2, 334: 4/4, 335: 4/4, 336: 2/2, 339: 2/2, 340: 2/2, 343: 2/2, 369: 2/2, 371: 2/2, 374: 6/6, 376: 2/2, 381: 2/2, 387: 2/2, 388: 2/2, 389: 2/2, 392: 2/2, 395: 6/6, 396: 2/2, 397: 4/4, 398: 2/2, 400: 2/2, 404: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 57-69 | `tesseract::FPSEGPT::FPSEGPT(int)` |
| 77-128 | `tesseract::FPSEGPT::FPSEGPT(int, bool, short, short, short, short, tesseract::FPSEGPT_LIST*)` |
| 138-345 | `tesseract::check_pitch_sync(tesseract::BLOBNBOX_IT*, short, short, short, tesseract::STATS*, tesseract::FPSEGPT_LIST*)` |
| 353-407 | `tesseract::make_illegal_segment(tesseract::FPSEGPT_LIST*, tesseract::TBOX, tesseract::BLOBNBOX_IT, short, short, short, tesseract::FPSEGPT_LIST*)` |

### `src/textord/pitsync1.h`

Lines: 8/12 (66.7%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 52-54 | `tesseract::FPSEGPT::cost_function()` |
| 61-63 | `tesseract::FPSEGPT::previous()` |

### `src/textord/scanedg.cpp`

Lines: 144/168 (85.7%).

Unexecuted branches (line: unhit/total): 66: 1/2, 68: 1/2, 69: 1/2, 70: 1/2, 72: 2/4, 76: 3/4, 77: 3/4, 78: 3/4, 79: 3/4, 85: 1/2, 90: 1/6, 92: 1/2, 96: 1/2, 100: 1/2, 122: 1/2, 124: 1/2, 125: 2/2, 126: 2/2, 127: 2/2, 128: 2/2, 132: 2/2, 133: 8/8, 143: 2/2, 149: 1/2, 150: 1/2, 153: 1/2, 193: 1/2, 197: 1/2, 202: 1/2, 205: 1/2, 206: 1/2, 207: 1/2, 209: 1/2, 210: 1/2, 217: 1/2, 221: 1/2, 227: 1/2, 229: 2/2, 230: 2/2, 234: 2/2, 236: 1/2, 238: 2/2, 276: 1/6, 350: 1/2, 383: 1/2

Unexecuted functions:

None.

### `src/textord/sortflts.cpp`

Lines: 20/20 (100.0%).

Unexecuted branches (line: unhit/total): 30: 3/4, 55: 1/2, 56: 1/2, 58: 1/2

Unexecuted functions:

None.

### `src/textord/sortflts.h`

Lines: 8/8 (100.0%).

Unexecuted branches (line: unhit/total): 47: 1/2, 48: 1/2

Unexecuted functions:

None.

### `src/textord/strokewidth.cpp`

Lines: 739/1098 (67.3%).

Unexecuted branches (line: unhit/total): 123: 1/2, 150: 1/2, 151: 1/2, 152: 2/6, 153: 1/2, 155: 1/2, 167: 4/6, 180: 1/2, 181: 1/2, 182: 1/2, 183: 1/2, 184: 2/6, 187: 2/4, 196: 1/2, 201: 1/2, 204: 1/2, 223: 1/2, 225: 1/2, 227: 1/2, 228: 2/2, 232: 1/6, 234: 1/2, 235: 1/2, 241: 1/2, 242: 1/2, 243: 1/2, 247: 1/2, 248: 1/2, 249: 1/2, 258: 1/2, 265: 1/2, 268: 1/2, 270: 1/2, 272: 2/4, 273: 2/2, 274: 2/2, 275: 2/2, 276: 2/2, 277: 2/2, 284: 1/2, 289: 1/2, 290: 1/4, 292: 2/6, 297: 1/2, 300: 1/2, 302: 1/2, 305: 1/2, 306: 1/4, 311: 1/4, 312: 1/2, 315: 1/2, 316: 2/2, 317: 2/2, 319: 1/4, 328: 1/2, 363: 1/2, 383: 1/2, 407: 2/2, 409: 2/2, 410: 2/2, 413: 4/4, 415: 6/6, 416: 2/2, 417: 2/2, 418: 2/2, 420: 2/2, 421: 2/2, 423: 2/2, 424: 2/2, 426: 2/2, 427: 2/2, 430: 2/2, 431: 2/2, 453: 1/2, 454: 1/2, 455: 1/2, 458: 1/2, 459: 1/4, 460: 1/2, 462: 1/2, 463: 1/2, 464: 1/4, 470: 4/6, 474: 1/2, 478: 1/2, 480: 2/4, 483: 1/2, 494: 1/2, 495: 1/2, 496: 2/6, 498: 1/2, 503: 2/4, 509: 1/2, 510: 2/6, 512: 3/6, 513: 4/4, 520: 1/2, 535: 2/2, 539: 4/4, 542: 4/4, 544: 2/2, 547: 2/2, 548: 2/2, 550: 4/4, 555: 2/2, 556: 2/2, 573: 2/2, 574: 2/2, 575: 6/6, 577: 2/2, 578: 2/2, 579: 4/4, 580: 2/2, 583: 2/2, 593: 2/2, 597: 2/2, 599: 6/6, 601: 6/6, 605: 2/2, 606: 2/2, 607: 2/2, 608: 2/2, 612: 2/2, 613: 2/2, 617: 8/8, 618: 6/6, 619: 2/2, 620: 2/2, 621: 2/2, 626: 2/2, 627: 2/2, 628: 2/2, 633: 2/2, 634: 2/2, 637: 4/4, 641: 2/2, 642: 2/2, 643: 2/2, 644: 2/2, 652: 2/2, 654: 2/2, 656: 2/2, 659: 2/2, 660: 6/6, 661: 2/2, 664: 2/2, 666: 2/2, 667: 2/2, 668: 2/2, 671: 2/2, 674: 6/6, 676: 6/6, 682: 2/2, 693: 2/2, 694: 2/2, 696: 2/2, 697: 2/2, 698: 2/2, 699: 2/2, 701: 10/10, 702: 4/4, 704: 4/4, 705: 2/2, 708: 4/4, 709: 2/2, 712: 2/2, 730: 2/2, 736: 2/2, 737: 2/2, 739: 4/4, 740: 2/2, 745: 4/4, 747: 2/2, 748: 2/2, 749: 2/2, 750: 2/2, 751: 2/2, 754: 2/2, 755: 2/2, 759: 4/4, 761: 2/2, 762: 2/2, 763: 2/2, 764: 2/2, 765: 2/2, 771: 4/4, 773: 2/2, 774: 8/8, 777: 4/4, 779: 2/2, 780: 8/8, 785: 8/8, 790: 2/2, 791: 2/2, 795: 2/2, 796: 2/2, 797: 2/2, 799: 2/2, 800: 2/2, 801: 2/2, 802: 2/2, 807: 2/2, 817: 1/2, 820: 1/2, 821: 1/4, 822: 1/2, 825: 1/2, 826: 1/4, 827: 1/2, 830: 1/2, 831: 1/4, 832: 1/2, 839: 1/2, 849: 1/2, 850: 1/4, 851: 1/2, 854: 1/2, 855: 1/4, 856: 1/2, 859: 1/2, 860: 1/4, 861: 1/2, 881: 1/4, 885: 2/2, 898: 1/2, 899: 1/2, 900: 2/2, 901: 2/2, 931: 2/6, 948: 1/2, 949: 1/2, 954: 1/4, 963: 1/2, 964: 2/2, 965: 2/2, 970: 1/2, 971: 1/2, 979: 1/8, 980: 1/8, 981: 1/6, 982: 1/2, 983: 2/2, 998: 3/12, 999: 1/2, 1005: 1/2, 1006: 2/2, 1014: 3/12, 1015: 1/2, 1021: 1/2, 1022: 2/2, 1029: 1/2, 1030: 2/2, 1035: 1/2, 1036: 2/2, 1041: 2/8, 1044: 1/4, 1052: 1/2, 1053: 2/2, 1108: 1/2, 1112: 1/2, 1113: 1/2, 1114: 2/2, 1116: 2/8, 1119: 1/2, 1120: 2/2, 1125: 1/2, 1126: 2/2, 1129: 1/2, 1130: 2/2, 1133: 1/2, 1134: 2/2, 1143: 1/4, 1147: 1/2, 1148: 1/2, 1149: 2/2, 1150: 2/2, 1153: 1/2, 1157: 1/2, 1158: 1/2, 1159: 2/2, 1160: 2/2, 1181: 1/2, 1199: 1/6, 1200: 1/4, 1202: 2/6, 1208: 2/6, 1219: 1/2, 1220: 2/10, 1239: 1/2, 1243: 1/2, 1244: 2/4, 1246: 2/2, 1247: 2/2, 1249: 1/6, 1253: 1/6, 1258: 1/2, 1282: 1/2, 1284: 1/2, 1285: 1/2, 1294: 1/2, 1295: 1/2, 1296: 1/2, 1297: 1/2, 1298: 1/4, 1301: 1/4, 1304: 1/2, 1305: 1/2, 1306: 1/2, 1307: 3/6, 1308: 2/4, 1318: 1/2, 1319: 1/2, 1320: 1/2, 1321: 1/4, 1324: 1/4, 1328: 2/4, 1348: 1/2, 1352: 1/2, 1354: 1/4, 1355: 2/4, 1363: 2/2, 1364: 2/2, 1365: 2/2, 1366: 6/6, 1369: 6/6, 1374: 2/2, 1375: 2/2, 1376: 2/2, 1379: 2/2, 1380: 4/4, 1383: 2/2, 1384: 2/2, 1387: 1/2, 1388: 1/2, 1413: 1/2, 1415: 1/2, 1416: 1/4, 1423: 4/6, 1424: 1/2, 1426: 1/2, 1430: 1/2, 1431: 2/2, 1434: 1/2, 1445: 1/8, 1459: 1/2, 1461: 1/2, 1462: 1/4, 1467: 4/6, 1468: 1/2, 1470: 1/2, 1475: 1/2, 1478: 1/2, 1490: 4/4, 1492: 2/2, 1494: 2/2, 1496: 2/2, 1503: 2/2, 1505: 2/2, 1509: 4/4, 1510: 2/2, 1514: 6/6, 1515: 4/4, 1516: 16/16, 1517: 8/8, 1520: 2/2, 1521: 6/6, 1526: 2/2, 1531: 2/2, 1548: 1/2, 1549: 2/4, 1550: 6/8, 1551: 4/4, 1554: 8/8, 1562: 2/2, 1563: 2/2, 1574: 1/2, 1575: 1/2, 1576: 1/2, 1579: 1/2, 1580: 2/6, 1582: 3/10, 1584: 1/2, 1587: 1/2, 1588: 2/6, 1591: 2/4, 1595: 1/8, 1597: 1/2, 1598: 1/2, 1599: 2/4, 1600: 1/10, 1606: 1/2, 1608: 1/8, 1623: 1/2, 1626: 1/2, 1630: 2/4, 1631: 1/2, 1632: 1/2, 1634: 2/4, 1636: 2/2, 1637: 2/2, 1640: 1/2, 1641: 2/2, 1652: 1/6, 1656: 1/2, 1657: 1/2, 1658: 2/2, 1659: 2/2, 1664: 1/2, 1665: 1/2, 1688: 1/2, 1691: 1/2, 1693: 1/4, 1694: 1/8, 1699: 1/8, 1701: 1/2, 1702: 2/2, 1703: 2/2, 1707: 1/4, 1708: 1/2, 1709: 2/2, 1710: 2/2, 1714: 1/2, 1715: 1/2, 1716: 1/2, 1717: 1/2, 1718: 2/2, 1721: 1/2, 1722: 2/2, 1723: 2/2, 1728: 1/2, 1729: 2/2, 1730: 2/2, 1732: 1/2, 1733: 1/2, 1734: 1/2, 1735: 1/2, 1740: 1/2, 1741: 2/2, 1742: 2/2, 1744: 1/2, 1745: 2/2, 1746: 2/2, 1748: 1/4, 1750: 1/2, 1751: 2/2, 1752: 2/2, 1756: 1/2, 1757: 2/2, 1758: 2/2, 1760: 1/2, 1761: 2/2, 1762: 2/2, 1766: 1/4, 1769: 1/2, 1770: 2/2, 1771: 2/2, 1772: 2/2, 1777: 1/8, 1778: 2/4, 1781: 1/2, 1782: 2/2, 1783: 2/2, 1784: 2/2, 1788: 1/2, 1789: 2/2, 1790: 2/2, 1791: 2/2, 1792: 2/2, 1794: 4/4, 1795: 2/2, 1817: 1/2, 1820: 1/4, 1831: 1/2, 1832: 1/2, 1834: 1/4, 1836: 1/4, 1855: 1/2, 1856: 2/6, 1862: 2/10, 1866: 1/2, 1867: 1/2, 1871: 1/2, 1884: 1/2, 1885: 4/6, 1888: 2/2, 1892: 2/2, 1899: 1/2, 1904: 1/2, 1906: 1/2, 1907: 1/4, 1912: 1/2, 1913: 1/2, 1919: 1/2, 1920: 1/2, 1927: 1/2, 1938: 1/2, 1939: 1/2, 1941: 6/6, 1942: 2/2, 1944: 2/2, 1945: 2/2, 1947: 2/2, 1951: 4/6, 1953: 1/2, 1954: 1/2, 1963: 1/2, 1965: 1/2, 1966: 1/2, 1968: 2/6, 1969: 4/4, 1971: 2/4, 1973: 1/2, 1974: 1/2, 1975: 1/2, 1982: 4/8, 1983: 1/2, 2002: 2/4, 2003: 2/4, 2009: 1/4, 2010: 1/2, 2013: 1/8, 2014: 2/4, 2015: 1/2, 2016: 4/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 397-403 | `tesseract::PrintBoxWidths(tesseract::BLOBNBOX*)` |
| 406-441 | `tesseract::StrokeWidth::HandleClick(int, int)` |
| 533-569 | `tesseract::StrokeWidth::MarkLeaderNeighbours(tesseract::ColPartition const*, tesseract::LeftOrRight)` |
| 572-584 | `tesseract::UpperQuartileCJKSize(int, tesseract::BLOBNBOX_LIST*)` |
| 591-684 | `tesseract::StrokeWidth::FixBrokenCJK(tesseract::TO_BLOCK*)` |
| 691-717 | `tesseract::AcceptableCJKMerge(tesseract::TBOX const&, tesseract::TBOX const&, bool, int, int, int*, int*)` |
| 723-807 | `tesseract::StrokeWidth::AccumulateOverlaps(tesseract::BLOBNBOX const*, bool, int, int, tesseract::TBOX*, tesseract::BLOBNBOX_CLIST*)` |
| 1488-1534 | `tesseract::InRowOfSimilarBlobs(tesseract::BlobGrid*, tesseract::BLOBNBOX const*)` |

### `src/textord/strokewidth.h`

Lines: 8/8 (100.0%).

Unexecuted branches (line: unhit/total): 282: 1/4

Unexecuted functions:

None.

### `src/textord/tabfind.cpp`

Lines: 682/790 (86.3%).

Unexecuted branches (line: unhit/total): 70: 1/2, 72: 1/2, 73: 1/2, 75: 2/4, 91: 1/2, 94: 2/6, 97: 2/4, 103: 1/2, 104: 2/2, 116: 1/2, 117: 1/2, 118: 1/2, 119: 1/2, 120: 1/2, 123: 1/2, 138: 1/2, 139: 2/6, 142: 1/2, 143: 1/2, 144: 1/2, 145: 1/2, 162: 1/2, 163: 1/2, 167: 1/4, 172: 5/12, 176: 4/6, 221: 1/2, 237: 1/2, 244: 1/2, 254: 1/2, 262: 1/2, 303: 1/4, 311: 1/2, 313: 1/8, 314: 1/2, 316: 1/8, 317: 1/2, 326: 2/10, 327: 4/4, 328: 1/4, 338: 1/10, 341: 1/2, 342: 2/4, 348: 1/4, 356: 1/2, 358: 1/8, 359: 1/2, 361: 1/8, 362: 1/2, 371: 2/10, 372: 4/4, 373: 1/4, 383: 1/10, 386: 1/2, 387: 2/4, 395: 1/2, 396: 2/6, 431: 1/2, 463: 1/2, 464: 1/2, 466: 4/6, 468: 2/2, 469: 4/4, 473: 1/2, 474: 2/2, 482: 1/2, 565: 1/2, 566: 1/2, 568: 1/4, 569: 1/4, 572: 1/2, 575: 1/2, 581: 1/2, 582: 1/2, 600: 1/2, 610: 1/2, 611: 1/2, 612: 1/2, 613: 2/2, 618: 1/2, 628: 1/2, 656: 1/2, 662: 1/2, 670: 1/4, 677: 1/2, 678: 2/2, 682: 2/4, 683: 3/6, 689: 1/2, 690: 2/2, 700: 1/2, 701: 2/2, 711: 1/2, 712: 2/2, 723: 1/2, 724: 2/2, 728: 1/2, 729: 2/2, 739: 1/2, 740: 2/2, 750: 1/2, 751: 2/2, 762: 1/2, 763: 2/2, 773: 1/8, 780: 1/8, 785: 1/2, 786: 6/6, 789: 2/2, 792: 2/2, 803: 1/2, 812: 1/2, 818: 1/2, 819: 1/2, 821: 1/4, 823: 1/6, 840: 1/2, 842: 1/2, 849: 1/2, 860: 1/2, 861: 2/2, 866: 1/2, 868: 1/2, 870: 1/2, 872: 1/2, 875: 1/2, 876: 1/2, 878: 1/2, 884: 1/2, 892: 1/2, 896: 1/2, 913: 1/2, 915: 1/2, 917: 1/2, 925: 1/2, 945: 1/2, 946: 2/6, 948: 1/2, 949: 1/2, 950: 1/4, 951: 1/2, 952: 2/2, 954: 2/4, 955: 1/2, 956: 2/4, 957: 2/2, 974: 1/2, 975: 1/2, 981: 1/2, 982: 2/2, 985: 1/2, 987: 1/2, 999: 1/2, 1000: 1/2, 1002: 1/4, 1003: 1/2, 1004: 1/2, 1008: 1/2, 1010: 1/2, 1014: 1/2, 1024: 1/2, 1026: 1/2, 1030: 1/2, 1031: 2/6, 1034: 1/2, 1035: 1/6, 1049: 1/2, 1052: 1/2, 1054: 1/2, 1056: 1/6, 1059: 1/2, 1065: 1/2, 1069: 4/6, 1070: 1/2, 1071: 1/2, 1073: 2/2, 1082: 1/2, 1083: 2/2, 1085: 1/2, 1086: 1/2, 1088: 1/4, 1099: 1/2, 1102: 1/2, 1103: 1/2, 1104: 4/6, 1106: 2/2, 1107: 8/8, 1110: 2/2, 1111: 6/6, 1112: 2/2, 1116: 1/2, 1117: 6/6, 1120: 1/2, 1123: 2/2, 1134: 1/2, 1139: 1/2, 1141: 1/2, 1144: 1/4, 1145: 1/2, 1146: 2/2, 1147: 2/2, 1158: 1/6, 1159: 4/4, 1167: 1/2, 1168: 2/2, 1176: 1/2, 1177: 4/4, 1186: 1/2, 1187: 2/2, 1195: 1/2, 1196: 2/2, 1198: 1/2, 1199: 2/2, 1202: 2/4, 1203: 2/2, 1216: 1/2, 1219: 10/10, 1225: 4/4, 1230: 1/2, 1232: 2/2, 1237: 10/10, 1241: 2/2, 1246: 4/4, 1249: 2/2, 1264: 1/2, 1265: 1/2, 1266: 2/6, 1268: 2/8, 1269: 2/4, 1270: 1/2, 1272: 1/2, 1279: 1/2, 1280: 2/6, 1281: 1/2, 1289: 1/2, 1290: 1/2, 1293: 1/2, 1294: 1/2, 1295: 1/2, 1296: 1/2, 1297: 1/2, 1301: 1/2, 1302: 2/6, 1304: 1/2, 1306: 1/2, 1307: 2/6, 1309: 1/2, 1311: 1/2, 1313: 1/2, 1314: 1/2, 1315: 1/2, 1316: 1/2, 1317: 1/2, 1330: 1/2, 1332: 1/2, 1333: 2/4, 1334: 2/2, 1335: 2/2, 1336: 2/2, 1337: 2/2, 1339: 2/2, 1341: 2/2, 1346: 1/2, 1347: 1/2, 1351: 1/2, 1352: 4/6, 1354: 2/2, 1356: 1/2, 1357: 1/2, 1358: 1/2, 1359: 1/2, 1362: 1/2, 1363: 1/2, 1364: 1/2, 1372: 1/2, 1373: 1/2, 1383: 1/2, 1384: 1/2, 1388: 2/4, 1389: 2/2, 1390: 2/2, 1392: 2/2, 1394: 1/2, 1395: 1/2, 1397: 1/2, 1401: 1/2, 1417: 1/2, 1418: 2/6, 1420: 1/2, 1422: 2/6, 1427: 1/2, 1432: 2/6, 1439: 3/8, 1441: 2/8, 1444: 1/2, 1448: 2/6, 1450: 1/2, 1451: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 78-78 | `tesseract::TabFind::~TabFind()` |

### `src/textord/tabfind.h`

Lines: 4/4 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

None.

### `src/textord/tablefind.cpp`

Lines: 789/954 (82.7%).

Unexecuted branches (line: unhit/total): 156: 1/2, 156: 1/2, 164: 4/8, 195: 1/2, 198: 1/2, 200: 1/2, 202: 1/4, 204: 4/8, 207: 1/2, 210: 1/2, 215: 1/2, 221: 1/2, 226: 1/4, 229: 1/2, 230: 2/2, 231: 2/2, 234: 2/2, 235: 1/2, 236: 1/2, 239: 1/2, 240: 1/2, 241: 1/2, 242: 1/2, 243: 1/2, 248: 2/2, 249: 2/2, 254: 1/2, 255: 1/2, 263: 1/2, 280: 1/2, 285: 1/2, 287: 1/2, 290: 1/2, 294: 1/2, 299: 1/2, 305: 1/2, 317: 1/2, 318: 1/2, 322: 1/2, 323: 1/2, 325: 1/2, 327: 2/2, 339: 2/2, 340: 2/2, 341: 2/2, 356: 1/2, 371: 1/2, 394: 1/2, 398: 1/2, 402: 1/2, 406: 1/2, 410: 2/2, 411: 6/6, 414: 2/2, 436: 1/2, 439: 1/2, 444: 1/2, 451: 1/2, 467: 1/2, 469: 1/2, 509: 1/2, 527: 1/2, 530: 3/6, 533: 1/2, 541: 1/2, 542: 1/2, 544: 2/6, 549: 2/6, 552: 1/4, 555: 1/2, 557: 2/4, 563: 2/4, 573: 1/4, 574: 1/2, 575: 1/2, 590: 1/2, 591: 1/2, 593: 1/4, 597: 1/2, 598: 1/2, 612: 1/2, 613: 1/2, 615: 1/4, 617: 1/6, 626: 1/2, 628: 1/4, 630: 1/6, 640: 1/2, 653: 1/2, 672: 2/2, 674: 2/2, 680: 2/2, 681: 2/2, 687: 4/4, 688: 2/2, 692: 4/4, 695: 6/6, 699: 6/6, 714: 1/2, 715: 1/2, 716: 1/2, 718: 1/2, 720: 1/2, 722: 1/4, 735: 1/2, 737: 2/4, 738: 2/4, 741: 1/2, 742: 1/2, 746: 2/4, 747: 2/4, 748: 2/4, 771: 1/2, 772: 1/2, 774: 1/4, 779: 1/2, 784: 1/2, 843: 1/2, 844: 1/2, 846: 1/4, 863: 3/10, 873: 3/4, 876: 1/2, 878: 1/2, 934: 1/2, 964: 1/2, 975: 1/2, 979: 1/2, 981: 1/4, 984: 1/2, 988: 4/4, 991: 4/4, 995: 4/4, 1018: 1/2, 1019: 1/2, 1021: 1/4, 1034: 2/6, 1049: 1/2, 1064: 1/2, 1069: 1/6, 1070: 2/4, 1087: 1/2, 1088: 1/2, 1095: 1/2, 1110: 1/2, 1111: 1/2, 1113: 1/4, 1128: 1/2, 1131: 1/2, 1143: 1/2, 1144: 1/2, 1146: 1/4, 1147: 1/6, 1162: 1/2, 1164: 1/4, 1172: 1/8, 1181: 1/2, 1182: 2/6, 1187: 1/2, 1189: 1/2, 1191: 1/4, 1200: 1/4, 1201: 4/4, 1214: 1/2, 1215: 2/6, 1216: 1/2, 1217: 1/2, 1232: 1/2, 1236: 1/2, 1237: 1/2, 1239: 1/4, 1247: 1/2, 1251: 1/2, 1253: 1/2, 1258: 1/2, 1259: 1/2, 1261: 1/4, 1262: 1/2, 1270: 4/4, 1271: 2/2, 1273: 2/2, 1274: 2/2, 1275: 2/2, 1279: 2/2, 1283: 8/8, 1284: 2/2, 1287: 2/2, 1288: 2/2, 1289: 2/2, 1293: 1/2, 1295: 2/2, 1296: 2/2, 1297: 2/2, 1314: 1/2, 1316: 1/2, 1317: 1/2, 1319: 1/4, 1324: 4/6, 1325: 1/2, 1330: 1/2, 1331: 1/2, 1334: 2/4, 1340: 1/2, 1350: 1/2, 1355: 1/2, 1358: 1/2, 1367: 1/2, 1368: 1/2, 1371: 1/2, 1372: 1/2, 1374: 2/4, 1375: 3/4, 1377: 1/2, 1378: 1/4, 1386: 1/2, 1387: 2/6, 1390: 1/2, 1393: 1/2, 1405: 1/2, 1410: 1/2, 1411: 2/4, 1412: 4/6, 1413: 1/2, 1414: 1/2, 1419: 1/2, 1431: 1/2, 1432: 1/2, 1434: 1/4, 1441: 1/2, 1442: 1/2, 1445: 1/2, 1446: 1/2, 1448: 1/4, 1456: 2/4, 1457: 2/2, 1458: 2/2, 1459: 2/2, 1460: 2/2, 1466: 2/4, 1467: 1/2, 1470: 1/2, 1471: 1/2, 1472: 1/2, 1478: 1/2, 1479: 1/2, 1480: 1/2, 1491: 1/2, 1495: 1/2, 1497: 1/2, 1498: 1/2, 1500: 2/4, 1503: 1/6, 1504: 1/2, 1533: 1/2, 1534: 1/2, 1535: 1/2, 1537: 1/4, 1540: 1/2, 1544: 2/4, 1545: 4/6, 1546: 1/2, 1547: 1/2, 1549: 1/2, 1550: 1/2, 1555: 1/2, 1556: 1/2, 1558: 2/6, 1559: 1/2, 1560: 1/2, 1579: 1/2, 1580: 1/2, 1581: 1/2, 1594: 1/2, 1595: 1/2, 1597: 1/4, 1599: 1/2, 1605: 1/4, 1606: 1/2, 1618: 1/2, 1620: 1/2, 1622: 2/4, 1626: 2/2, 1632: 2/2, 1638: 4/4, 1639: 2/2, 1650: 2/2, 1654: 4/4, 1663: 2/2, 1674: 2/2, 1676: 2/2, 1678: 2/2, 1680: 2/2, 1682: 4/4, 1685: 4/4, 1689: 2/2, 1696: 6/6, 1702: 2/2, 1705: 2/2, 1712: 2/2, 1713: 2/2, 1720: 1/2, 1721: 1/2, 1725: 1/4, 1737: 1/6, 1748: 1/4, 1760: 2/4, 1761: 3/4, 1763: 2/4, 1766: 1/2, 1767: 1/2, 1769: 1/4, 1776: 1/2, 1778: 1/2, 1780: 1/4, 1784: 1/2, 1789: 1/4, 1793: 1/2, 1811: 1/2, 1817: 1/4, 1818: 1/2, 1819: 1/2, 1822: 1/2, 1891: 2/2, 1892: 2/2, 1893: 2/2, 1894: 2/2, 1895: 4/4, 1899: 2/2, 1901: 2/2, 1902: 2/2, 1904: 4/4, 1905: 2/2, 1910: 2/2, 1914: 2/2, 1920: 2/2, 1921: 2/2, 1922: 2/2, 1924: 2/2, 1931: 6/6, 1932: 4/4, 2040: 1/2, 2041: 1/2, 2044: 1/4, 2045: 1/2, 2052: 1/2, 2053: 1/2, 2055: 1/4, 2058: 1/2, 2059: 1/2, 2062: 1/4, 2070: 1/4, 2071: 1/2, 2072: 1/2, 2086: 1/2, 2090: 1/2, 2093: 1/2, 2095: 1/2, 2101: 1/2, 2102: 1/2, 2106: 1/2, 2107: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 380-382 | `tesseract::TableFinder::gridwidth() const` |
| 409-416 | `tesseract::TableFinder::InsertLeaderPartition(tesseract::ColPartition*)` |
| 669-710 | `tesseract::TableFinder::SetVerticalSpacing(tesseract::ColPartition*)` |
| 1648-1714 | `tesseract::TableFinder::HLineBelongsToTable(tesseract::ColPartition const&, tesseract::TBOX const&)` |
| 1879-1934 | `tesseract::TableFinder::RecognizeTables()` |
| 2121-2129 | `tesseract::ColSegment::BoxColor() const` |

### `src/textord/tablefind.h`

Lines: 13/16 (81.2%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 65-67 | `tesseract::ColSegment::set_bounding_box(tesseract::TBOX const&)` |

### `src/textord/tablerecog.cpp`

Lines: 0/555 (0.0%).

Unexecuted branches (line: unhit/total): 70: 2/2, 75: 2/2, 115: 2/2, 118: 2/2, 136: 2/2, 140: 2/2, 158: 2/2, 162: 2/2, 164: 2/2, 167: 4/4, 168: 2/2, 169: 2/2, 171: 2/2, 172: 2/2, 179: 6/6, 184: 2/2, 185: 2/2, 186: 2/2, 187: 2/2, 188: 2/2, 189: 2/2, 198: 2/2, 199: 2/2, 200: 2/2, 201: 2/2, 203: 2/2, 204: 2/2, 205: 2/2, 215: 2/2, 236: 2/2, 237: 6/6, 241: 2/2, 242: 6/6, 261: 8/8, 262: 8/8, 265: 2/2, 268: 2/2, 271: 4/4, 283: 2/2, 285: 2/2, 295: 6/6, 296: 6/6, 298: 6/6, 300: 2/2, 302: 2/2, 305: 4/4, 306: 2/2, 307: 4/4, 310: 2/2, 311: 2/2, 352: 4/4, 353: 2/2, 354: 4/4, 358: 2/2, 359: 4/4, 376: 6/6, 392: 2/2, 394: 2/2, 396: 4/4, 397: 2/2, 401: 4/4, 403: 2/2, 404: 2/2, 407: 6/6, 412: 2/2, 413: 2/2, 421: 2/2, 422: 6/6, 442: 2/2, 444: 2/2, 446: 4/4, 447: 2/2, 451: 4/4, 457: 4/4, 461: 2/2, 467: 2/2, 471: 2/2, 472: 2/2, 475: 6/6, 480: 2/2, 481: 2/2, 489: 2/2, 494: 6/6, 507: 2/2, 509: 2/2, 511: 2/2, 513: 2/2, 517: 2/2, 519: 2/2, 521: 4/4, 522: 6/6, 526: 2/2, 527: 2/2, 534: 2/2, 536: 2/2, 538: 4/4, 539: 6/6, 543: 2/2, 544: 2/2, 554: 2/2, 555: 2/2, 557: 4/4, 558: 6/6, 560: 4/4, 561: 6/6, 564: 2/2, 565: 2/2, 574: 2/2, 581: 2/2, 582: 4/4, 583: 2/2, 588: 4/4, 591: 4/4, 598: 2/2, 599: 4/4, 600: 2/2, 605: 4/4, 608: 4/4, 634: 2/2, 635: 2/2, 638: 2/2, 639: 2/2, 649: 2/2, 651: 2/2, 653: 4/4, 655: 2/2, 662: 4/4, 681: 2/2, 683: 2/2, 685: 4/4, 686: 2/2, 690: 6/6, 707: 2/2, 709: 2/2, 711: 4/4, 712: 2/2, 717: 6/6, 728: 2/2, 730: 2/2, 733: 4/4, 734: 2/2, 764: 4/4, 772: 2/2, 779: 2/2, 784: 2/2, 789: 4/4, 793: 4/4, 796: 2/2, 797: 2/2, 807: 2/2, 809: 2/2, 814: 4/4, 815: 2/2, 818: 2/2, 823: 4/4, 850: 2/2, 857: 2/2, 862: 2/2, 863: 2/2, 872: 2/2, 874: 2/2, 878: 4/4, 879: 2/2, 880: 2/2, 885: 2/2, 929: 2/2, 931: 2/2, 940: 2/2, 943: 4/4, 946: 2/2, 947: 6/6, 948: 4/4, 961: 2/2, 962: 2/2, 963: 8/8, 964: 8/8, 966: 2/2, 967: 2/2, 971: 2/2, 976: 2/2, 981: 2/2, 983: 2/2, 991: 2/2, 996: 2/2, 998: 4/4, 999: 2/2, 1000: 6/6, 1001: 4/4, 1002: 2/2, 1008: 2/2, 1009: 2/2, 1010: 8/8, 1011: 4/4, 1012: 4/4, 1014: 2/2, 1015: 2/2, 1019: 2/2, 1024: 2/2, 1029: 2/2, 1032: 2/2, 1038: 4/4, 1043: 2/2, 1044: 2/2, 1054: 2/2, 1056: 2/2, 1059: 4/4, 1060: 6/6, 1063: 4/4, 1068: 8/8, 1072: 8/8

Unexecuted functions:

| Lines | Function |
|---:|---|
| 69-82 | `tesseract::IsWeakTableRow(tesseract::StructuredTable*, int)` |
| 88-98 | `tesseract::StructuredTable::StructuredTable()` |
| 100-100 | `tesseract::StructuredTable::Init()` |
| 102-104 | `tesseract::StructuredTable::set_text_grid(tesseract::ColPartitionGrid*)` |
| 105-107 | `tesseract::StructuredTable::set_line_grid(tesseract::ColPartitionGrid*)` |
| 108-110 | `tesseract::StructuredTable::set_max_text_height(int)` |
| 111-113 | `tesseract::StructuredTable::is_lined() const` |
| 114-116 | `tesseract::StructuredTable::row_count() const` |
| 117-119 | `tesseract::StructuredTable::column_count() const` |
| 120-122 | `tesseract::StructuredTable::cell_count() const` |
| 123-125 | `tesseract::StructuredTable::set_bounding_box(tesseract::TBOX const&)` |
| 126-128 | `tesseract::StructuredTable::bounding_box() const` |
| 129-131 | `tesseract::StructuredTable::median_cell_height()` |
| 132-134 | `tesseract::StructuredTable::median_cell_width()` |
| 135-138 | `tesseract::StructuredTable::row_height(unsigned int) const` |
| 139-142 | `tesseract::StructuredTable::column_width(unsigned int) const` |
| 143-145 | `tesseract::StructuredTable::space_above() const` |
| 146-148 | `tesseract::StructuredTable::space_below() const` |
| 157-207 | `tesseract::StructuredTable::FindLinedStructure()` |
| 210-227 | `tesseract::StructuredTable::FindWhitespacedStructure()` |
| 234-247 | `tesseract::StructuredTable::DoesPartitionFit(tesseract::ColPartition const&) const` |
| 250-252 | `tesseract::StructuredTable::CountFilledCells()` |
| 253-255 | `tesseract::StructuredTable::CountFilledCellsInRow(int)` |
| 256-258 | `tesseract::StructuredTable::CountFilledCellsInColumn(int)` |
| 259-277 | `tesseract::StructuredTable::CountFilledCells(unsigned int, unsigned int, unsigned int, unsigned int)` |
| 282-290 | `tesseract::StructuredTable::VerifyRowFilled(int)` |
| 294-315 | `tesseract::StructuredTable::CalculateCellFilledPercentage(unsigned int, unsigned int)` |
| 336-346 | `tesseract::StructuredTable::ClearStructure()` |
| 350-364 | `tesseract::StructuredTable::VerifyLinedTableCells()` |
| 374-377 | `tesseract::StructuredTable::VerifyWhitespacedTable()` |
| 384-422 | `tesseract::StructuredTable::FindWhitespacedColumns()` |
| 429-494 | `tesseract::StructuredTable::FindWhitespacedRows()` |
| 496-503 | `tesseract::StructuredTable::CalculateMargins()` |
| 506-515 | `tesseract::StructuredTable::UpdateMargins(tesseract::ColPartitionGrid*)` |
| 516-532 | `tesseract::StructuredTable::FindVerticalMargin(tesseract::ColPartitionGrid*, int, bool) const` |
| 533-549 | `tesseract::StructuredTable::FindHorizontalMargin(tesseract::ColPartitionGrid*, int, bool) const` |
| 551-566 | `tesseract::StructuredTable::CalculateStats()` |
| 573-614 | `tesseract::StructuredTable::AbsorbNearbyLines()` |
| 630-669 | `tesseract::StructuredTable::FindCellSplitLocations(std::vector<int, std::allocator<int> > const&, std::vector<int, std::allocator<int> > const&, int, std::vector<int, std::allocator<int> >*)` |
| 673-695 | `tesseract::StructuredTable::CountVerticalIntersections(int)` |
| 699-722 | `tesseract::StructuredTable::CountHorizontalIntersections(int)` |
| 727-739 | `tesseract::StructuredTable::CountPartitions(tesseract::TBOX const&)` |
| 745-745 | `tesseract::TableRecognizer::Init()` |
| 747-749 | `tesseract::TableRecognizer::set_text_grid(tesseract::ColPartitionGrid*)` |
| 750-752 | `tesseract::TableRecognizer::set_line_grid(tesseract::ColPartitionGrid*)` |
| 753-755 | `tesseract::TableRecognizer::set_min_height(int)` |
| 756-758 | `tesseract::TableRecognizer::set_min_width(int)` |
| 759-761 | `tesseract::TableRecognizer::set_max_text_height(int)` |
| 763-786 | `tesseract::TableRecognizer::RecognizeTable(tesseract::TBOX const&)` |
| 788-798 | `tesseract::TableRecognizer::RecognizeLinedTable(tesseract::TBOX const&, tesseract::StructuredTable*)` |
| 806-825 | `tesseract::TableRecognizer::HasSignificantLines(tesseract::TBOX const&)` |
| 847-868 | `tesseract::TableRecognizer::FindLinesBoundingBox(tesseract::TBOX*)` |
| 870-890 | `tesseract::TableRecognizer::FindLinesBoundingBoxIteration(tesseract::TBOX*)` |
| 908-1045 | `tesseract::TableRecognizer::RecognizeWhitespacedTable(tesseract::TBOX const&, tesseract::StructuredTable*)` |
| 1053-1082 | `tesseract::TableRecognizer::NextHorizontalSplit(int, int, int, bool)` |

### `src/textord/tablerecog.h`

Lines: 0/1 (0.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 73-73 | `tesseract::StructuredTable::~StructuredTable()` |

### `src/textord/tabvector.cpp`

Lines: 384/575 (66.8%).

Unexecuted branches (line: unhit/total): 66: 4/6, 67: 1/2, 68: 1/2, 69: 1/2, 84: 1/2, 85: 2/2, 87: 1/2, 88: 1/2, 89: 1/2, 90: 2/2, 98: 1/2, 101: 1/2, 102: 1/2, 103: 2/2, 106: 2/6, 108: 1/2, 109: 2/2, 117: 1/2, 118: 1/2, 119: 1/2, 127: 1/2, 129: 1/2, 130: 2/6, 141: 1/2, 156: 1/2, 157: 1/4, 159: 1/2, 160: 2/2, 161: 2/2, 164: 1/2, 181: 3/4, 182: 1/2, 183: 2/2, 194: 3/6, 212: 2/2, 213: 2/2, 215: 2/2, 224: 2/2, 225: 2/2, 235: 4/4, 249: 2/2, 250: 2/2, 253: 6/6, 254: 2/2, 261: 2/2, 262: 2/2, 268: 2/2, 288: 2/8, 308: 1/2, 312: 2/4, 313: 2/2, 314: 2/2, 319: 1/4, 320: 1/2, 324: 2/4, 326: 2/2, 333: 1/4, 334: 1/2, 363: 1/2, 364: 2/6, 367: 3/8, 369: 1/4, 372: 1/2, 373: 2/2, 374: 2/2, 376: 2/4, 377: 1/2, 378: 2/2, 382: 4/6, 383: 2/2, 396: 1/4, 401: 1/2, 405: 1/2, 411: 1/6, 415: 1/2, 422: 2/4, 428: 1/2, 434: 1/2, 435: 1/2, 437: 2/4, 439: 1/2, 442: 2/2, 447: 2/2, 453: 2/2, 470: 1/2, 471: 1/2, 484: 1/2, 486: 1/2, 489: 1/2, 490: 1/2, 498: 3/6, 501: 1/2, 508: 1/2, 513: 2/2, 514: 2/2, 515: 2/2, 537: 2/2, 538: 2/2, 539: 2/2, 542: 2/2, 594: 3/6, 596: 2/2, 600: 1/2, 606: 1/2, 610: 1/2, 620: 1/2, 632: 2/4, 633: 2/2, 634: 2/2, 635: 2/2, 646: 1/2, 648: 1/2, 649: 2/2, 656: 1/2, 662: 1/2, 663: 1/2, 667: 1/2, 669: 2/2, 676: 1/2, 681: 1/2, 682: 2/2, 689: 1/2, 690: 2/2, 697: 1/2, 716: 1/2, 729: 1/2, 730: 2/2, 746: 1/2, 764: 1/2, 767: 1/2, 768: 2/2, 771: 1/2, 773: 1/2, 774: 2/2, 782: 1/2, 783: 2/2, 794: 1/2, 797: 2/2, 809: 1/2, 810: 1/2, 817: 1/2, 820: 1/2, 823: 1/2, 824: 1/2, 832: 1/2, 840: 1/2, 857: 1/4, 864: 1/2, 869: 1/2, 882: 2/2, 885: 2/2, 893: 2/2, 896: 2/2, 898: 2/2, 899: 2/2, 902: 2/2, 903: 2/2, 904: 2/2, 910: 2/2, 913: 2/2, 916: 2/2, 919: 2/2, 920: 2/2, 922: 8/8, 926: 10/10, 927: 2/2, 932: 2/2, 935: 2/2, 943: 8/8, 944: 2/2, 945: 6/6, 951: 2/2, 967: 1/2, 968: 1/2, 975: 1/2, 976: 1/2, 978: 2/2, 982: 2/2, 984: 2/2, 991: 2/2, 993: 2/2, 995: 2/2, 996: 2/2, 1000: 2/2, 1001: 2/2, 1004: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 205-227 | `tesseract::TabVector::TabVector(tesseract::TabVector const&, tesseract::TabAlignment, tesseract::ICOORD const&, tesseract::BLOBNBOX*)` |
| 234-243 | `tesseract::TabVector::ShallowCopy() const` |
| 247-269 | `tesseract::TabVector::ExtendToBox(tesseract::BLOBNBOX*)` |
| 512-520 | `tesseract::TabVector::IsAPartner(tesseract::TabVector const*)` |
| 527-533 | `tesseract::TabVector::Print(char const*)` |
| 536-544 | `tesseract::TabVector::Debug(char const*)` |
| 881-888 | `tesseract::TabVector::GetSinglePartner()` |
| 892-952 | `tesseract::TabVector::VerticalTextlinePartner()` |

### `src/textord/tabvector.h`

Lines: 66/82 (80.5%).

Unexecuted branches (line: unhit/total): 183: 1/2, 261: 2/2, 263: 2/2, 266: 2/2, 268: 2/2, 281: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 109-109 | `tesseract::TabVector::TabVector()` |
| 257-271 | `tesseract::TabVector::ReflectInYAxis()` |

### `src/textord/textlineprojection.cpp`

Lines: 362/375 (96.5%).

Unexecuted branches (line: unhit/total): 55: 1/2, 72: 1/2, 73: 2/4, 79: 1/2, 80: 1/2, 82: 1/2, 85: 1/2, 86: 1/2, 87: 1/2, 88: 1/2, 90: 1/2, 121: 1/2, 122: 1/2, 123: 2/6, 126: 1/2, 127: 1/8, 129: 2/4, 184: 1/2, 219: 2/4, 230: 2/4, 231: 1/2, 250: 1/2, 252: 1/2, 253: 1/2, 256: 1/2, 258: 1/2, 300: 1/2, 332: 1/2, 354: 1/2, 375: 1/4, 376: 1/2, 383: 1/2, 390: 1/2, 391: 1/2, 392: 2/2, 393: 2/2, 394: 2/2, 434: 1/2, 436: 1/2, 437: 1/2, 439: 1/2, 444: 1/2, 445: 2/2, 447: 2/2, 450: 1/4, 454: 3/4, 470: 1/2, 471: 1/2, 473: 1/2, 474: 1/2, 479: 1/2, 480: 1/2, 498: 1/2, 499: 1/2, 501: 1/2, 502: 1/2, 507: 1/2, 508: 1/2, 543: 1/2, 584: 1/2, 585: 3/6, 587: 1/2, 591: 1/2, 596: 1/2, 598: 1/2, 613: 1/2, 614: 1/4, 618: 1/2, 619: 1/4, 624: 1/2, 625: 1/4, 629: 1/2, 630: 1/4, 634: 1/2, 650: 1/2, 666: 1/2, 667: 2/6, 671: 1/2, 673: 1/2, 674: 1/2, 680: 1/2, 682: 1/2, 683: 1/4, 692: 1/2, 698: 1/2, 734: 1/2, 738: 1/2, 781: 1/2, 782: 1/2, 790: 1/2, 794: 1/2

Unexecuted functions:

None.

### `src/textord/textord.cpp`

Lines: 143/154 (92.9%).

Unexecuted branches (line: unhit/total): 44: 1/2, 45: 1/2, 49: 1/2, 51: 1/2, 55: 1/2, 56: 1/2, 57: 1/2, 58: 1/2, 59: 1/2, 60: 1/2, 61: 1/2, 63: 1/2, 64: 1/2, 65: 1/2, 67: 1/2, 69: 1/2, 70: 1/2, 72: 1/2, 74: 1/2, 75: 1/2, 76: 1/2, 77: 1/2, 78: 1/2, 80: 1/2, 82: 1/2, 84: 1/2, 86: 1/2, 87: 1/2, 91: 1/2, 92: 1/2, 93: 1/2, 94: 1/2, 96: 1/2, 97: 1/2, 98: 1/2, 100: 1/2, 102: 1/2, 104: 1/2, 105: 1/2, 106: 1/2, 107: 1/2, 108: 1/2, 109: 1/2, 110: 1/2, 111: 1/2, 113: 1/2, 115: 1/2, 117: 1/2, 119: 1/2, 120: 1/2, 121: 1/2, 123: 1/2, 125: 1/2, 127: 1/2, 129: 1/2, 131: 1/2, 133: 1/2, 135: 1/2, 137: 1/2, 139: 1/2, 143: 1/2, 144: 1/2, 145: 1/2, 146: 1/2, 147: 1/2, 148: 1/2, 150: 1/2, 152: 1/2, 154: 1/2, 155: 1/2, 157: 1/2, 158: 1/2, 160: 1/2, 161: 1/2, 162: 1/2, 164: 1/2, 166: 1/2, 168: 1/2, 169: 1/2, 171: 1/2, 172: 1/2, 173: 1/2, 185: 1/2, 186: 1/2, 192: 1/2, 197: 1/2, 200: 3/4, 201: 1/2, 204: 2/2, 205: 2/2, 209: 6/6, 211: 2/2, 219: 1/2, 224: 1/2, 227: 1/2, 231: 1/2, 232: 1/2, 234: 1/2, 238: 1/2, 244: 1/2, 248: 1/2, 249: 1/2, 252: 1/2, 253: 2/6, 254: 1/2, 267: 1/2, 273: 2/6, 279: 3/4, 288: 2/6, 289: 1/2, 290: 2/2

Unexecuted functions:

None.

### `src/textord/textord.h`

Lines: 12/18 (66.7%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 54-56 | `tesseract::WordWithBox::true_bounding_box() const` |
| 57-59 | `tesseract::WordWithBox::RejBlobs() const` |
| 60-62 | `tesseract::WordWithBox::word() const` |

### `src/textord/topitch.cpp`

Lines: 478/870 (54.9%).

Unexecuted branches (line: unhit/total): 60: 1/2, 79: 1/2, 93: 1/2, 95: 1/4, 97: 1/2, 98: 1/2, 101: 2/4, 103: 1/4, 105: 1/2, 106: 1/2, 111: 2/6, 118: 1/2, 120: 1/4, 122: 1/2, 123: 1/2, 151: 1/2, 161: 1/2, 162: 1/2, 164: 2/6, 170: 1/2, 171: 2/6, 182: 1/2, 184: 2/2, 186: 1/2, 188: 1/2, 196: 1/2, 198: 2/2, 200: 1/2, 202: 1/2, 214: 1/2, 226: 1/2, 227: 2/2, 229: 3/6, 230: 2/2, 234: 2/10, 235: 1/2, 236: 2/2, 243: 1/2, 244: 2/2, 245: 2/2, 247: 1/2, 248: 2/2, 249: 2/2, 250: 2/2, 251: 4/4, 252: 2/2, 254: 2/2, 259: 2/2, 267: 6/6, 270: 2/2, 276: 1/2, 292: 3/6, 293: 2/2, 304: 3/4, 305: 1/2, 312: 4/6, 331: 1/2, 334: 1/4, 336: 3/4, 337: 1/2, 339: 1/6, 340: 1/4, 342: 1/2, 352: 1/2, 374: 1/2, 386: 1/2, 393: 8/10, 398: 2/2, 400: 2/2, 407: 6/6, 409: 2/2, 410: 6/6, 413: 2/2, 414: 2/2, 417: 2/2, 420: 2/2, 423: 2/2, 428: 2/2, 431: 2/2, 433: 6/6, 435: 2/2, 436: 6/6, 438: 2/2, 440: 2/2, 441: 2/2, 446: 2/2, 453: 2/2, 455: 2/2, 458: 2/2, 463: 2/2, 483: 2/2, 507: 1/2, 509: 2/6, 511: 3/4, 512: 2/8, 513: 1/2, 521: 1/2, 523: 3/6, 524: 2/4, 525: 2/2, 526: 2/2, 532: 2/4, 562: 2/2, 564: 2/2, 565: 10/10, 566: 2/2, 568: 2/2, 569: 10/10, 570: 2/2, 572: 2/2, 587: 1/2, 589: 2/6, 591: 3/8, 639: 1/2, 640: 1/2, 645: 1/2, 647: 1/2, 648: 1/4, 653: 1/2, 657: 1/2, 666: 1/2, 669: 1/2, 671: 1/4, 672: 1/2, 676: 1/2, 679: 1/2, 680: 2/2, 681: 2/2, 682: 2/2, 684: 2/2, 686: 1/2, 695: 1/2, 696: 2/2, 711: 1/2, 712: 2/2, 726: 1/2, 727: 2/2, 734: 1/2, 735: 2/2, 742: 1/2, 746: 2/2, 749: 2/4, 778: 1/2, 780: 1/2, 788: 1/2, 793: 1/4, 799: 2/4, 800: 2/4, 801: 1/2, 803: 1/2, 804: 1/2, 805: 1/4, 809: 2/4, 810: 2/4, 811: 1/2, 812: 4/4, 817: 1/2, 818: 2/8, 821: 2/4, 822: 2/4, 823: 1/2, 824: 4/4, 829: 1/2, 832: 1/2, 833: 2/2, 835: 4/4, 837: 2/2, 841: 1/2, 842: 2/2, 847: 1/2, 848: 2/2, 853: 2/4, 854: 2/4, 855: 1/2, 858: 1/2, 859: 2/2, 869: 1/2, 870: 2/2, 871: 2/2, 872: 2/2, 873: 2/2, 874: 2/2, 880: 1/2, 886: 1/2, 888: 1/2, 917: 1/2, 920: 1/2, 921: 3/8, 927: 1/2, 930: 1/2, 931: 2/2, 932: 8/8, 933: 1/6, 934: 3/4, 939: 6/8, 940: 2/2, 951: 1/2, 953: 5/5, 969: 2/2, 996: 1/2, 1006: 1/2, 1007: 1/2, 1008: 1/2, 1016: 1/2, 1020: 1/10, 1022: 1/2, 1024: 1/2, 1025: 1/2, 1028: 2/2, 1032: 1/2, 1051: 1/2, 1052: 1/2, 1061: 1/4, 1092: 1/2, 1094: 1/2, 1095: 2/2, 1100: 1/2, 1104: 1/2, 1108: 1/2, 1109: 2/2, 1114: 1/2, 1115: 1/2, 1116: 2/2, 1123: 1/2, 1124: 1/2, 1125: 1/2, 1127: 1/2, 1136: 1/2, 1137: 1/2, 1138: 2/2, 1145: 1/2, 1146: 1/2, 1147: 1/2, 1149: 1/2, 1157: 1/2, 1158: 2/2, 1196: 6/6, 1199: 6/6, 1201: 2/2, 1202: 2/2, 1204: 2/2, 1205: 2/2, 1207: 2/2, 1213: 2/2, 1214: 2/2, 1215: 2/2, 1222: 2/2, 1223: 2/2, 1231: 6/6, 1237: 6/6, 1243: 2/2, 1246: 2/2, 1247: 2/2, 1250: 2/2, 1251: 2/2, 1280: 1/2, 1281: 1/2, 1282: 1/2, 1290: 1/2, 1294: 1/2, 1302: 1/2, 1303: 1/2, 1310: 2/2, 1320: 2/2, 1331: 2/2, 1334: 2/2, 1335: 2/2, 1340: 2/2, 1341: 8/8, 1343: 2/2, 1346: 2/2, 1349: 2/2, 1352: 2/2, 1353: 2/2, 1355: 2/2, 1356: 6/6, 1357: 2/2, 1358: 2/2, 1360: 2/2, 1366: 2/2, 1373: 2/2, 1374: 2/2, 1381: 6/6, 1384: 6/6, 1386: 6/6, 1387: 6/6, 1392: 6/6, 1395: 2/2, 1402: 2/2, 1404: 2/2, 1406: 2/2, 1414: 2/2, 1415: 4/4, 1416: 2/2, 1417: 2/2, 1441: 1/2, 1442: 1/2, 1446: 1/2, 1449: 1/2, 1454: 1/2, 1467: 1/2, 1469: 1/4, 1473: 1/2, 1474: 1/2, 1475: 2/2, 1477: 2/2, 1478: 6/6, 1479: 2/2, 1480: 2/2, 1482: 2/2, 1488: 2/2, 1495: 1/2, 1496: 2/6, 1500: 4/6, 1502: 1/4, 1506: 1/2, 1507: 1/2, 1528: 2/2, 1529: 2/2, 1530: 2/2, 1539: 2/2, 1546: 2/2, 1560: 2/2, 1563: 2/2, 1564: 2/2, 1569: 2/2, 1570: 8/8, 1573: 2/2, 1575: 2/2, 1576: 2/2, 1583: 2/2, 1585: 2/2, 1587: 2/2, 1595: 2/2, 1596: 4/4, 1597: 2/2, 1598: 2/2, 1599: 2/2, 1600: 2/2, 1607: 2/2, 1608: 2/2, 1618: 2/2, 1619: 2/2, 1620: 6/6, 1626: 2/2, 1631: 2/2, 1632: 2/2, 1634: 2/2, 1649: 1/2, 1650: 1/2, 1655: 1/2, 1656: 1/2, 1659: 2/6, 1661: 1/2, 1662: 1/2, 1665: 1/2, 1666: 2/2, 1668: 1/2, 1672: 2/2, 1674: 6/6, 1678: 2/2, 1679: 8/8, 1681: 2/2, 1686: 4/4, 1687: 6/6, 1688: 2/2, 1689: 2/2, 1690: 2/2, 1691: 4/4, 1693: 6/6, 1694: 2/2, 1695: 2/2, 1696: 2/2, 1698: 2/2, 1700: 4/4

Unexecuted functions:

| Lines | Function |
|---:|---|
| 550-573 | `tesseract::print_block_counts(tesseract::TO_BLOCK*, int)` |
| 1171-1255 | `tesseract::tune_row_pitch2(tesseract::TO_ROW*, tesseract::STATS*, int, int, float, float&, float&, short&, tesseract::ICOORDELT_LIST*, bool)` |
| 1517-1634 | `tesseract::print_pitch_sd(tesseract::TO_ROW*, tesseract::STATS*, int, int, float, float)` |

### `src/textord/tordmain.cpp`

Lines: 476/539 (88.3%).

Unexecuted branches (line: unhit/total): 74: 1/2, 76: 1/2, 77: 1/2, 83: 1/4, 85: 1/4, 90: 1/2, 91: 1/2, 92: 1/2, 93: 1/2, 94: 1/2, 96: 1/2, 97: 1/2, 99: 1/2, 112: 1/2, 115: 1/2, 123: 1/2, 136: 1/2, 140: 1/2, 147: 1/2, 155: 1/2, 157: 1/2, 164: 1/2, 166: 1/4, 181: 1/2, 182: 1/2, 183: 1/2, 185: 1/2, 187: 2/6, 189: 4/6, 192: 1/2, 193: 1/2, 194: 2/6, 195: 1/2, 196: 4/6, 198: 1/2, 199: 1/2, 205: 1/2, 206: 1/2, 207: 2/6, 208: 1/2, 209: 4/6, 211: 1/2, 212: 1/2, 215: 1/2, 228: 1/2, 229: 1/2, 230: 2/4, 231: 2/2, 235: 1/2, 236: 2/6, 238: 4/6, 239: 1/2, 243: 1/2, 245: 1/2, 257: 1/2, 266: 1/4, 268: 1/2, 279: 1/2, 315: 1/2, 316: 1/2, 317: 1/2, 318: 1/2, 319: 1/2, 326: 2/6, 328: 1/4, 329: 2/4, 330: 1/2, 331: 1/4, 333: 2/4, 336: 2/6, 337: 2/4, 339: 1/2, 346: 1/2, 347: 2/6, 348: 1/2, 350: 2/4, 352: 2/4, 355: 1/2, 356: 2/6, 357: 1/2, 358: 1/2, 360: 2/4, 362: 2/4, 364: 1/2, 367: 1/2, 384: 1/2, 385: 1/4, 387: 1/2, 390: 4/6, 391: 1/2, 394: 2/6, 396: 1/2, 397: 1/4, 399: 1/2, 400: 1/2, 402: 1/2, 403: 1/2, 404: 4/6, 405: 1/2, 408: 2/6, 412: 3/4, 414: 1/2, 425: 1/2, 426: 1/2, 432: 2/6, 435: 1/2, 441: 1/2, 442: 2/6, 445: 1/2, 446: 2/12, 448: 1/2, 450: 1/2, 451: 1/2, 453: 1/2, 454: 1/2, 461: 2/4, 466: 1/2, 467: 2/2, 470: 1/2, 471: 2/2, 485: 1/2, 486: 2/6, 487: 1/2, 488: 1/4, 489: 4/8, 493: 1/2, 494: 1/2, 497: 1/4, 546: 1/2, 547: 1/2, 548: 1/2, 550: 4/6, 551: 4/4, 555: 2/6, 558: 1/2, 559: 2/6, 561: 1/4, 563: 1/2, 567: 4/10, 572: 1/4, 573: 1/4, 574: 1/8, 575: 1/4, 582: 1/2, 583: 4/10, 587: 1/2, 589: 1/2, 593: 1/6, 594: 2/8, 597: 1/2, 598: 2/2, 600: 2/2, 607: 1/2, 608: 4/4, 609: 6/6, 639: 1/2, 640: 1/2, 641: 1/2, 643: 1/2, 644: 3/6, 648: 1/2, 652: 1/4, 657: 1/2, 658: 2/6, 660: 1/4, 662: 1/2, 666: 4/10, 671: 1/4, 672: 1/4, 673: 1/8, 674: 1/4, 681: 1/2, 682: 4/10, 686: 1/2, 688: 1/2, 692: 1/6, 693: 2/8, 697: 2/8, 713: 1/2, 717: 1/4, 718: 1/8, 723: 1/2, 725: 1/2, 732: 1/2, 733: 2/6, 735: 2/4, 736: 1/2, 737: 2/6, 739: 1/2, 742: 1/2, 745: 2/4, 753: 1/4, 754: 1/2, 757: 2/4, 770: 1/2, 792: 1/2, 793: 2/6, 804: 1/2, 807: 1/2, 813: 2/4, 815: 1/2, 816: 1/2, 826: 1/4, 830: 1/2, 832: 1/2, 833: 2/6, 836: 1/2, 837: 2/6, 839: 1/2, 840: 1/2, 842: 1/2, 849: 1/2, 858: 1/2, 859: 1/2, 863: 4/6, 866: 2/2, 867: 2/2, 876: 6/6, 877: 4/4, 880: 2/2, 881: 2/2, 882: 2/2, 883: 2/2, 889: 8/8, 894: 6/6, 895: 2/2, 899: 6/6, 900: 2/2, 905: 4/4, 907: 4/4, 908: 6/6, 910: 4/4, 911: 2/2, 912: 2/2, 913: 2/2, 915: 2/2, 916: 2/2, 918: 2/2, 919: 2/2, 920: 2/2, 922: 2/2, 923: 2/2, 945: 1/2, 946: 1/2, 949: 1/4, 952: 1/2, 954: 1/2, 958: 1/2, 960: 1/2, 965: 2/6, 968: 1/2, 969: 2/6, 971: 1/2, 973: 1/2, 979: 6/8, 980: 2/2, 1024: 1/2

Unexecuted functions:

None.

### `src/textord/tospace.cpp`

Lines: 608/891 (68.2%).

Unexecuted branches (line: unhit/total): 46: 1/2, 57: 1/2, 59: 2/6, 61: 4/6, 62: 1/2, 70: 1/6, 75: 1/2, 77: 1/4, 80: 4/6, 81: 2/2, 83: 1/2, 86: 4/6, 88: 2/2, 96: 1/2, 111: 1/2, 113: 1/2, 115: 1/2, 116: 1/2, 129: 1/2, 130: 2/6, 132: 1/4, 133: 1/4, 135: 1/2, 139: 1/2, 140: 1/2, 141: 1/2, 143: 2/2, 146: 1/4, 147: 1/2, 150: 1/4, 152: 1/2, 153: 1/2, 154: 1/2, 156: 2/2, 158: 1/4, 159: 1/2, 164: 1/4, 165: 1/2, 169: 1/2, 185: 2/4, 186: 2/4, 199: 1/2, 202: 1/2, 203: 2/6, 205: 1/4, 206: 1/4, 210: 1/2, 214: 1/2, 215: 1/2, 216: 1/2, 218: 2/2, 222: 1/4, 224: 1/2, 225: 1/2, 226: 1/2, 228: 2/2, 234: 1/4, 244: 1/2, 245: 3/12, 246: 2/8, 247: 1/2, 259: 1/2, 274: 1/2, 275: 1/2, 276: 1/2, 277: 1/2, 278: 1/2, 297: 1/2, 298: 1/2, 307: 1/2, 311: 1/2, 312: 1/2, 313: 1/2, 315: 2/2, 319: 1/4, 321: 1/2, 322: 1/2, 323: 1/2, 325: 2/2, 330: 1/4, 336: 1/2, 337: 3/12, 338: 2/8, 339: 1/2, 341: 1/2, 343: 1/2, 345: 1/2, 358: 1/2, 361: 1/4, 362: 1/4, 363: 3/6, 364: 2/2, 366: 1/6, 370: 1/2, 377: 1/2, 383: 4/6, 384: 2/2, 389: 1/2, 390: 6/6, 391: 2/2, 393: 2/2, 398: 1/2, 411: 1/2, 413: 2/2, 422: 1/2, 424: 2/2, 427: 1/2, 438: 1/2, 440: 2/2, 497: 3/6, 511: 3/8, 516: 1/6, 520: 1/2, 525: 1/2, 531: 2/2, 533: 1/2, 537: 2/2, 554: 1/2, 570: 1/2, 595: 1/2, 613: 1/4, 615: 1/2, 616: 1/2, 635: 1/2, 636: 1/2, 637: 1/2, 638: 1/2, 645: 1/2, 652: 1/2, 655: 1/2, 656: 2/2, 660: 1/2, 664: 1/2, 665: 1/2, 666: 1/2, 668: 2/2, 672: 1/4, 674: 1/2, 675: 1/2, 676: 1/2, 678: 2/2, 683: 1/6, 687: 1/2, 688: 2/12, 689: 2/8, 690: 1/2, 692: 1/2, 695: 1/2, 702: 1/2, 703: 2/6, 705: 2/2, 709: 1/2, 711: 1/2, 715: 1/2, 717: 1/2, 721: 2/4, 722: 1/2, 723: 2/2, 725: 2/2, 733: 1/2, 735: 2/2, 773: 2/2, 776: 8/8, 778: 2/2, 781: 2/2, 790: 2/2, 794: 2/2, 795: 2/2, 796: 2/2, 801: 2/2, 809: 2/2, 813: 2/2, 814: 4/4, 817: 2/2, 820: 2/2, 821: 2/2, 827: 2/2, 828: 2/2, 854: 1/2, 856: 1/2, 863: 1/2, 881: 1/2, 882: 2/4, 883: 2/2, 887: 1/2, 888: 1/2, 890: 1/2, 895: 1/2, 897: 1/2, 899: 2/2, 900: 2/2, 902: 2/2, 906: 2/2, 907: 2/2, 908: 2/2, 910: 2/2, 913: 2/2, 915: 2/2, 921: 2/2, 922: 2/2, 928: 4/4, 931: 2/2, 932: 2/2, 936: 1/2, 942: 1/2, 943: 1/2, 944: 1/2, 945: 1/2, 946: 1/2, 952: 1/2, 956: 1/2, 967: 1/2, 971: 1/2, 977: 1/4, 979: 1/4, 980: 2/4, 982: 4/6, 984: 1/2, 986: 1/2, 991: 1/2, 993: 1/2, 997: 1/2, 999: 2/2, 1000: 2/2, 1003: 2/2, 1004: 2/2, 1006: 2/2, 1008: 2/2, 1014: 2/2, 1015: 2/2, 1016: 4/4, 1021: 2/2, 1022: 2/2, 1027: 2/2, 1029: 2/2, 1035: 2/2, 1036: 2/2, 1041: 4/4, 1044: 2/2, 1045: 2/2, 1049: 3/10, 1051: 1/2, 1060: 1/4, 1063: 2/4, 1064: 2/2, 1065: 2/2, 1068: 2/2, 1069: 2/2, 1070: 2/2, 1072: 2/2, 1078: 2/2, 1079: 2/2, 1080: 4/4, 1085: 2/2, 1086: 2/2, 1087: 2/2, 1088: 4/4, 1090: 2/2, 1093: 2/2, 1096: 2/2, 1097: 2/4, 1098: 1/2, 1100: 1/2, 1101: 1/2, 1103: 1/2, 1104: 2/2, 1122: 2/2, 1124: 2/2, 1127: 2/2, 1130: 2/2, 1131: 2/2, 1133: 2/2, 1135: 2/2, 1139: 2/2, 1141: 2/2, 1142: 2/2, 1143: 2/2, 1144: 2/2, 1145: 2/2, 1149: 2/2, 1151: 2/2, 1154: 2/2, 1158: 6/6, 1159: 6/6, 1161: 2/2, 1162: 2/2, 1163: 2/2, 1166: 4/4, 1167: 2/2, 1170: 4/4, 1172: 2/2, 1173: 4/4, 1174: 2/2, 1176: 2/2, 1177: 2/2, 1178: 2/2, 1179: 2/2, 1198: 1/2, 1208: 1/6, 1210: 2/2, 1215: 3/6, 1236: 1/2, 1252: 2/4, 1276: 1/6, 1284: 1/6, 1287: 1/2, 1296: 1/6, 1303: 6/8, 1304: 4/4, 1310: 1/2, 1319: 3/12, 1321: 3/6, 1322: 2/2, 1337: 2/6, 1338: 1/8, 1339: 3/6, 1340: 2/2, 1352: 2/6, 1353: 1/8, 1354: 1/6, 1355: 1/2, 1367: 2/6, 1368: 2/6, 1369: 1/2, 1370: 6/6, 1371: 2/2, 1383: 3/10, 1384: 3/8, 1399: 3/6, 1401: 3/12, 1408: 3/6, 1409: 2/2, 1418: 3/8, 1421: 4/12, 1422: 6/8, 1429: 2/4, 1430: 2/4, 1431: 1/6, 1432: 5/6, 1433: 4/4, 1442: 1/2, 1443: 4/4, 1463: 1/2, 1464: 1/2, 1466: 4/4, 1486: 1/2, 1496: 1/2, 1497: 1/2, 1498: 1/4, 1504: 1/2, 1580: 2/2, 1586: 2/2, 1587: 2/2, 1589: 2/2, 1592: 2/2, 1593: 2/2, 1599: 2/2, 1610: 1/2, 1613: 1/2, 1619: 1/2, 1620: 4/4, 1623: 4/4, 1624: 4/4, 1659: 1/2, 1666: 1/2, 1668: 1/2, 1672: 1/2, 1674: 2/4, 1681: 1/2, 1682: 1/8, 1683: 1/4, 1728: 1/2, 1736: 1/2, 1749: 1/2, 1759: 1/2, 1765: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 765-834 | `tesseract::Textord::improve_row_threshold(tesseract::TO_ROW*, tesseract::STATS*)` |
| 1119-1186 | `tesseract::Textord::make_blob_words(tesseract::TO_ROW*)` |
| 1579-1604 | `tesseract::Textord::find_mean_blob_spacing(tesseract::WERD*)` |

### `src/textord/underlin.cpp`

Lines: 124/126 (98.4%).

Unexecuted branches (line: unhit/total): 44: 1/2, 46: 1/2, 47: 1/2, 52: 2/6, 53: 1/2, 55: 1/2, 56: 1/2, 60: 1/2, 61: 1/2, 62: 2/6, 64: 1/2, 65: 1/2, 68: 9/14, 71: 1/2, 73: 1/2, 74: 9/14, 78: 2/4, 81: 1/2, 83: 1/2, 84: 9/14, 89: 1/4, 90: 1/2, 91: 2/6, 92: 2/4, 108: 1/2, 116: 1/2, 121: 2/10, 123: 1/2, 124: 1/2, 127: 1/6, 128: 1/4, 129: 1/2, 133: 1/4, 136: 1/2, 138: 1/2, 142: 1/2, 146: 2/4, 168: 1/2, 169: 1/2, 170: 1/2, 171: 1/2, 172: 1/2, 174: 3/4, 176: 1/2, 178: 1/2, 191: 5/8, 216: 1/2, 221: 1/2, 223: 1/2, 224: 1/2, 226: 1/2, 228: 1/2, 229: 1/2, 231: 1/2, 234: 1/2, 237: 1/2, 239: 1/2, 241: 1/2, 243: 1/2, 244: 1/2, 246: 1/2, 249: 1/2, 256: 1/2

Unexecuted functions:

None.

### `src/textord/wordseg.cpp`

Lines: 66/308 (21.4%).

Unexecuted branches (line: unhit/total): 54: 1/2, 55: 1/2, 56: 2/6, 61: 1/2, 62: 1/2, 63: 2/6, 64: 1/2, 65: 1/10, 68: 1/2, 69: 1/2, 70: 1/2, 71: 1/2, 76: 1/2, 79: 1/2, 83: 4/6, 84: 1/2, 85: 4/6, 86: 1/2, 87: 1/2, 88: 1/2, 89: 1/2, 90: 1/2, 91: 1/2, 104: 1/2, 107: 1/2, 108: 2/2, 111: 1/2, 113: 1/2, 114: 1/2, 115: 2/6, 117: 1/2, 133: 2/2, 135: 4/4, 138: 6/6, 140: 2/2, 145: 6/6, 146: 2/2, 185: 2/2, 186: 2/2, 196: 6/6, 199: 2/2, 202: 4/4, 204: 2/2, 205: 6/6, 207: 2/2, 209: 6/6, 210: 2/2, 216: 2/2, 221: 2/2, 224: 2/2, 225: 6/6, 229: 2/2, 231: 2/2, 236: 2/2, 237: 2/2, 240: 2/2, 241: 6/6, 242: 8/8, 246: 2/2, 248: 6/6, 251: 6/6, 253: 2/2, 256: 6/6, 257: 2/2, 258: 2/2, 266: 2/2, 267: 6/6, 268: 2/2, 269: 2/2, 278: 2/2, 283: 2/2, 284: 2/2, 285: 6/6, 286: 2/2, 287: 2/2, 288: 2/2, 298: 6/6, 299: 2/2, 300: 2/2, 301: 2/2, 302: 2/2, 303: 2/2, 304: 2/2, 305: 2/2, 307: 2/2, 311: 4/4, 340: 2/2, 341: 2/2, 357: 6/6, 359: 2/2, 361: 2/2, 362: 8/8, 363: 2/2, 371: 2/2, 372: 2/2, 374: 6/6, 376: 2/2, 378: 2/2, 379: 2/2, 385: 2/2, 394: 2/2, 397: 2/2, 399: 4/4, 400: 2/2, 405: 2/2, 406: 2/2, 409: 2/2, 410: 2/2, 411: 2/2, 412: 2/2, 414: 2/2, 418: 4/4, 422: 2/2, 425: 2/2, 426: 2/2, 430: 4/4, 434: 2/2, 437: 2/2, 438: 2/2, 449: 2/2, 458: 2/2, 462: 4/4, 474: 1/2, 476: 1/2, 478: 1/4, 481: 2/6, 483: 4/6, 484: 2/2, 485: 1/2, 492: 1/2, 493: 2/2, 495: 1/8, 496: 1/2, 497: 1/2, 498: 2/2, 499: 1/2, 501: 2/2, 504: 1/2, 506: 1/2, 512: 1/2, 529: 2/2, 531: 2/2, 534: 2/2, 535: 2/2, 536: 4/4, 539: 2/2, 540: 4/4, 541: 2/2, 543: 2/2, 544: 2/2, 560: 2/2, 562: 2/2, 564: 2/2, 565: 2/2, 566: 2/2, 568: 2/2, 569: 2/2, 570: 2/2, 571: 2/2, 572: 2/2, 576: 2/2, 577: 2/2, 580: 2/2, 581: 2/2, 584: 2/2, 588: 6/6, 590: 2/2, 591: 2/2, 593: 4/4, 594: 2/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 128-159 | `tesseract::set_row_spaces(tesseract::TO_BLOCK*, bool)` |
| 167-311 | `tesseract::row_words(tesseract::TO_BLOCK*, tesseract::TO_ROW*, int, bool)` |
| 319-462 | `tesseract::row_words2(tesseract::TO_BLOCK*, tesseract::TO_ROW*, int, bool)` |
| 522-546 | `tesseract::make_rep_words(tesseract::TO_ROW*, tesseract::TO_BLOCK*)` |
| 555-598 | `tesseract::make_real_word(tesseract::BLOBNBOX_IT*, int, bool, unsigned char)` |

### `src/textord/workingpartset.cpp`

Lines: 66/66 (100.0%).

Unexecuted branches (line: unhit/total): 32: 1/2, 57: 1/2, 58: 1/2, 59: 1/2, 60: 1/2, 61: 1/2, 62: 1/2, 63: 1/2, 69: 1/2, 70: 1/2, 71: 1/2, 72: 1/2, 85: 1/2, 89: 1/2, 90: 1/8, 94: 1/2, 95: 1/2, 96: 1/2, 97: 1/8, 103: 1/8, 112: 1/10, 117: 1/8, 119: 1/2, 120: 1/2, 121: 1/2, 122: 1/2, 123: 1/2, 124: 1/2, 128: 1/2, 134: 1/2

Unexecuted functions:

None.

### `src/textord/workingpartset.h`

Lines: 2/7 (28.6%).

Unexecuted branches (line: unhit/total): 35: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 38-40 | `tesseract::WorkingPartSet::column() const` |
| 41-43 | `tesseract::WorkingPartSet::set_column(tesseract::ColPartition*)` |

### `src/wordrec/tface.cpp`

Lines: 10/12 (83.3%).

Unexecuted branches (line: unhit/total): 41: 1/2

Unexecuted functions:

| Lines | Function |
|---:|---|
| 89-91 | `tesseract::Wordrec::dict_word(tesseract::WERD_CHOICE const&)` |

### `src/wordrec/wordrec.cpp`

Lines: 5/5 (100.0%).

Unexecuted branches (line: unhit/total): 37: 1/2, 40: 1/2

Unexecuted functions:

None.

### `src/wordrec/wordrec.h`

Lines: 1/1 (100.0%).

Unexecuted branches (line: unhit/total): None.

Unexecuted functions:

| Lines | Function |
|---:|---|
| 50-50 | `tesseract::Wordrec::~Wordrec()` |


## Parameters changed by upstream configs

Each config in `share/tessdata/configs` was loaded independently by `tessdump params` with fast English; values are compared with the initialized fast-English baseline, not with the text of config files. This measures changed values, not whether a parameter was read. Other models, CLI options and combinations can change additional values, so unchanged parameters are only candidates for constants.

46 of 487 parameters changed.

| Parameter | Baseline | Config: value |
|---|---|---|
| `ambigs_debug_level` | `0` | `ambigs.train: 3` |
| `classify_debug_level` | `0` | `lstmdebug: 1` |
| `debug_file` | `` | `logfile: tesseract.log`, `quiet: /dev/null` |
| `edges_boxarea` | `0.875` | `box.train.stderr: 0.9`, `box.train: 0.9`, `lstm.train: 0.9` |
| `edges_childarea` | `0.5` | `box.train.stderr: 0.65`, `box.train: 0.65`, `lstm.train: 0.65` |
| `file_type` | `.tif` | `box.train.stderr: .bl`, `box.train: .bl`, `lstm.train: .bl` |
| `interactive_display_mode` | `0` | `inter: 1` |
| `load_freq_dawg` | `1` | `ambigs.train: 0`, `bazaar: 0` |
| `load_number_dawg` | `1` | `ambigs.train: 0` |
| `load_punc_dawg` | `1` | `ambigs.train: 0` |
| `load_system_dawg` | `1` | `ambigs.train: 0`, `bazaar: 0` |
| `stopper_debug_level` | `0` | `lstmdebug: 1` |
| `tessedit_ambigs_training` | `0` | `ambigs.train: 1` |
| `tessedit_bigram_debug` | `0` | `bigram: 3` |
| `tessedit_char_whitelist` | `` | `digits: 0123456789-.` |
| `tessedit_create_alto` | `0` | `alto: 1` |
| `tessedit_create_boxfile` | `0` | `makebox: 1` |
| `tessedit_create_hocr` | `0` | `hocr: 1` |
| `tessedit_create_lstmbox` | `0` | `lstmbox: 1` |
| `tessedit_create_page_xml` | `0` | `page: 1` |
| `tessedit_create_pdf` | `0` | `pdf: 1` |
| `tessedit_create_tsv` | `0` | `tsv: 1` |
| `tessedit_create_txt` | `0` | `txt: 1` |
| `tessedit_create_wordstrbox` | `0` | `wordstrbox: 1` |
| `tessedit_display_outwords` | `0` | `inter: 1` |
| `tessedit_init_config_only` | `0` | `lstm.train: 1` |
| `tessedit_make_boxes_from_boxes` | `0` | `linebox: 1`, `rebox: 1` |
| `tessedit_resegment_from_boxes` | `0` | `box.train.stderr: 1`, `box.train: 1`, `rebox: 1` |
| `tessedit_resegment_from_line_boxes` | `0` | `linebox: 1` |
| `tessedit_train_from_boxes` | `0` | `box.train.stderr: 1`, `box.train: 1` |
| `tessedit_train_line_recognizer` | `0` | `lstm.train: 1` |
| `tessedit_write_images` | `0` | `get.images: 1` |
| `tessedit_write_unlv` | `0` | `unlv: 1` |
| `tessedit_zero_rejection` | `0` | `api_config: 1`, `box.train.stderr: 1`, `box.train: 1`, `lstm.train: 1` |
| `textord_debug_tabfind` | `0` | `strokewidth: 3` |
| `textord_fast_pitch_test` | `0` | `box.train.stderr: 1`, `box.train: 1`, `lstm.train: 1` |
| `textord_no_rejects` | `0` | `box.train.stderr: 1`, `box.train: 1`, `kannada: 1`, `lstm.train: 1` |
| `textord_skewsmooth_offset` | `4` | `kannada: 8` |
| `textord_skewsmooth_offset2` | `1` | `kannada: 8` |
| `textord_tabfind_show_finaltabs` | `0` | `strokewidth: 1` |
| `textord_tabfind_show_images` | `0` | `strokewidth: 1` |
| `textord_tabfind_show_initialtabs` | `0` | `strokewidth: 1` |
| `textord_tabfind_show_strokewidths` | `0` | `strokewidth: 1` |
| `unlv_tilde_crunching` | `0` | `unlv: 1` |
| `user_patterns_suffix` | `` | `bazaar: user-patterns` |
| `user_words_suffix` | `` | `bazaar: user-words` |

### Not changed by any tested config

`applybox_debug`, `applybox_exposure_pattern`, `applybox_learn_chars_and_char_frags_mode`, `applybox_learn_ngrams_mode`, `applybox_page`, `bidi_debug`, `bland_unrej`, `certainty_scale`, `chs_leading_punct`, `chs_trailing_punct1`, `chs_trailing_punct2`, `classify_bln_numeric_mode`, `classify_max_certainty_margin`, `classify_max_rating_ratio`, `conflict_set_I_l_1`, `crunch_accept_ok`, `crunch_debug`, `crunch_del_cert`, `crunch_del_high_word`, `crunch_del_low_word`, `crunch_del_max_ht`, `crunch_del_min_ht`, `crunch_del_min_width`, `crunch_del_rating`, `crunch_early_convert_bad_unlv_chs`, `crunch_early_merge_tess_fails`, `crunch_include_numerals`, `crunch_leave_accept_strings`, `crunch_leave_lc_strings`, `crunch_leave_ok_strings`, `crunch_leave_uc_strings`, `crunch_long_repetitions`, `crunch_poor_garbage_cert`, `crunch_poor_garbage_rate`, `crunch_pot_indicators`, `crunch_pot_poor_cert`, `crunch_pot_poor_rate`, `crunch_rating_max`, `crunch_small_outlines_size`, `crunch_terrible_garbage`, `crunch_terrible_rating`, `dawg_debug_level`, `debug_fix_space_level`, `debug_noise_removal`, `debug_x_ht_level`, `devanagari_split_debugimage`, `devanagari_split_debuglevel`, `doc_dict_certainty_threshold`, `doc_dict_pending_threshold`, `document_title`, `dotproduct`, `edges_children_count_limit`, `edges_children_fix`, `edges_children_per_grandchild`, `edges_debug`, `edges_max_children_layers`, `edges_max_children_per_outline`, `edges_min_nonhole`, `edges_patharea_ratio`, `edges_use_new_outline_complexity`, `enable_noise_removal`, `fixsp_done_mode`, `fixsp_non_noise_limit`, `fixsp_small_outlines_size`, `gapmap_big_gaps`, `gapmap_debug`, `gapmap_no_isolated_quanta`, `gapmap_use_ends`, `hocr_char_boxes`, `hocr_font_info`, `hyphen_debug_level`, `invert_threshold`, `jpg_quality`, `load_bigram_dawg`, `load_unambig_dawg`, `log_level`, `lstm_choice_iterations`, `lstm_choice_mode`, `lstm_font_attributes`, `lstm_rating_coefficient`, `lstm_use_matrix`, `max_permuter_attempts`, `min_characters_to_try`, `min_orientation_margin`, `min_sane_x_ht_pixels`, `multilang_debug_level`, `noise_cert_basechar`, `noise_cert_disjoint`, `noise_cert_factor`, `noise_cert_punc`, `noise_maxperblob`, `noise_maxperword`, `numeric_punctuation`, `ocr_devanagari_split_strategy`, `ok_repeated_ch_non_alphanum_wds`, `oldbl_corrfix`, `oldbl_dot_error_size`, `oldbl_holed_losscount`, `oldbl_xhfix`, `oldbl_xhfract`, `outlines_2`, `outlines_odd`, `output_ambig_words_file`, `page_separator`, `page_xml_level`, `page_xml_polygon`, `pageseg_apply_music_mask`, `pageseg_devanagari_split_strategy`, `paragraph_debug_level`, `paragraph_text_based`, `pitsync_joined_edge`, `pitsync_linear_version`, `pitsync_offset_freecut_fraction`, `poly_allow_detailed_fx`, `poly_debug`, `poly_wide_objects_better`, `preserve_interword_spaces`, `quality_blob_pc`, `quality_char_pc`, `quality_min_initial_alphas_reqd`, `quality_outline_pc`, `quality_rej_pc`, `quality_rowrej_pc`, `rej_1Il_trust_permuter_type`, `rej_1Il_use_dict_word`, `rej_alphas_in_number_perm`, `rej_trust_doc_dawg`, `rej_use_good_perm`, `rej_use_sensible_wd`, `rej_use_tess_accepted`, `rej_use_tess_blanks`, `rej_whole_of_mostly_reject_word_fract`, `save_doc_words`, `segment_nonalphabetic_script`, `segment_penalty_dict_case_bad`, `segment_penalty_dict_case_ok`, `segment_penalty_dict_frequent_word`, `segment_penalty_dict_nonword`, `segment_penalty_garbage`, `stopper_allowable_character_badness`, `stopper_certainty_per_char`, `stopper_no_acceptable_choices`, `stopper_nondict_certainty_base`, `stopper_phase2_certainty_rejection_offset`, `stopper_smallword_size`, `stream_filelist`, `subscript_max_y_top`, `superscript_bettered_certainty`, `superscript_debug`, `superscript_min_y_bottom`, `superscript_scaledown_ratio`, `superscript_worse_certainty`, `suspect_accept_rating`, `suspect_constrain_1Il`, `suspect_level`, `suspect_rating_per_ch`, `suspect_short_words`, `tessedit_adaption_debug`, `tessedit_char_blacklist`, `tessedit_char_unblacklist`, `tessedit_debug_block_rejection`, `tessedit_debug_doc_rejection`, `tessedit_debug_fonts`, `tessedit_debug_quality_metrics`, `tessedit_do_invert`, `tessedit_dont_blkrej_good_wds`, `tessedit_dont_rowrej_good_wds`, `tessedit_dump_choices`, `tessedit_dump_pageseg_images`, `tessedit_enable_bigram_correction`, `tessedit_enable_dict_correction`, `tessedit_enable_doc_dict`, `tessedit_fix_fuzzy_spaces`, `tessedit_fix_hyphens`, `tessedit_flip_0O`, `tessedit_font_id`, `tessedit_good_doc_still_rowrej_wd`, `tessedit_good_quality_unrej`, `tessedit_image_border`, `tessedit_load_sublangs`, `tessedit_lower_flip_hyphen`, `tessedit_minimal_rej_pass1`, `tessedit_minimal_rejection`, `tessedit_ocr_engine_mode`, `tessedit_override_permuter`, `tessedit_page_number`, `tessedit_pageseg_mode`, `tessedit_parallelize`, `tessedit_prefer_joined_punct`, `tessedit_preserve_blk_rej_perfect_wds`, `tessedit_preserve_min_wd_len`, `tessedit_preserve_row_rej_perfect_wds`, `tessedit_reject_bad_qual_wds`, `tessedit_reject_block_percent`, `tessedit_reject_doc_percent`, `tessedit_reject_mode`, `tessedit_reject_row_percent`, `tessedit_rejection_debug`, `tessedit_row_rej_good_docs`, `tessedit_tess_adaption_mode`, `tessedit_test_adaption`, `tessedit_timing_debug`, `tessedit_truncate_wordchoice_log`, `tessedit_unrej_any_wd`, `tessedit_upper_flip_hyphen`, `tessedit_use_primary_params_model`, `tessedit_use_reject_spaces`, `tessedit_whole_wd_rej_row_percent`, `tessedit_word_for_word`, `tessedit_write_block_separators`, `tessedit_write_params_to_file`, `tessedit_write_rep_codes`, `tessedit_zero_kelvin_rejection`, `test_pt`, `test_pt_x`, `test_pt_y`, `textonly_pdf`, `textord_all_prop`, `textord_ascheight_mode_fraction`, `textord_ascx_ratio_max`, `textord_ascx_ratio_min`, `textord_auto_columns`, `textord_balance_factor`, `textord_baseline_debug`, `textord_biased_skewcalc`, `textord_blockndoc_fixed`, `textord_blocksall_fixed`, `textord_blocksall_prop`, `textord_blshift_maxshift`, `textord_blshift_xfraction`, `textord_chop_width`, `textord_chopper_test`, `textord_debug_baselines`, `textord_debug_blob`, `textord_debug_block`, `textord_debug_bugs`, `textord_debug_pitch_metric`, `textord_debug_pitch_test`, `textord_debug_printable`, `textord_debug_xheights`, `textord_descheight_mode_fraction`, `textord_descx_ratio_max`, `textord_descx_ratio_min`, `textord_disable_pitch_test`, `textord_dotmatrix_gap`, `textord_excess_blobsize`, `textord_expansion_factor`, `textord_fix_makerow_bug`, `textord_fix_xheight_bug`, `textord_force_make_prop_words`, `textord_fp_chop_error`, `textord_fpiqr_ratio`, `textord_heavy_nr`, `textord_initialasc_ile`, `textord_initialx_ile`, `textord_interpolating_skew`, `textord_linespace_iqrlimit`, `textord_lms_line_trials`, `textord_max_blob_overlaps`, `textord_max_noise_size`, `textord_max_pitch_iqr`, `textord_min_blob_height_fraction`, `textord_min_blobs_in_row`, `textord_min_linesize`, `textord_min_xheight`, `textord_minxh`, `textord_new_initial_xheight`, `textord_noise_area_ratio`, `textord_noise_debug`, `textord_noise_hfract`, `textord_noise_normratio`, `textord_noise_rejrows`, `textord_noise_rejwords`, `textord_noise_rowratio`, `textord_noise_sizefraction`, `textord_noise_sizelimit`, `textord_noise_sncount`, `textord_noise_sxfract`, `textord_noise_syfract`, `textord_noise_translimit`, `textord_occupancy_threshold`, `textord_ocropus_mode`, `textord_old_baselines`, `textord_old_xheight`, `textord_oldbl_debug`, `textord_oldbl_jumplimit`, `textord_oldbl_merge_parts`, `textord_oldbl_paradef`, `textord_oldbl_split_splines`, `textord_overlap_x`, `textord_parallel_baselines`, `textord_pitch_range`, `textord_pitch_rowsimilarity`, `textord_pitch_scalebigwords`, `textord_projection_scale`, `textord_really_old_xheight`, `textord_restore_underlines`, `textord_show_blobs`, `textord_show_boxes`, `textord_show_expanded_rows`, `textord_show_final_blobs`, `textord_show_final_rows`, `textord_show_fixed_cuts`, `textord_show_initial_rows`, `textord_show_initial_words`, `textord_show_page_cuts`, `textord_show_parallel_rows`, `textord_show_row_cuts`, `textord_single_height_mode`, `textord_skew_ile`, `textord_skew_lag`, `textord_space_size_is_variable`, `textord_spacesize_ratioprop`, `textord_spline_medianwin`, `textord_spline_minblobs`, `textord_spline_shift_fraction`, `textord_straight_baselines`, `textord_tabfind_aligned_gap_fraction`, `textord_tabfind_find_tables`, `textord_tabfind_force_vertical_text`, `textord_tabfind_only_strokewidths`, `textord_tabfind_show_vlines`, `textord_tabfind_vertical_text`, `textord_tabfind_vertical_text_ratio`, `textord_tablefind_recognize_tables`, `textord_tabvector_vertical_box_ratio`, `textord_tabvector_vertical_gap_fraction`, `textord_test_landscape`, `textord_test_x`, `textord_test_y`, `textord_testregion_bottom`, `textord_testregion_left`, `textord_testregion_right`, `textord_testregion_top`, `textord_underline_offset`, `textord_underline_threshold`, `textord_underline_width`, `textord_use_cjk_fp_model`, `textord_width_limit`, `textord_words_def_fixed`, `textord_words_def_prop`, `textord_words_default_maxspace`, `textord_words_default_minspace`, `textord_words_default_nonspace`, `textord_words_definite_spread`, `textord_words_initial_lower`, `textord_words_initial_upper`, `textord_words_maxspace`, `textord_words_min_minspace`, `textord_words_minlarge`, `textord_words_pitchsd_threshold`, `textord_words_veto_power`, `textord_wordstats_smooth_factor`, `textord_xheight_error_margin`, `textord_xheight_mode_fraction`, `thresholding_debug`, `thresholding_kfactor`, `thresholding_method`, `thresholding_score_fraction`, `thresholding_smooth_kernel_size`, `thresholding_tile_size`, `thresholding_window_size`, `tosp_all_flips_fuzzy`, `tosp_block_use_cert_spaces`, `tosp_debug_level`, `tosp_dont_fool_with_small_kerns`, `tosp_enough_small_gaps`, `tosp_enough_space_samples_for_median`, `tosp_few_samples`, `tosp_flip_caution`, `tosp_flip_fuzz_kn_to_sp`, `tosp_flip_fuzz_sp_to_kn`, `tosp_force_wordbreak_on_punct`, `tosp_fuzzy_kn_fraction`, `tosp_fuzzy_limit_all`, `tosp_fuzzy_sp_fraction`, `tosp_fuzzy_space_factor`, `tosp_fuzzy_space_factor1`, `tosp_fuzzy_space_factor2`, `tosp_gap_factor`, `tosp_ignore_big_gaps`, `tosp_ignore_very_big_gaps`, `tosp_improve_thresh`, `tosp_init_guess_kn_mult`, `tosp_init_guess_xht_mult`, `tosp_kern_gap_factor1`, `tosp_kern_gap_factor2`, `tosp_kern_gap_factor3`, `tosp_large_kerning`, `tosp_max_sane_kn_thresh`, `tosp_min_sane_kn_sp`, `tosp_narrow_aspect_ratio`, `tosp_narrow_blobs_not_cert`, `tosp_narrow_fraction`, `tosp_near_lh_edge`, `tosp_old_sp_kn_th_factor`, `tosp_old_to_bug_fix`, `tosp_old_to_constrain_sp_kn`, `tosp_old_to_method`, `tosp_only_small_gaps_for_kern`, `tosp_only_use_prop_rows`, `tosp_only_use_xht_gaps`, `tosp_pass_wide_fuzz_sp_to_context`, `tosp_recovery_isolated_row_stats`, `tosp_redo_kern_limit`, `tosp_rep_space`, `tosp_row_use_cert_spaces`, `tosp_row_use_cert_spaces1`, `tosp_rule_9_test_punct`, `tosp_sanity_method`, `tosp_short_row`, `tosp_silly_kn_sp_gap`, `tosp_stats_use_xht_gaps`, `tosp_table_fuzzy_kn_sp_ratio`, `tosp_table_kn_sp_ratio`, `tosp_table_xht_sp_ratio`, `tosp_threshold_bias1`, `tosp_threshold_bias2`, `tosp_use_pre_chopping`, `tosp_use_xht_gaps`, `tosp_wide_aspect_ratio`, `tosp_wide_fraction`, `unrecognised_char`, `use_ambigs_for_adaption`, `use_only_first_uft8_step`, `user_defined_dpi`, `user_patterns_file`, `user_words_file`, `word_to_debug`, `wordrec_debug_blamer`, `wordrec_display_splits`, `wordrec_run_blamer`, `words_default_fixed_limit`, `words_default_fixed_space`, `words_default_prop_nonspace`, `words_initial_lower`, `words_initial_upper`, `x_ht_acceptance_tolerance`, `x_ht_min_change`, `xheight_penalty_inconsistent`, `xheight_penalty_subscripts`
