// Tests of the font attributes through the API: lstm_font_attributes (ccmain/fontstyle.cpp) and the output of the
// attributes by the hOCR, ALTO and PAGE renderers.
//
// Ported from upstream unittest/fontstyle_test.cc (FontStyleApiTest) and unittest/fontattributes_test.cc
// (FontAttributesTest), tag 5.5.5. Changes, all because the page layout of the column modes is not ported yet
// (docs/BASEAPI.md: PSM 1-4, 11, 12 need AutoPageSeg, M4):
//  - the page segmentation mode is PSM_SINGLE_BLOCK instead of PSM_AUTO. phototest.tif has one column of text, so the
//    text lines are the same; the number of lines is taken from the first run, as upstream does, and the tests that
//    upstream runs for PSM_AUTO and PSM_SINGLE_BLOCK (FindsUnderlinedLine, RulingIsNoUnderline) run for the second
//    mode only;
//  - FindsStylesInRotatedPage is not ported: it needs the vertical text lines that PSM_AUTO finds in a page that lies
//    on its side (the single block mode cannot).
// The tests need eng.traineddata and phototest.tif of the corpus (TESS_CORPUS_DIR); locally they return quietly when
// it is not set and fail in CI. The models run with the generic dot product like the references.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Leptonica;
using Tesseract.CCMain;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using BLOCK_RES_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK_RES>.Iterator;
using ROW_RES_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ROW_RES>.Iterator;
using Xunit.Abstractions;

namespace Tesseract.Tests.CCMain;

// A word with the font attributes which the API reports for it (StyledWord of upstream).
internal sealed class StyledWord
{
    internal string text = string.Empty;

    // Index of the text line of the word in the unchanged image, or -1.
    internal int line = -1;
    internal bool bold;
    internal bool italic;
    internal bool underlined;
    internal bool has_font_name;
    internal int font_id;
    internal int pointsize;
}

// The test environment: the corpus directory and the helpers that both test classes need.
internal static class FontStyleEnvironment
{
    // Returns the corpus directory, or null (locally only) if it is not set.
    internal static string? CorpusDirectory()
    {
        string corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(corpus))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                         "TESS_CORPUS_DIR is required in CI.");
            return null;
        }
        return corpus;
    }

    internal static readonly List<KeyValuePair<string, string>> Variables = new List<KeyValuePair<string, string>>
    {
        new KeyValuePair<string, string>("dotproduct", "generic"),
    };

    // Starts the API for eng with the fast model.
    internal static TessBaseApi StartApi(string corpus, PageSegMode mode)
    {
        var api = new TessBaseApi();
        int rc = api.Init(Path.Combine(corpus, "models", "tessdata_fast"), "eng", OcrEngineMode.OEM_LSTM_ONLY, null,
                          Variables);
        Assert.True(rc == 0, "Init failed with " + rc);
        api.SetPageSegMode(mode);
        return api;
    }

    // Recognizes the image and returns its words. When line_boxes is empty, it receives the boxes of the text lines as
    // left, top, right, bottom. Changes of the image can add or split lines, so later calls find the line of a word by
    // its position.
    internal static List<StyledWord> Recognize(TessBaseApi api, Pix pix, List<int[]> line_boxes)
    {
        var words = new List<StyledWord>();
        bool first = line_boxes.Count == 0;
        api.SetImage(pix);
        Assert.Equal(0, api.Recognize());
        ResultIterator? it = api.GetIterator();
        Assert.NotNull(it);
        do
        {
            var box = new int[4];
            if (first && it!.IsAtBeginningOf(PageIteratorLevel.RIL_TEXTLINE))
            {
                it.BoundingBox(PageIteratorLevel.RIL_TEXTLINE, out box[0], out box[1], out box[2], out box[3]);
                line_boxes.Add(box);
                box = new int[4];
            }
            var word = new StyledWord();
            byte[]? text = it!.GetUTF8Text(PageIteratorLevel.RIL_WORD);
            word.text = text == null ? string.Empty : System.Text.Encoding.UTF8.GetString(text);
            it.BoundingBox(PageIteratorLevel.RIL_WORD, out box[0], out box[1], out box[2], out box[3]);
            int y = (box[1] + box[3]) / 2;
            for (int line = 0; line < line_boxes.Count; ++line)
            {
                if (line_boxes[line][1] <= y && y <= line_boxes[line][3])
                {
                    word.line = line;
                }
            }
            string? name = it.WordFontAttributes(out word.bold, out word.italic, out word.underlined, out bool monospace,
                                                 out bool serif, out bool smallcaps, out word.pointsize,
                                                 out word.font_id);
            word.has_font_name = name != null;
            Assert.False(monospace);
            Assert.False(serif);
            words.Add(word);
        } while (it.Next(PageIteratorLevel.RIL_WORD));
        return words;
    }

    // The number of times that a text contains another one.
    internal static int Count(string text, string part)
    {
        int count = 0;
        for (int pos = text.IndexOf(part, StringComparison.Ordinal); pos >= 0;
             pos = text.IndexOf(part, pos + 1, StringComparison.Ordinal))
        {
            ++count;
        }
        return count;
    }
}

