// The PSM 13 (single line) relevant parts of upstream unittest/resultiterator_test.cc (M2.11), run on the managed
// iterators:
//  - DualStartTextlineOrderTest, LeftwardTextlineOrderTest, RightwardTextlineOrderTest and TextlineOrderSanityCheck
//    (ResultIterator::CalculateTextlineOrder on word directions; they need no image);
//  - EasyTest (the word confidences and texts, the baseline of the first line, the rebuild of the page from the
//    binary images of the levels), the text rebuild of VerifyAllText at all five levels, RestartParagraphTest,
//    IteratorLevelStartsTest, RightToLeftIteratorStartsTest (on an Arabic line instead of the Hebrew image),
//    NullBestChoiceRegressionTest, NullBestChoiceInTextlineTest and NonNullConfidencesTest, on the line images of
//    the iterators reference with the layout of PSM 13 (see IteratorsTestApi).
//
// Not ported, and why: ComplexTest, GreyTest, SubSuperTest and the AnalyseLayout part of EasyTest (page images with
// layout analysis beyond the raw line, M4); SmallCapDropCapTest (upstream skips it in the LSTM build);
// NullBestChoiceTextlineTest (needs a page with at least three text lines); DISABLED_NonNullChoicesTest (missing image
// upstream). The text of TessBaseAPI::GetUTF8Text, which these tests compare with, is made here from the paragraph
// texts exactly as baseapi.cpp does; M2.12 ports the API.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Leptonica;
using Tesseract.CCMain;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Xunit.Abstractions;

namespace Tesseract.Tests.CCMain;

public sealed class ResultIteratorTests
{
    private readonly ITestOutputHelper output;

    public ResultIteratorTests(ITestOutputHelper output) => this.output = output;

    // ---- the tests that need no image -----------------------------------------------------------------------

    private const StrongScriptDirection dL = StrongScriptDirection.DIR_LEFT_TO_RIGHT;
    private const StrongScriptDirection dR = StrongScriptDirection.DIR_RIGHT_TO_LEFT;
    private const StrongScriptDirection dN = StrongScriptDirection.DIR_NEUTRAL;

    // Verifies that ResultIterator::CalculateTextlineOrder() produces the right results given an array of word
    // directions, an expected output reading order and a given reading context (ltr or rtl).
    private static void ExpectTextlineReadingOrder(bool in_ltr_context, StrongScriptDirection[] word_dirs,
                                                   int[] expected_reading_order)
    {
        var calculated_order = new List<int>();
        ResultIterator.CalculateTextlineOrder(in_ltr_context, word_dirs.ToList(), calculated_order);
        Assert.Equal(expected_reading_order.ToList(), calculated_order);
    }

    // Verify that ResultIterator::CalculateTextlineOrder() produces sane output for a given array of word_dirs in
    // ltr or rtl context. Sane means that the output contains some permutation of the indices 0..[num_words - 1]
    // interspersed optionally with negative (marker) values.
    private static void VerifySaneTextlineOrder(bool in_ltr_context, StrongScriptDirection[] word_dirs)
    {
        int num_words = word_dirs.Length;
        var output = new List<int>();
        ResultIterator.CalculateTextlineOrder(in_ltr_context, word_dirs.ToList(), output);
        Assert.True(output.Count >= num_words);
        var output_copy = new List<int>(output);
        output_copy.Sort();
        bool sane = true;
        int j = 0;
        while (j < output_copy.Count && output_copy[j] < 0)
        {
            j++;
        }
        for (int i = 0; i < num_words; i++, j++)
        {
            if (output_copy[j] != i)
            {
                sane = false;
                break;
            }
        }
        if (j != output_copy.Count)
        {
            sane = false;
        }
        if (!sane)
        {
            Assert.Fail("permutation of 0.." + (num_words - 1) + " not found in " +
                               (in_ltr_context ? "ltr" : "rtl") + " context: " + string.Join(",", output));
        }
    }