public sealed class FontStyleApiTests
{
    private readonly ITestOutputHelper output;
    private readonly string? corpus;
    private Pix? pix_;
    private readonly List<int[]> line_boxes_ = new List<int[]>();

    public FontStyleApiTests(ITestOutputHelper output)
    {
        this.output = output;
        corpus = FontStyleEnvironment.CorpusDirectory();
        if (corpus != null)
        {
            pix_ = Pix.Read(Path.Combine(corpus, "pages", "phototest.tif"));
        }
    }

    private TessBaseApi Start(PageSegMode mode = PageSegMode.PSM_SINGLE_BLOCK)
    {
        return FontStyleEnvironment.StartApi(corpus!, mode);
    }

    private List<StyledWord> Recognize(TessBaseApi api)
    {
        return FontStyleEnvironment.Recognize(api, pix_!, line_boxes_);
    }

    // Replaces the given text line of pix_ by the result of the function for the image of the line.
    private void ChangeLine(int line, Func<Pix, Pix> change)
    {
        Assert.True((uint)line < (uint)line_boxes_.Count);
        // Use the whole width of the image to have room for a slant.
        const int kPadding = 2;
        int top = line_boxes_[line][1] - kPadding;
        int height = line_boxes_[line][3] - line_boxes_[line][1] + 2 * kPadding;
        Box box = Box.Create(0, top, pix_!.Width, height);
        Pix? line_pix = pix_.ClipRectangle(box, out _);
        Assert.NotNull(line_pix);
        Pix changed = change(line_pix!);
        pix_.Rasterop(0, top, pix_.Width, height, L.PIX_SRC, changed, 0, 0);
    }

    private static Pix Shear(Pix line)
    {
        return Pix.HShear(null, line, line.Height / 2, MathF.Atan(0.25f), L.L_BRING_IN_WHITE);
    }

    private static Pix Dilate(Pix line)
    {
        return Pix.DilateBrick(null, line, 3, 3);
    }

    // Without the parameter, words recognized by LSTM have no font attributes.
    [Fact]
    public void DisabledByDefault()
    {
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped locally.");
            return;
        }
        using TessBaseApi api = Start();
        Assert.True(api.GetBoolVariable("lstm_font_attributes", out bool enabled));
        Assert.False(enabled);
        // Slanted text is the best candidate for a wrong result.
        List<StyledWord> words = Recognize(api);
        ChangeLine(3, Shear);
        words = Recognize(api);
        Assert.True(words.Count > 40);
        foreach (StyledWord word in words)
        {
            Assert.False(word.bold, word.text);
            Assert.False(word.italic, word.text);
            Assert.False(word.has_font_name, word.text);
            Assert.Equal(-1, word.font_id);
        }
    }

    [Fact]
    public void RegularTextHasNoStyle()
    {
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped locally.");
            return;
        }
        using TessBaseApi api = Start();
        Assert.True(api.SetVariable("lstm_font_attributes", "1"));
        List<StyledWord> words = Recognize(api);
        Assert.True(words.Count > 40);
        Assert.Equal(8, line_boxes_.Count);
        foreach (StyledWord word in words)
        {
            Assert.False(word.bold, word.text);
            Assert.False(word.italic, word.text);
            // The attributes are an estimation, so there is no font name.
            Assert.False(word.has_font_name, word.text);
            Assert.Equal(-1, word.font_id);
            Assert.True(word.pointsize > 0, word.text);
        }
    }

    // A slanted line must be italic, a line with thicker strokes must be bold, and the other lines must stay as they are.
    [Fact]
    public void FindsItalicAndBoldLines()
    {
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped locally.");
            return;
        }
        const int kItalicLine = 3;
        const int kBoldLine = 5;
        using TessBaseApi api = Start();
        Assert.True(api.SetVariable("lstm_font_attributes", "1"));
        List<StyledWord> words = Recognize(api);
        Assert.Equal(8, line_boxes_.Count);
        ChangeLine(kItalicLine, Shear);
        // This makes the text so heavy that it fills more than half of its box.
        ChangeLine(kBoldLine, Dilate);
        words = Recognize(api);
        int num_italic_line_words = 0;
        int num_bold_line_words = 0;
        foreach (StyledWord word in words)
        {
            Assert.True(word.line >= 0, word.text);
            Assert.True(word.italic == (word.line == kItalicLine), word.text + " in line " + word.line + " italic=" + word.italic);
            Assert.True(word.bold == (word.line == kBoldLine), word.text + " in line " + word.line + " bold=" + word.bold);
            Assert.False(word.has_font_name, word.text);
            num_italic_line_words += word.line == kItalicLine ? 1 : 0;
            num_bold_line_words += word.line == kBoldLine ? 1 : 0;
        }
        Assert.True(num_italic_line_words >= 6);
        Assert.True(num_bold_line_words >= 6);

        // The hOCR output marks the words of the two lines.
        string? hocr = api.GetHOCRText(0);
        Assert.NotNull(hocr);
        Assert.Equal(num_italic_line_words, FontStyleEnvironment.Count(hocr!, "<em>"));
        Assert.Equal(num_bold_line_words, FontStyleEnvironment.Count(hocr!, "<strong>"));
    }

    // The words of a text line with a line below it must be underlined, with and without a layout analysis, which
    // removes long lines from the image. (Upstream runs PSM_AUTO and PSM_SINGLE_BLOCK; see the header.)
    [Fact]
    public void FindsUnderlinedLine()
    {
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped locally.");
            return;
        }
        const int kLine = 3;
        using TessBaseApi api = Start();
        Assert.True(api.SetVariable("lstm_font_attributes", "1"));
        List<StyledWord> words = Recognize(api);
        Assert.Equal(8, line_boxes_.Count);
        foreach (StyledWord word in words)
        {
            Assert.False(word.underlined, word.text);
        }
        // The box of the text line ends with its descenders.
        int[] box = line_boxes_[kLine];
        for (int y = box[3] - 4; y < box[3] - 1; ++y)
        {
            for (int x = box[0]; x < box[2]; ++x)
            {
                pix_!.SetPixel(x, y, 1);
            }
        }
        api.SetPageSegMode(PageSegMode.PSM_SINGLE_BLOCK);
        words = Recognize(api);
        int num_underlined = 0;
        foreach (StyledWord word in words)
        {
            if (word.line == kLine)
            {
                num_underlined += word.underlined ? 1 : 0;
            }
            else
            {
                Assert.False(word.underlined, word.text);
            }
        }
        Assert.True(num_underlined >= 6, "underlined words: " + num_underlined);
    }

    // A ruling below a text line goes on beyond the text and is no underline.
    [Fact]
    public void RulingIsNoUnderline()
    {
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped locally.");
            return;
        }
        const int kLine = 3;
        using TessBaseApi api = Start();
        Assert.True(api.SetVariable("lstm_font_attributes", "1"));
        List<StyledWord> words = Recognize(api);
        Assert.Equal(8, line_boxes_.Count);
        int[] box = line_boxes_[kLine];
        Assert.True(box[0] > 20);
        Assert.True(box[2] + 20 < pix_!.Width);
        for (int y = box[3] - 4; y < box[3] - 1; ++y)
        {
            for (int x = 4; x < pix_.Width - 4; ++x)
            {
                pix_.SetPixel(x, y, 1);
            }
        }
        api.SetPageSegMode(PageSegMode.PSM_SINGLE_BLOCK);
        words = Recognize(api);
        Assert.True(words.Count > 40);
        foreach (StyledWord word in words)
        {
            Assert.False(word.underlined, word.text);
        }
    }

    // Larger text has wider strokes, but it is not bold.
    [Fact]
    public void LargerTextIsNotBold()
    {
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped locally.");
            return;
        }
        const int kBoldLine = 5;
        using TessBaseApi api = Start();
        Assert.True(api.SetVariable("lstm_font_attributes", "1"));
        // Add a larger copy of the page below the page.
        Pix large = pix_!.Scale(1.4f, 1.4f);
        int height = pix_.Height;
        Pix page = Pix.Create(large.Width, height + large.Height, pix_.Depth);
        page.SetBlackOrWhite(L.L_SET_WHITE);
        page.Rasterop(0, 0, pix_.Width, height, L.PIX_SRC, pix_, 0, 0);
        page.Rasterop(0, height, large.Width, large.Height, L.PIX_SRC, large, 0, 0);
        pix_ = page;
        List<StyledWord> words = Recognize(api);
        Assert.Equal(16, line_boxes_.Count);
        foreach (StyledWord word in words)
        {
            Assert.False(word.bold, word.text + " in line " + word.line);
        }
        ChangeLine(kBoldLine, Dilate);
        words = Recognize(api);
        int num_bold = 0;
        foreach (StyledWord word in words)
        {
            Assert.True(word.bold == (word.line == kBoldLine), word.text + " in line " + word.line);
            num_bold += word.bold ? 1 : 0;
        }
        Assert.True(num_bold >= 6);
    }

    // White text on black must give the same attributes as black text on white.
    [Fact]
    public void FindsItalicInInverseText()
    {
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped locally.");
            return;
        }
        const int kItalicLine = 3;
        using TessBaseApi api = Start();
        Assert.True(api.SetVariable("lstm_font_attributes", "1"));
        List<StyledWord> words = Recognize(api);
        Assert.Equal(8, line_boxes_.Count);
        ChangeLine(kItalicLine, Shear);
        Pix.Invert(pix_!, pix_!);
        words = Recognize(api);
        int num_italic_line_words = 0;
        foreach (StyledWord word in words)
        {
            if (word.line < 0)
            {
                // The black background can give words outside the text.
                continue;
            }
            Assert.True(word.italic == (word.line == kItalicLine), word.text + " in line " + word.line);
            Assert.False(word.bold, word.text + " in line " + word.line);
            num_italic_line_words += word.line == kItalicLine ? 1 : 0;
        }
        Assert.True(num_italic_line_words >= 6);
    }
}