    // Test that a sequence of words that could be interpreted to start from the left side left-to-right or from the
    // right side right-to-left is interpreted appropriately in different contexts.
    [Fact]
    public void DualStartTextlineOrderTest()
    {
        StrongScriptDirection[] word_dirs = { dL, dL, dN, dL, dN, dR, dR, dR };
        int[] reading_order_rtl_context =
        {
            7, 6, 5, 4, ResultIterator.kMinorRunStart, 0, 1, 2, 3, ResultIterator.kMinorRunEnd,
        };
        int[] reading_order_ltr_context =
        {
            0, 1, 2, 3, 4, ResultIterator.kMinorRunStart, 7, 6, 5, ResultIterator.kMinorRunEnd,
        };

        ExpectTextlineReadingOrder(true, word_dirs, reading_order_ltr_context);
        ExpectTextlineReadingOrder(false, word_dirs, reading_order_rtl_context);
    }

    // Tests that clearly left-direction text (with no right-to-left indications) comes out strictly left to right no
    // matter the context.
    [Fact]
    public void LeftwardTextlineOrderTest()
    {
        StrongScriptDirection[] word_dirs = { dL, dL, dN, dL, dN, dN, dL, dL };
        // The order here is just left to right, nothing fancy.
        int[] reading_order_ltr_context = { 0, 1, 2, 3, 4, 5, 6, 7 };
        // In the strange event that this shows up in an RTL paragraph, nonetheless just presume the whole thing is an
        // LTR line.
        int[] reading_order_rtl_context =
        {
            ResultIterator.kMinorRunStart, 0, 1, 2, 3, 4, 5, 6, 7, ResultIterator.kMinorRunEnd,
        };

        ExpectTextlineReadingOrder(true, word_dirs, reading_order_ltr_context);
        ExpectTextlineReadingOrder(false, word_dirs, reading_order_rtl_context);
    }

    // Test that right-direction text comes out strictly right-to-left in a right-to-left context.
    [Fact]
    public void RightwardTextlineOrderTest()
    {
        StrongScriptDirection[] word_dirs = { dR, dR, dN, dR, dN, dN, dR, dR };
        // The order here is just right-to-left, nothing fancy.
        int[] reading_order_rtl_context = { 7, 6, 5, 4, 3, 2, 1, 0 };
        ExpectTextlineReadingOrder(false, word_dirs, reading_order_rtl_context);
    }

    [Fact]
    public void TextlineOrderSanityCheck()
    {
        // Iterate through all 7-word sequences and make sure that the output contains each of the indices 0..6
        // exactly once.
        const int kNumWords = 7;
        const int kNumCombos = 1 << (2 * kNumWords); // 4 ^ 7 combinations
        var word_dirs = new StrongScriptDirection[kNumWords];
        for (int i = 0; i < kNumCombos; i++)
        {
            // generate the next combination.
            int tmp = i;
            for (int k = 0; k < kNumWords; ++k)
            {
                word_dirs[k] = (StrongScriptDirection)(tmp % 4);
                tmp = tmp / 4;
            }
            VerifySaneTextlineOrder(true, word_dirs);
            VerifySaneTextlineOrder(false, word_dirs);
        }
    }

    // ---- the tests on the line images -------------------------------------------------------------------------