// FontAttributesTest of upstream: the output of the attributes by the renderers. The tests recognize phototest.tif,
// which has eight text lines, and give the words of the first five lines these fonts:
// line 0: bold
// line 1: italic
// line 2: bold and italic, and the words are small caps
// line 3: bold for the first word, a regular font for the other words
// line 4: bold and bold italic in turns
// The words of the other lines get no font.
public sealed class FontAttributesTests
{
    private readonly ITestOutputHelper output;
    private readonly string? corpus;

    // The fonts must live longer than the results which refer to them.
    private readonly FontInfo[] fonts_ = new FontInfo[4];

    // Expected value of the attribute STYLE for each word in ALTO.
    private readonly List<string> expected_alto_ = new List<string>();

    // Expected attributes of the element TextStyle for each word in PAGE.
    private readonly List<string> expected_page_ = new List<string>();

    // The same for each text line.
    private readonly List<string> expected_lines_ = new List<string>();

    // Number of the underlined words.
    private int num_underlined_;

    private TessBaseApi? api_;

    public FontAttributesTests(ITestOutputHelper output)
    {
        this.output = output;
        corpus = FontStyleEnvironment.CorpusDirectory();
        string[] names = { "Regular", "Italic", "Bold", "Bold Italic" };
        for (uint i = 0; i < 4; ++i)
        {
            fonts_[i] = new FontInfo();
            fonts_[i].name = names[i];
            // The properties are those of FontInfo: 1 = italic, 2 = bold.
            fonts_[i].properties = i;
            fonts_[i].universal_id = (int)i;
        }
        if (corpus != null)
        {
            api_ = FontStyleEnvironment.StartApi(corpus, PageSegMode.PSM_SINGLE_BLOCK);
            // The attributes of the fonts below are set after the recognition, so lstm_font_attributes stays off.
        }
    }

    // Returns the attributes of the first element with the given name in the text, without the name of the element, or
    // "none" if there is no such element. The name must end with the space before the attributes.
    private static string Attributes(string text, string name)
    {
        int start = text.IndexOf("<" + name, StringComparison.Ordinal);
        if (start < 0)
        {
            return "none";
        }
        int end = text.IndexOf('>', start);
        string attributes = text.Substring(start + 1 + name.Length, end - start - 1 - name.Length);
        if (attributes.Length != 0 && attributes[attributes.Length - 1] == '/')
        {
            attributes = attributes.Substring(0, attributes.Length - 1);
        }
        return attributes;
    }

    // Returns the parts of the text which start with the given string.
    private static List<string> Split(string text, string start)
    {
        var parts = new List<string>();
        int pos = text.IndexOf(start, StringComparison.Ordinal);
        while (pos >= 0)
        {
            int next = text.IndexOf(start, pos + 1, StringComparison.Ordinal);
            parts.Add(next < 0 ? text.Substring(pos) : text.Substring(pos, next - pos));
            pos = next;
        }
        return parts;
    }

    // Returns the text of the element TextStyle in the given part of a PAGE file as it is expected by the tests: the
    // attributes or an empty string.
    private static string Style(string text)
    {
        string style = Attributes(text, "TextStyle");
        return style == "none" ? string.Empty : style;
    }

    // Recognizes the image and sets the fonts.
    private void Recognize()
    {
        Pix pix = Pix.Read(Path.Combine(corpus!, "pages", "phototest.tif"));
        api_!.SetImage(pix);
        Assert.Equal(0, api_.Recognize());
        Assert.NotNull(api_.PageRes);
        int line = -1;
        int word_in_line = 0;
        ROW_RES? row = null;
        var it = new PAGE_RES_IT(api_.PageRes!);
        for (it.restart_page(); it.word() != null; it.forward())
        {
            if (!ReferenceEquals(it.row(), row))
            {
                row = it.row();
                ++line;
                word_in_line = 0;
                expected_lines_.Add(string.Empty);
            }
            WERD_RES word = it.word()!;
            bool bold = false;
            bool italic = false;
            bool smallcaps = false;
            bool underlined = false;
            bool has_font = true;
            switch (line)
            {
                case 0:
                    bold = true;
                    break;
                case 1:
                    italic = true;
                    break;
                case 2:
                    bold = italic = smallcaps = underlined = true;
                    break;
                case 3:
                    bold = word_in_line == 0;
                    break;
                case 4:
                    bold = true;
                    italic = word_in_line % 2 == 1;
                    break;
                case 5:
                    underlined = true;
                    break;
                default:
                    has_font = false;
                    break;
            }
            word.fontinfo = has_font ? fonts_[(italic ? 1 : 0) | (bold ? 2 : 0)] : null;
            word.small_caps = smallcaps;
            word.underlined = underlined;
            num_underlined_ += underlined ? 1 : 0;
            string alto = (bold ? "bold " : "") + (italic ? "italics " : "") + (smallcaps ? "smallcaps " : "") +
                          (underlined ? "underline " : "");
            if (alto.Length != 0)
            {
                alto = alto.Substring(0, alto.Length - 1);
            }
            expected_alto_.Add(alto);
            expected_page_.Add((bold ? " bold=\"true\"" : "") + (italic ? " italic=\"true\"" : "") +
                               (underlined ? " underlined=\"true\"" : "") + (smallcaps ? " smallCaps=\"true\"" : ""));
            ++word_in_line;
        }
        Assert.True(line >= 5);
        // A line has the attributes which all of its words have.
        expected_lines_[0] = " bold=\"true\"";
        expected_lines_[1] = " italic=\"true\"";
        expected_lines_[2] = " bold=\"true\" italic=\"true\" underlined=\"true\" smallCaps=\"true\"";
        expected_lines_[4] = " bold=\"true\"";
        expected_lines_[5] = " underlined=\"true\"";

        ResultIterator? result = api_.GetIterator();
        Assert.NotNull(result);
        result!.WordFontAttributes(out bool b, out _, out _, out _, out _, out _, out _, out _);
        Assert.True(b, "the API reports no font attributes");
    }