    private bool TryGetEnvironment(out string reference, out string corpus)
    {
        reference = Environment.GetEnvironmentVariable("TESS_ITERATORS_REFERENCE") ?? string.Empty;
        corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(corpus))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_ITERATORS_REFERENCE and TESS_CORPUS_DIR are required in CI.");
            output.WriteLine("The iterators reference or the corpus is not available; the check is skipped locally.");
            return false;
        }
        return true;
    }

    private sealed class CaseRow
    {
        internal string Id = string.Empty;
        internal string Quality = string.Empty;
        internal string Lang = string.Empty;
        internal string Image = string.Empty;
    }

    private static List<CaseRow> ReadCases(string reference)
    {
        var cases = new List<CaseRow>();
        foreach (string line in File.ReadAllLines(Path.Combine(reference, "cases.tsv")))
        {
            string[] f = line.Split('\t');
            if (f.Length < 4 || f[0] == "id")
            {
                continue;
            }
            cases.Add(new CaseRow { Id = f[0], Quality = f[1], Lang = f[2], Image = f[3] });
        }
        return cases;
    }

    private static string ExpectedPath(string reference)
    {
        string? expectedFile = Environment.GetEnvironmentVariable("TESS_ITERATORS_EXPECTED");
        string path = string.IsNullOrWhiteSpace(expectedFile) ? Path.Combine(reference, "iterators-expected.txt") : expectedFile;
        Assert.True(File.Exists(path), "Missing " + path);
        return path;
    }

    // The ROW rows of the native reference of a case (the numbers that the page layout gave the row).
    private static List<string> RowsOf(string reference, string caseId)
    {
        string prefix = "ROW\t" + caseId + "/m0\t";
        return File.ReadLines(ExpectedPath(reference), new UTF8Encoding(false))
            .Where(l => l.StartsWith(prefix, StringComparison.Ordinal)).ToList();
    }

    // Recognizes a line image as PSM 13 and returns the API with its page.
    private static IteratorsTestApi Recognize(string reference, string corpus, CaseRow c)
    {
        var api = new IteratorsTestApi();
        int rc = api.Init(Path.Combine(corpus, "models", "tessdata_" + c.Quality), c.Lang);
        Assert.Equal(0, rc);
        api.DisableDevanagariSplit();
        api.SetPageSegMode(PageSegMode.PSM_RAW_LINE);
        api.SetImage(Pix.Read(Path.Combine(reference, "images", c.Image)));
        api.ExpectedRows = RowsOf(reference, c.Id);
        Assert.Equal(0, api.Recognize());
        return api;
    }

    // The words of the page in reading order (the text of the RIL_WORD level).
    private static int CountWords(ResultIterator it)
    {
        it.Begin();
        int words = 0;
        do
        {
            if (!it.Empty(PageIteratorLevel.RIL_WORD))
            {
                ++words;
            }
        } while (it.Next(PageIteratorLevel.RIL_WORD));
        return words;
    }

    // The first case that matches (the cases are recognized in the order of the reference).
    private static (IteratorsTestApi Api, CaseRow Case) FindCase(string reference, string corpus, string quality,
                                                                 Func<string, bool> language,
                                                                 Func<ResultIterator, bool> accept)
    {
        foreach (CaseRow c in ReadCases(reference))
        {
            if (c.Quality != quality || !language(c.Lang) || c.Image.StartsWith("edge_", StringComparison.Ordinal))
            {
                continue;
            }
            IteratorsTestApi api = Recognize(reference, corpus, c);
            ResultIterator? it = api.GetIterator();
            if (it != null && accept(it))
            {
                return (api, c);
            }
        }
        throw new InvalidOperationException("No case of " + quality + " matches.");
    }

    private static string Utf8(byte[]? text) => text == null ? "<null>" : Encoding.UTF8.GetString(text);

    // Returns the text of the given iterator at the given level; a missing text gives an empty string.
    private static string TextOf(ResultIterator it, PageIteratorLevel level) =>
        it.GetUTF8Text(level) is { } text ? Encoding.UTF8.GetString(text) : string.Empty;

    private static string TextOf(LTRResultIterator it, PageIteratorLevel level) =>
        it.GetUTF8Text(level) is { } text ? Encoding.UTF8.GetString(text) : string.Empty;

    // TessBaseAPI::GetUTF8Text (baseapi.cpp): the texts of the paragraphs of the page.
    private static string PageText(ResultIterator it)
    {
        it.Begin();
        var text = new StringBuilder();
        do
        {
            if (it.Empty(PageIteratorLevel.RIL_PARA))
            {
                continue;
            }
            PolyBlockType block_type = it.BlockType();
            if (block_type == PolyBlockType.PT_FLOWING_IMAGE || block_type == PolyBlockType.PT_HEADING_IMAGE ||
                block_type == PolyBlockType.PT_PULLOUT_IMAGE || block_type == PolyBlockType.PT_HORZ_LINE ||
                block_type == PolyBlockType.PT_VERT_LINE)
            {
                continue; // Ignore images and lines for text output.
            }
            text.Append(Utf8(it.GetUTF8Text(PageIteratorLevel.RIL_PARA)));
        } while (it.Next(PageIteratorLevel.RIL_PARA));
        return text.ToString();
    }

    // Rebuilds the text from the iterator strings at the given level, and expects that the rebuild string exactly
    // matches the truth string.
    private static void VerifyIteratorText(string truth, PageIteratorLevel level, ResultIterator it)
    {
        it.Begin();
        var result = new StringBuilder();
        do
        {
            result.Append(Utf8(it.GetUTF8Text(level)));
            if ((level == PageIteratorLevel.RIL_WORD || level == PageIteratorLevel.RIL_SYMBOL) &&
                it.IsAtFinalElement(PageIteratorLevel.RIL_WORD, level))
            {
                if (it.IsAtFinalElement(PageIteratorLevel.RIL_TEXTLINE, level))
                {
                    result.Append('\n');
                }
                else
                {
                    result.Append(' ');
                }
                if (it.IsAtFinalElement(PageIteratorLevel.RIL_PARA, level) &&
                    !it.IsAtFinalElement(PageIteratorLevel.RIL_BLOCK, level))
                {
                    result.Append('\n');
                }
            }
        } while (it.Next(level));
        Assert.True(truth == result.ToString(),
                    "Rebuild failed at Text Level " + level + ": expected \"" + truth + "\" but got \"" + result + "\"");
    }

    private static void VerifyAllText(string truth, ResultIterator it)
    {
        VerifyIteratorText(truth, PageIteratorLevel.RIL_BLOCK, it);
        VerifyIteratorText(truth, PageIteratorLevel.RIL_PARA, it);
        VerifyIteratorText(truth, PageIteratorLevel.RIL_TEXTLINE, it);
        VerifyIteratorText(truth, PageIteratorLevel.RIL_WORD, it);
        VerifyIteratorText(truth, PageIteratorLevel.RIL_SYMBOL, it);
    }

    // Rebuilds the image using the binary images at the given level, and returns the number of pixels in the xor of
    // the rebuilt image with the original.
    private static int RebuildDifference(PageIteratorLevel level, PageIterator it, Pix src_pix)
    {
        it.Begin();
        int width = src_pix.Width;
        int height = src_pix.Height;
        Pix pix = Pix.Create(width, height, 1);
        do
        {
            PageIteratorLevel im_level = level;
            // If the return is false, it is a non-text block so get the block image.
            if (!it.BoundingBox(level, out int left, out int top, out int right, out int bottom))
            {
                im_level = PageIteratorLevel.RIL_BLOCK;
                Assert.True(it.BoundingBox(im_level, out left, out top, out right, out bottom));
            }
            Pix? block_pix = it.GetBinaryImage(im_level);
            Assert.NotNull(block_pix);
            pix.Rasterop(left, top, right - left, bottom - top, L.PIX_SRC ^ L.PIX_DST, block_pix, 0, 0);
        } while (it.Next(level));
        pix.Rasterop(0, 0, width, height, L.PIX_SRC ^ L.PIX_DST, src_pix, 0, 0);
        int pixcount = pix.CountPixels(null);
        return pixcount;
    }

    // EasyTest of upstream (without AnalyseLayout): the confidences and texts of the words, the baseline of the first
    // line and the rebuild of the page from the images of the levels.
    [Fact]
    public void EasyTest()
    {
        if (!TryGetEnvironment(out string reference, out string corpus))
        {
            return;
        }
        (IteratorsTestApi api, CaseRow c) = FindCase(reference, corpus, "fast", l => l == "eng",
                                                     it => CountWords(it) >= 3);
        ResultIterator r_it = api.GetIterator()!;
        Pix src_pix = api.Tess.pix_binary()!.Pix!;
        string ocr_text = PageText(r_it);
        output.WriteLine(c.Id + " " + c.Image + ": " + ocr_text.Replace("\n", "|"));
        // The images should rebuild almost perfectly (the block, paragraph and text line are the whole line).
        foreach (PageIteratorLevel level in new[] { PageIteratorLevel.RIL_BLOCK, PageIteratorLevel.RIL_PARA,
                                                    PageIteratorLevel.RIL_TEXTLINE })
        {
            Assert.True(RebuildDifference(level, r_it, src_pix) <= 8, "image rebuild at level " + level);
        }
        // The word boxes of a line come from the positions of the recognizer, not from a layout analysis, so ink
        // between the boxes is not rebuilt (upstream expects 0 for the words of a layout analysis); the iterator
        // images of the words are compared bit for bit with the native ones by IteratorsReferenceTests.
        output.WriteLine("Pixels outside of the word boxes: " + RebuildDifference(PageIteratorLevel.RIL_WORD, r_it, src_pix));
        // Test the text.
        VerifyAllText(ocr_text, r_it);

        r_it.Begin();
        // Test baseline of the first line.
        Assert.True(r_it.Baseline(PageIteratorLevel.RIL_TEXTLINE, out int x1, out int y1, out int x2, out int y2));
        output.WriteLine("Baseline (" + x1 + "," + y1 + ")->(" + x2 + "," + y2 + ")");
        Assert.True(x2 >= x1 + src_pix.Width / 2, "a decent vector");
        // The baseline is inside the line box.
        Assert.True(r_it.BoundingBox(PageIteratorLevel.RIL_TEXTLINE, out int left, out int top, out int right,
                                     out int bottom));
        Assert.True(y1 >= top && y1 <= bottom && y2 >= top && y2 <= bottom);

        // Test the confidence and the text of each word.
        do
        {
            float confidence = r_it.Confidence(PageIteratorLevel.RIL_WORD);
            Assert.InRange(confidence, 0.0f, 100.0f);
            byte[]? word_str = r_it.GetUTF8Text(PageIteratorLevel.RIL_WORD);
            Assert.NotNull(word_str);
            output.WriteLine("Word " + Utf8(word_str) + ", conf " + confidence.ToString(CultureInfo.InvariantCulture));
            r_it.WordFontAttributes(out bool bold, out bool italic, out bool underlined, out bool monospace,
                                    out bool serif, out bool smallcaps, out int pointsize, out int font_id);
            // The LSTM build has no font data.
            Assert.False(bold || italic || underlined || monospace || serif || smallcaps);
            Assert.Equal(-1, font_id);
        } while (r_it.Next(PageIteratorLevel.RIL_WORD));
    }

    // Tests that restarting at a paragraph preserves the current paragraph while iterating a page.
    [Fact]
    public void RestartParagraphTest()
    {
        if (!TryGetEnvironment(out string reference, out string corpus))
        {
            return;
        }
        (IteratorsTestApi api, _) = FindCase(reference, corpus, "fast", l => l == "eng", it => CountWords(it) >= 3);
        ResultIterator it = api.GetIterator()!;
        do
        {
            Assert.True(it.BoundingBox(PageIteratorLevel.RIL_PARA, out int left, out int top, out int right,
                                       out int bottom));
            byte[]? paragraph_text = it.GetUTF8Text(PageIteratorLevel.RIL_PARA);

            var paragraph_start = new ResultIterator(it);
            paragraph_start.RestartParagraph();
            Assert.True(paragraph_start.IsAtBeginningOf(PageIteratorLevel.RIL_PARA));
            Assert.True(paragraph_start.BoundingBox(PageIteratorLevel.RIL_PARA, out int start_left,
                                                    out int start_top, out int start_right, out int start_bottom));
            Assert.Equal(left, start_left);
            Assert.Equal(top, start_top);
            Assert.Equal(right, start_right);
            Assert.Equal(bottom, start_bottom);
            byte[]? start_text = paragraph_start.GetUTF8Text(PageIteratorLevel.RIL_PARA);
            Assert.Equal(Utf8(paragraph_text), Utf8(start_text));
        } while (it.Next(PageIteratorLevel.RIL_WORD));
    }

    // Tests that higher-level iteration lands at both the logical and physical start of each LTR object, including
    // when constructed from an interior word.
    [Fact]
    public void IteratorLevelStartsTest()
    {
        if (!TryGetEnvironment(out string reference, out string corpus))
        {
            return;
        }
        (IteratorsTestApi api, _) = FindCase(reference, corpus, "fast", l => l == "eng", it => CountWords(it) >= 3);

        PageIteratorLevel[] levels = { PageIteratorLevel.RIL_BLOCK, PageIteratorLevel.RIL_PARA,
                                       PageIteratorLevel.RIL_TEXTLINE };
        foreach (PageIteratorLevel level in levels)
        {
            ResultIterator it = api.GetIterator()!;
            int count = 0;
            do
            {
                Assert.True(it.IsAtBeginningOf(level));
                Assert.True(it.PageIteratorIsAtBeginningOf(level));
                ++count;
            } while (it.Next(level));
            Assert.True(count >= 1);
        }

        ResultIterator word_it = api.GetIterator()!;
        while (word_it.PageIteratorIsAtBeginningOf(PageIteratorLevel.RIL_TEXTLINE))
        {
            Assert.True(word_it.Next(PageIteratorLevel.RIL_WORD));
        }
        Assert.False(word_it.IsAtBeginningOf(PageIteratorLevel.RIL_TEXTLINE));
        Assert.False(word_it.PageIteratorIsAtBeginningOf(PageIteratorLevel.RIL_TEXTLINE));

        ResultIterator paragraph_start = ResultIterator.StartOfParagraph(word_it);
        Assert.NotNull(paragraph_start);
        Assert.True(paragraph_start.IsAtBeginningOf(PageIteratorLevel.RIL_PARA));
        Assert.True(paragraph_start.PageIteratorIsAtBeginningOf(PageIteratorLevel.RIL_PARA));
    }

    // Tests that RTL iteration remains at logical starts even when those differ from the physical left-to-right starts
    // used by PageIterator (upstream uses a Hebrew image; this is an Arabic line).
    [Fact]
    public void RightToLeftIteratorStartsTest()
    {
        if (!TryGetEnvironment(out string reference, out string corpus))
        {
            return;
        }
        (IteratorsTestApi api, CaseRow c) = FindCase(reference, corpus, "fast", l => l == "ara",
                                                     it => CountWords(it) >= 2 && !it.ParagraphIsLtr());
        ResultIterator it = api.GetIterator()!;
        string truth = PageText(it);
        output.WriteLine(c.Id + " " + c.Image + ": " + truth.Replace("\n", "|"));
        it = api.GetIterator()!;
        Assert.False(it.ParagraphIsLtr());
        int line_count = 0;
        int logical_only_starts = 0;
        do
        {
            Assert.True(it.IsAtBeginningOf(PageIteratorLevel.RIL_TEXTLINE));
            if (!it.PageIteratorIsAtBeginningOf(PageIteratorLevel.RIL_TEXTLINE))
            {
                ++logical_only_starts;
            }
            ++line_count;
        } while (it.Next(PageIteratorLevel.RIL_TEXTLINE));
        Assert.True(line_count >= 1);
        Assert.True(logical_only_starts > 0);

        VerifyAllText(truth, it);
    }

    // A word without best_choice must be skipped: no text, no confidence (NullBestChoiceRegressionTest).
    [Fact]
    public void NullBestChoiceRegressionTest()
    {
        if (!TryGetEnvironment(out string reference, out string corpus))
        {
            return;
        }
        (IteratorsTestApi api, _) = FindCase(reference, corpus, "fast", l => l == "eng", it => CountWords(it) >= 3);
        ResultIterator r_it = api.GetIterator()!;

        var words = new List<(string Text, LTRResultIterator Iterator)>();
        for (var it = new LTRResultIterator(r_it); !it.Empty(PageIteratorLevel.RIL_WORD);
             it.Next(PageIteratorLevel.RIL_WORD))
        {
            WERD_RES? current = it.it_.word();
            if (current == null || current.best_choice == null)
            {
                continue;
            }
            byte[]? word = it.GetUTF8Text(PageIteratorLevel.RIL_WORD);
            if (word == null)
            {
                continue;
            }
            words.Add((Utf8(word), new LTRResultIterator(it)));
        }
        Assert.True(words.Count >= 3);

        LTRResultIterator target = words[1].Iterator;
        target.it_.word()!.best_choice = null;
        Assert.Null(target.GetUTF8Text(PageIteratorLevel.RIL_WORD));
        Assert.Null(target.GetUTF8Text(PageIteratorLevel.RIL_SYMBOL));

        byte[]? text = target.GetUTF8Text(PageIteratorLevel.RIL_TEXTLINE);
        Assert.NotNull(text);
        Assert.Contains(words[2].Text, Utf8(text));

        byte[]? para_text = target.GetUTF8Text(PageIteratorLevel.RIL_PARA);
        Assert.NotNull(para_text);
        Assert.Contains(words[2].Text, Utf8(para_text));
    }

    // A word without best_choice in the middle of a text line must be skipped by ResultIterator, too: no text, no
    // additional space, no confidence.
    [Fact]
    public void NullBestChoiceInTextlineTest()
    {
        if (!TryGetEnvironment(out string reference, out string corpus))
        {
            return;
        }
        (IteratorsTestApi api, _) = FindCase(reference, corpus, "fast", l => l == "eng", it => CountWords(it) >= 3);
        ResultIterator r_it = api.GetIterator()!;

        // Get the first three words of the first text line.
        var line = new ResultIterator(r_it);
        line.Begin();
        var second = new ResultIterator(line);
        Assert.True(second.Next(PageIteratorLevel.RIL_WORD));
        var third = new ResultIterator(second);
        Assert.True(third.Next(PageIteratorLevel.RIL_WORD));
        Assert.False(third.IsAtBeginningOf(PageIteratorLevel.RIL_TEXTLINE));
        string prefix = TextOf(line, PageIteratorLevel.RIL_WORD) + " " + TextOf(second, PageIteratorLevel.RIL_WORD) +
                        " " + TextOf(third, PageIteratorLevel.RIL_WORD);
        string without_second = TextOf(line, PageIteratorLevel.RIL_WORD) + " " +
                                TextOf(third, PageIteratorLevel.RIL_WORD);

        // The text line without its second word, for both kinds of iterators.
        var ltr_line = new LTRResultIterator(line);
        string text_line = TextOf(line, PageIteratorLevel.RIL_TEXTLINE);
        string ltr_text_line = TextOf(ltr_line, PageIteratorLevel.RIL_TEXTLINE);
        Assert.True(text_line.StartsWith(prefix, StringComparison.Ordinal), text_line);
        Assert.True(ltr_text_line.StartsWith(prefix, StringComparison.Ordinal), ltr_text_line);
        string expected = without_second + text_line.Substring(prefix.Length);
        string ltr_expected = without_second + ltr_text_line.Substring(prefix.Length);

        WERD_RES word = second.it_.word()!;
        WERD_CHOICE best_choice = word.best_choice!;
        Assert.True(second.Confidence(PageIteratorLevel.RIL_WORD) > 0.0f);

        // A best_choice without any character has no symbol.
        var empty_choice = new WERD_CHOICE(word.uch_set!);
        word.best_choice = empty_choice;
        Assert.Null(second.GetUTF8Text(PageIteratorLevel.RIL_SYMBOL));

        word.best_choice = null;
        Assert.Null(second.GetUTF8Text(PageIteratorLevel.RIL_WORD));
        Assert.Null(second.GetUTF8Text(PageIteratorLevel.RIL_SYMBOL));
        Assert.Equal(0.0f, second.Confidence(PageIteratorLevel.RIL_WORD));
        Assert.Equal(0.0f, second.Confidence(PageIteratorLevel.RIL_SYMBOL));
        Assert.True(line.Confidence(PageIteratorLevel.RIL_TEXTLINE) > 0.0f);
        Assert.Equal(expected, TextOf(line, PageIteratorLevel.RIL_TEXTLINE));
        Assert.Equal(ltr_expected, TextOf(ltr_line, PageIteratorLevel.RIL_TEXTLINE));

        word.best_choice = best_choice;
        Assert.Equal(text_line, TextOf(line, PageIteratorLevel.RIL_TEXTLINE));
        Assert.NotNull(r_it);
    }

    // Every symbol of every word has a text and a confidence (NonNullConfidencesTest).
    [Fact]
    public void NonNullConfidencesTest()
    {
        if (!TryGetEnvironment(out string reference, out string corpus))
        {
            return;
        }
        (IteratorsTestApi api, _) = FindCase(reference, corpus, "fast", l => l == "eng", it => CountWords(it) >= 3);
        ResultIterator r_it = api.GetIterator()!;
        // Iterate over the words.
        do
        {
            byte[]? word_str = r_it.GetUTF8Text(PageIteratorLevel.RIL_WORD);
            if (word_str != null)
            {
                Assert.False(r_it.Empty(PageIteratorLevel.RIL_WORD));
                Assert.False(r_it.Empty(PageIteratorLevel.RIL_SYMBOL));
                var s_it = new ResultIterator(r_it);
                do
                {
                    byte[]? char_str = s_it.GetUTF8Text(PageIteratorLevel.RIL_SYMBOL);
                    Assert.NotNull(char_str);
                    float confidence = s_it.Confidence(PageIteratorLevel.RIL_SYMBOL);
                    Assert.InRange(confidence, 0.0f, 100.0f);
                } while (!s_it.IsAtFinalElement(PageIteratorLevel.RIL_WORD, PageIteratorLevel.RIL_SYMBOL) &&
                         s_it.Next(PageIteratorLevel.RIL_SYMBOL));
            }
        } while (r_it.Next(PageIteratorLevel.RIL_WORD));
    }
}