    [Fact]
    public void Hocr()
    {
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped locally.");
            return;
        }
        using TessBaseApi api = api_!;
        Recognize();
        string? text = api.GetHOCRText(0);
        Assert.NotNull(text);
        Assert.True(num_underlined_ > 0);
        Assert.Equal(num_underlined_, FontStyleEnvironment.Count(text!, "<u>"));
        Assert.Equal(num_underlined_, FontStyleEnvironment.Count(text!, "</u>"));
        // The element for underlined text is the innermost one.
        Assert.Contains("<strong><em><u>", text);
        Assert.Contains("</u></em></strong>", text);
        Assert.DoesNotContain("<u><", text);
    }

    [Fact]
    public void Alto()
    {
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped locally.");
            return;
        }
        using TessBaseApi api = api_!;
        Recognize();
        string? alto = api.GetAltoText(0);
        Assert.NotNull(alto);
        List<string> words = Split(alto!, "<String ");
        Assert.Equal(expected_alto_.Count, words.Count);
        for (int i = 0; i < words.Count; ++i)
        {
            string attributes = Attributes(words[i], "String ");
            int pos = attributes.IndexOf(" STYLE=\"", StringComparison.Ordinal);
            string style = string.Empty;
            if (pos >= 0)
            {
                style = attributes.Substring(pos + 8, attributes.IndexOf('"', pos + 8) - pos - 8);
                // The attribute is only written with a value.
                Assert.NotEmpty(style);
            }
            Assert.True(style == expected_alto_[i], "word " + i + ": " + words[i]);
        }
    }

    [Fact]
    public void PageWordLevel()
    {
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped locally.");
            return;
        }
        using TessBaseApi api = api_!;
        Assert.True(api.SetVariable("page_xml_level", "1"));
        Recognize();
        string? page = api.GetPAGEText(0);
        Assert.NotNull(page);
        List<string> lines = Split(page!, "<TextLine ");
        Assert.Equal(expected_lines_.Count, lines.Count);
        int num_words = 0;
        for (int l = 0; l < lines.Count; ++l)
        {
            List<string> words = Split(lines[l], "<Word ");
            Assert.NotEmpty(words);
            foreach (string word in words)
            {
                Assert.True(num_words < expected_page_.Count);
                // The style follows the text of the word.
                int text_end = word.IndexOf("</TextEquiv>", StringComparison.Ordinal);
                int word_end = word.IndexOf("</Word>", StringComparison.Ordinal);
                Assert.True(text_end >= 0);
                Assert.True(word_end >= 0);
                Assert.Equal(string.Empty, Style(word.Substring(0, text_end)));
                Assert.True(Style(word.Substring(text_end, word_end - text_end)) == expected_page_[num_words],
                            "word " + num_words + ": " + word);
                ++num_words;
            }
            // The style of the line follows its words and its text.
            int line_end = lines[l].IndexOf("</TextLine>", StringComparison.Ordinal);
            Assert.True(line_end >= 0);
            string line = lines[l].Substring(0, line_end);
            int last_word_end = line.LastIndexOf("</Word>", StringComparison.Ordinal);
            int text_end_line = line.LastIndexOf("</TextEquiv>", StringComparison.Ordinal);
            Assert.True(last_word_end < text_end_line);
            Assert.True(Style(line.Substring(text_end_line)) == expected_lines_[l], "line " + l);
        }
        Assert.Equal(expected_page_.Count, num_words);
    }

    [Fact]
    public void PageLineLevel()
    {
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped locally.");
            return;
        }
        using TessBaseApi api = api_!;
        Recognize();
        string? page = api.GetPAGEText(0);
        Assert.NotNull(page);
        Assert.DoesNotContain("<Word ", page);
        List<string> lines = Split(page!, "<TextLine ");
        Assert.Equal(expected_lines_.Count, lines.Count);
        for (int l = 0; l < lines.Count; ++l)
        {
            int text_end = lines[l].IndexOf("</TextEquiv>", StringComparison.Ordinal);
            int line_end = lines[l].IndexOf("</TextLine>", StringComparison.Ordinal);
            Assert.True(text_end < line_end);
            Assert.Equal(string.Empty, Style(lines[l].Substring(0, text_end)));
            Assert.True(Style(lines[l].Substring(text_end, line_end - text_end)) == expected_lines_[l], "line " + l);
        }
    }

    // Words without font attributes must not change the output.
    [Fact]
    public void NoAttributes()
    {
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped locally.");
            return;
        }
        using TessBaseApi api = api_!;
        Pix pix = Pix.Read(Path.Combine(corpus, "pages", "phototest.tif"));
        api.SetImage(pix);
        Assert.Equal(0, api.Recognize());
        var it = new PAGE_RES_IT(api.PageRes!);
        for (it.restart_page(); it.word() != null; it.forward())
        {
            it.word()!.fontinfo = null;
            it.word()!.small_caps = false;
            it.word()!.underlined = false;
        }
        string? alto = api.GetAltoText(0);
        Assert.NotNull(alto);
        Assert.DoesNotContain("STYLE", alto);
        string? hocr = api.GetHOCRText(0);
        Assert.NotNull(hocr);
        Assert.DoesNotContain("<u>", hocr);
        foreach (string level in new[] { "0", "1" })
        {
            Assert.True(api.SetVariable("page_xml_level", level));
            string? page = api.GetPAGEText(0);
            Assert.NotNull(page);
            Assert.DoesNotContain("TextStyle", page);
        }
    }
}
