// The font style estimation (ccmain/fontstyle.cpp, parameter lstm_font_attributes) and the functions of ccmain/output.cpp
// against the real upstream 5.5.5 library (tests/native/fontstyle/harness.cpp, written to fontstyle-expected.txt by
// tools/reference/390-fontstyle-reference.sh, dotproduct=generic).
//
// The test makes the same input as the harness, with the same calls of the same generator in the same order, and compares
// every dumped row as text (the floats as their bits):
//  - SHAPE, WEIGHTS, UNDER, NAMELESS: MeasureTextShape, SetWordWeights, FindUnderlinedWords and NamelessFont on
//    generated images and words;
//  - NEWLINE: determine_newline_type on generated words and blocks;
//  - NUMSTR: acceptable_number_string with the unicharset of eng (fast);
//  - the runs of the API with lstm_font_attributes on the line images of the tessclass reference (psm7 for every case,
//    psm13, psm6 and the run without the parameter for the first three cases of every model, the page of three lines
//    with a bold, a sheared and underlined line, also inverted) and on phototest.tif with the changes of the API tests:
//    the font attributes of every word (WordFontAttributes), the number of style elements of the hOCR output, the STYLE
//    attributes of the ALTO output, and count_alphas, count_alphanums and get_rep_char of every word (WORDFN).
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
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using Image = Tesseract.CCStruct.Image;

namespace Tesseract.Tests.CCMain;

public sealed class FontStyleReferenceTests
{
    private readonly ITestOutputHelper output;

    public FontStyleReferenceTests(ITestOutputHelper output) => this.output = output;

    // The angle of the shear of the test lines: atan(0.25) as a float constant, the same in the harness.
    private const float kShearAngle = 0.24497867f;

    private sealed class CaseRow
    {
        internal string Id = string.Empty;
        internal string Quality = string.Empty;
        internal string Lang = string.Empty;
        internal string Image = string.Empty;
    }

    // The generator of the synthetic input (Rng of the harness).
    private sealed class Rng
    {
        private uint state;

        internal Rng(uint seed)
        {
            unchecked
            {
                state = seed * 2654435761u + 12345u;
            }
        }

        internal uint Next()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state;
        }

        // A number from lo to hi, both included.
        internal int Range(int lo, int hi)
        {
            return lo + (int)(Next() % (uint)(hi - lo + 1));
        }
    }

    private static string N(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string B(bool value) => value ? "1" : "0";

    private static string Bits(float value) =>
        BitConverter.SingleToInt32Bits(value).ToString("x8", CultureInfo.InvariantCulture);

    private static string Hex(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return "-";
        }
        var text = new StringBuilder();
        foreach (byte b in bytes)
        {
            text.Append(b.ToString("x2", CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    private static string HexString(string s) => Hex(Encoding.UTF8.GetBytes(s));

    private static void SetBit(Pix pix, int x, int y)
    {
        if (x >= 0 && y >= 0 && x < pix.Width && y < pix.Height)
        {
            pix.SetPixel(x, y, 1);
        }
    }

    // ---- part 1 ------------------------------------------------------------------------------------------------

    private static void DumpShapes(List<string> lines)
    {
        for (int i = 0; i < 240; ++i)
        {
            var r = new Rng((uint)(1000 + i));
            int w = r.Range(30, 160);
            int h = r.Range(10, 70);
            Pix pix = Pix.Create(w, h, 1);
            int bars = r.Range(0, 6);
            int sw = r.Range(1, 7);
            float slant = r.Range(-45, 45) / 100.0f;
            int gap = r.Range(sw + 3, 30);
            int x0 = r.Range(5, 20);
            for (int y = 0; y < h; ++y)
            {
                int shift = (int)MathF.Round(slant * (h - 1 - y), MidpointRounding.AwayFromZero);
                for (int b = 0; b < bars; ++b)
                {
                    for (int x = 0; x < sw; ++x)
                    {
                        SetBit(pix, x0 + b * gap + shift + x, y);
                    }
                }
            }
            int specks = r.Range(0, 3) * 10;
            for (int k = 0; k < specks; ++k)
            {
                int x = r.Range(0, w - 1);
                int y = r.Range(0, h - 1);
                SetBit(pix, x, y);
            }
            var shape = new TextShape();
            shape.slant = 7.0f;
            shape.stroke_width = 9.0f;
            bool ok = FontStyle.MeasureTextShape(new Image(pix), shape);
            lines.Add("SHAPE\t" + i + "\t" + B(ok) + "\t" + Bits(shape.slant) + "\t" + B(shape.has_slant) + "\t" +
                      Bits(shape.stroke_width));
        }
    }

    private static void DumpWeights(List<string> lines)
    {
        for (int i = 0; i < 240; ++i)
        {
            var r = new Rng((uint)(2000 + i));
            var words = new List<WordStrokes>();
            int num_rows = r.Range(1, 8);
            for (int row = 0; row < num_rows; ++row)
            {
                int num_words = r.Range(1, 10);
                int base_whole = r.Range(8, 30);
                bool base_half = r.Range(0, 1) != 0;
                float base_x = base_whole + (base_half ? 0.5f : 0.0f);
                float base_stroke = r.Range(8, 24) / 4.0f;
                for (int k = 0; k < num_words; ++k)
                {
                    var word = new WordStrokes();
                    word.row = row;
                    word.x_height = base_x + (r.Range(0, 3) == 0 ? r.Range(-2, 2) : 0);
                    word.stroke = base_stroke + (r.Range(0, 5) == 0 ? r.Range(0, 12) / 4.0f : 0.0f);
                    word.height = word.x_height * (1.0f + r.Range(0, 12) / 10.0f);
                    word.has_lower = r.Range(0, 9) < 7;
                    word.capitals_only = !word.has_lower && r.Range(0, 1) != 0;
                    word.reliable = r.Range(0, 9) < 8;
                    word.italic = r.Range(0, 9) < 2;
                    words.Add(word);
                }
            }
            FontStyle.SetWordWeights(words);
            lines.Add("WEIGHTS\t" + i + "\t" + words.Count + "\t" + string.Join(",", words.Select(w => Bits(w.weight))));
        }
    }

    private static void DumpUnderlines(List<string> lines)
    {
        for (int i = 0; i < 160; ++i)
        {
            var r = new Rng((uint)(3000 + i));
            int width = r.Range(200, 500);
            int height = r.Range(60, 120);
            int x_height_whole = r.Range(10, 24);
            bool x_height_half = r.Range(0, 1) != 0;
            float x_height = x_height_whole + (x_height_half ? 0.5f : 0.0f);
            int rise = r.Range(0, 20);
            int baseRow = r.Range(35, 50);
            Pix pix = Pix.Create(width, height, 1);
            var baseline = new List<float>(new float[width]);
            for (int x = 0; x < width; ++x)
            {
                baseline[x] = baseRow - (float)rise * x / (width - 1);
            }
            int row_of(int x) => (int)MathF.Floor(baseline[x] + 0.5f);
            var words = new List<(int first, int second)>();
            int num_words = r.Range(1, 5);
            int left = r.Range(10, 30);
            int stem_height = (int)x_height;
            for (int w = 0; w < num_words; ++w)
            {
                int right = left + r.Range(20, 90);
                for (int stem = left; stem + 3 <= right + 1; stem += 9)
                {
                    for (int x = stem; x < stem + 3 && x < width; ++x)
                    {
                        for (int y = row_of(x) - stem_height; y < row_of(x); ++y)
                        {
                            SetBit(pix, x, y);
                        }
                    }
                }
                words.Add((left, right));
                left = right + r.Range(12, 30);
            }
            int num_lines = r.Range(0, 3);
            for (int k = 0; k < num_lines; ++k)
            {
                int first = words[r.Range(0, num_words - 1)].first;
                int last = words[r.Range(0, num_words - 1)].second;
                int extra = r.Range(0, 1) != 0 ? r.Range(0, 40) : 0;
                int offset = r.Range(-3, 8);
                int thickness = r.Range(1, 4);
                for (int x = first; x <= last + extra && x < width; ++x)
                {
                    for (int y = row_of(x) + offset; y < row_of(x) + offset + thickness; ++y)
                    {
                        SetBit(pix, x, y);
                    }
                }
            }
            int specks = r.Range(0, 2) * 8;
            for (int k = 0; k < specks; ++k)
            {
                int x = r.Range(0, width - 1);
                int y = r.Range(0, height - 1);
                SetBit(pix, x, y);
            }
            List<bool> flags = FontStyle.FindUnderlinedWords(new Image(pix), baseline, x_height, words);
            lines.Add("UNDER\t" + i + "\t" + string.Concat(flags.Select(f => f ? "1" : "0")));
        }
    }

    private static void DumpNameless(List<string> lines)
    {
        for (int bold = 0; bold < 2; ++bold)
        {
            for (int italic = 0; italic < 2; ++italic)
            {
                FontInfo font = FontStyle.NamelessFont(bold != 0, italic != 0);
                lines.Add("NAMELESS\t" + bold + italic + "\t" + font.properties + "\t" + font.universal_id + "\t" +
                          B(font.name == null));
            }
        }
    }

    private static void DumpNewlines(List<string> lines)
    {
        for (int i = 0; i < 96; ++i)
        {
            var r = new Rng((uint)(4000 + i));
            int block_space = r.Range(-5, 20);
            int block_right = r.Range(100, 300);
            int block_top = r.Range(50, 120);
            var block = new BLOCK("block", true, 0, (short)block_space, 0, 0, (short)block_right, (short)block_top);
            var other = new BLOCK("other", true, 0, 3, 0, 0, 100, 50);
            var blobs = new C_BLOB_LIST();
            var blob_it = new C_BLOB_IT(blobs);
            int left = r.Range(0, 200);
            int bottom = r.Range(0, 50);
            int blob_width = r.Range(5, 60);
            int blob_height = r.Range(5, 30);
            blob_it.AddAfterThenMove(C_BLOB.FakeBlob(new TBOX((short)left, (short)bottom, (short)(left + blob_width),
                                                              (short)(bottom + blob_height))));
            int blanks = r.Range(0, 3);
            bool end_of_line = r.Range(0, 3) != 0;
            var word = new WERD(blobs, (byte)blanks, null);
            word.set_flag(WERD_FLAGS.W_EOL, end_of_line);
            var next_blobs = new C_BLOB_LIST();
            var next_blob_it = new C_BLOB_IT(next_blobs);
            int next_left = r.Range(0, 250);
            int next_bottom = r.Range(0, 50);
            int next_width = r.Range(5, 90);
            int next_height = r.Range(5, 30);
            next_blob_it.AddAfterThenMove(C_BLOB.FakeBlob(new TBOX((short)next_left, (short)next_bottom,
                                                                   (short)(next_left + next_width),
                                                                   (short)(next_bottom + next_height))));
            int next_blanks = r.Range(0, 2);
            var next_word = new WERD(next_blobs, (byte)next_blanks, null);
            int mode = r.Range(0, 3);
            WERD? next_word_ptr = mode == 0 ? null : next_word;
            BLOCK? next_block_ptr = mode == 1 ? null : (mode == 2 ? other : block);
            char value = Output.determine_newline_type(word, block, next_word_ptr, next_block_ptr);
            lines.Add("NEWLINE\t" + i + "\t" + (int)value);
        }
    }

    // ---- part 2 and 3 ------------------------------------------------------------------------------------------

    private static readonly List<KeyValuePair<string, string>> BaseVariables = new List<KeyValuePair<string, string>>
    {
        new KeyValuePair<string, string>("dotproduct", "generic"),
        new KeyValuePair<string, string>("ocr_devanagari_split_strategy", "0"),
        new KeyValuePair<string, string>("pageseg_devanagari_split_strategy", "0"),
    };

    private static TessBaseApi StartApi(string corpus, string quality, string lang, bool attributes)
    {
        var variables = new List<KeyValuePair<string, string>>(BaseVariables)
        {
            new KeyValuePair<string, string>("lstm_font_attributes", attributes ? "1" : "0"),
        };
        var api = new TessBaseApi();
        int rc = api.Init(Path.Combine(corpus, "models", "tessdata_" + quality), lang, OcrEngineMode.OEM_LSTM_ONLY, null,
                          variables);
        Assert.True(rc == 0, "Init failed for " + quality + " " + lang + " with " + rc);
        return api;
    }

    // The edge-case images are used only when they are real lines (UsedImage of the harness).
    private static bool UsedImage(string image)
    {
        if (!image.StartsWith("edge_", StringComparison.Ordinal))
        {
            return true;
        }
        return image is "edge_inverted.png" or "edge_rgb.png" or "edge_1bit.png" or "edge_1bit_inverted.png" or
            "edge_wide.png";
    }

    private static void DumpNumberStrings(List<string> lines, TessBaseApi api)
    {
        var strings = new List<byte[]>();
        foreach (string s in new[] { "$1,234.56", "(12%)", "12%", "12)", "(12", "-", "", "+1", "1.", "50%)", "(%)", "$",
                                     "1-2-3", "1,5", ".5", "12.5%)", "%", "))", "(", "+-1", "a1", "1a" })
        {
            strings.Add(Encoding.ASCII.GetBytes(s));
        }
        var r = new Rng(5000);
        const string alphabet = "0123456789012345678901234567890123456789$.,-+()%a";
        for (int i = 0; i < 300; ++i)
        {
            var s = new StringBuilder();
            int length = r.Range(1, 8);
            for (int k = 0; k < length; ++k)
            {
                s.Append(alphabet[r.Range(0, alphabet.Length - 1)]);
            }
            strings.Add(Encoding.ASCII.GetBytes(s.ToString()));
        }
        // Characters of several bytes: the euro sign.
        strings.Add(new byte[] { 0xe2, 0x82, 0xac, (byte)'5' });
        strings.Add(new byte[] { (byte)'5', 0xe2, 0x82, 0xac });
        int index = 0;
        foreach (byte[] s in strings)
        {
            var lengths = new List<byte>();
            for (int k = 0; k < s.Length;)
            {
                byte c = s[k];
                int n = c < 0x80 ? 1 : (c < 0xe0 ? 2 : (c < 0xf0 ? 3 : 4));
                lengths.Add((byte)n);
                k += n;
            }
            bool ok = api.Tess!.acceptable_number_string(s, lengths.ToArray());
            lines.Add("NUMSTR\t" + index++ + "\t" + Hex(s) + "\t" + B(ok));
        }
    }

    // The values of the style attributes of the ALTO output, hex, in the order of the output.
    private static string AltoStyles(string alto)
    {
        var result = new StringBuilder();
        const string key = " STYLE=\"";
        for (int pos = alto.IndexOf(key, StringComparison.Ordinal); pos >= 0;
             pos = alto.IndexOf(key, pos + 1, StringComparison.Ordinal))
        {
            int end = alto.IndexOf('"', pos + key.Length);
            if (result.Length != 0)
            {
                result.Append('|');
            }
            result.Append(alto, pos + key.Length, end - pos - key.Length);
        }
        return HexString(result.ToString());
    }

    // Recognizes the image set in the API and dumps the words (DumpRun of the harness).
    private static void DumpRun(List<string> lines, string run, TessBaseApi api, List<int[]>? line_boxes,
                                bool function_rows)
    {
        int rc = api.Recognize();
        lines.Add("RUN\t" + run + "\t" + rc);
        if (rc != 0)
        {
            return;
        }
        bool first = line_boxes != null && line_boxes.Count == 0;
        ResultIterator? it = api.GetIterator();
        if (it != null)
        {
            int index = 0;
            do
            {
                var box = new int[4];
                if (first && it.IsAtBeginningOf(PageIteratorLevel.RIL_TEXTLINE))
                {
                    it.BoundingBox(PageIteratorLevel.RIL_TEXTLINE, out box[0], out box[1], out box[2], out box[3]);
                    line_boxes!.Add(box);
                    box = new int[4];
                }
                byte[]? text = it.GetUTF8Text(PageIteratorLevel.RIL_WORD);
                it.BoundingBox(PageIteratorLevel.RIL_WORD, out box[0], out box[1], out box[2], out box[3]);
                int line = -1;
                if (line_boxes != null)
                {
                    int y = (box[1] + box[3]) / 2;
                    for (int k = 0; k < line_boxes.Count; ++k)
                    {
                        if (line_boxes[k][1] <= y && y <= line_boxes[k][3])
                        {
                            line = k;
                        }
                    }
                }
                string? name = it.WordFontAttributes(out bool bold, out bool italic, out bool underlined,
                                                     out bool monospace, out bool serif, out bool smallcaps,
                                                     out int pointsize, out int font_id);
                lines.Add("W\t" + run + "\t" + index++ + "\t" + Hex(text ?? Array.Empty<byte>()) + "\t" + box[0] + "," +
                          box[1] + "," + box[2] + "," + box[3] + "\t" + B(bold) + "," + B(italic) + "," + B(underlined) +
                          "," + B(monospace) + "," + B(serif) + "," + B(smallcaps) + "\t" + pointsize + "\t" + font_id +
                          "\t" + B(name != null) + "\t" + line);
            } while (it.Next(PageIteratorLevel.RIL_WORD));
        }
        string hocr = api.GetHOCRText(0) ?? string.Empty;
        lines.Add("HOCR\t" + run + "\t" + FontStyleEnvironment.Count(hocr, "<strong>") + "\t" +
                  FontStyleEnvironment.Count(hocr, "<em>") + "\t" + FontStyleEnvironment.Count(hocr, "<u>"));
        lines.Add("ALTO\t" + run + "\t" + AltoStyles(api.GetAltoText(0) ?? string.Empty));
        if (function_rows && api.PageRes != null)
        {
            var page_res_it = new PAGE_RES_IT(api.PageRes);
            int index = 0;
            for (page_res_it.restart_page(); page_res_it.word() != null; page_res_it.forward())
            {
                WERD_RES word = page_res_it.word()!;
                if (word.best_choice == null)
                {
                    continue;
                }
                var row = new StringBuilder("WORDFN\t" + run + "\t" + index++ + "\t" +
                                            api.Tess!.count_alphas(word.best_choice) + "\t" +
                                            api.Tess.count_alphanums(word.best_choice) + "\t");
                uint length = word.reject_map.length();
                for (uint k = 0; k <= length; ++k)
                {
                    word.reject_map.initialise(length);
                    for (uint j = 0; j < k && j < length; ++j)
                    {
                        word.reject_map[j].setrej_tess_failure();
                    }
                    row.Append(k == 0 ? "" : ",").Append(api.Tess.get_rep_char(word));
                }
                lines.Add(row.ToString());
            }
        }
    }

    // One line of the page: the image of the case as a binary image with a white border (LineImage of the harness).
    private static Pix LineImage(Pix pix)
    {
        return pix.ConvertTo1(128).AddBorder(6, 0);
    }

    // The page of three lines with PSM 6 (ComposePage of the harness).
    private static Pix ComposePage(List<Pix> pixs)
    {
        var lines = new List<Pix>();
        for (int i = 0; i < pixs.Count; ++i)
        {
            Pix line = LineImage(pixs[i]);
            if (i == 1)
            {
                line = Pix.DilateBrick(null, line, 3, 3);
            }
            else if (i == 2)
            {
                line = Pix.HShear(null, line, line.Height / 2, kShearAngle, L.L_BRING_IN_WHITE);
                for (int y = line.Height - 4; y < line.Height - 2; ++y)
                {
                    for (int x = 8; x < line.Width - 8; ++x)
                    {
                        SetBit(line, x, y);
                    }
                }
            }
            lines.Add(line);
        }
        int width = 0;
        int height = 20;
        foreach (Pix line in lines)
        {
            width = Math.Max(width, line.Width);
            height += line.Height + 30;
        }
        Pix page = Pix.Create(width + 40, height, 1);
        int top = 20;
        foreach (Pix line in lines)
        {
            page.Rasterop(10, top, line.Width, line.Height, L.PIX_SRC, line, 0, 0);
            top += line.Height + 30;
        }
        return page;
    }

    private static void ChangeLine(Pix pix, int[] box, int kind)
    {
        const int kPadding = 2;
        int top = box[1] - kPadding;
        int height = box[3] - box[1] + 2 * kPadding;
        Box clip = Box.Create(0, top, pix.Width, height);
        Pix line = pix.ClipRectangle(clip, out _)!;
        Pix changed = kind == 0 ? Pix.HShear(null, line, line.Height / 2, kShearAngle, L.L_BRING_IN_WHITE)
                                : Pix.DilateBrick(null, line, 3, 3);
        pix.Rasterop(0, top, pix.Width, height, L.PIX_SRC, changed, 0, 0);
    }

    private static void DumpPhoto(List<string> lines, string corpus)
    {
        Pix pix = Pix.Read(Path.Combine(corpus, "pages", "phototest.tif"));
        using TessBaseApi api = StartApi(corpus, "fast", "eng", true);
        api.SetPageSegMode(PageSegMode.PSM_SINGLE_BLOCK);
        var line_boxes = new List<int[]>();
        api.SetImage(pix);
        DumpRun(lines, "photo/page", api, line_boxes, true);
        if (line_boxes.Count > 5)
        {
            ChangeLine(pix, line_boxes[3], 0);
            ChangeLine(pix, line_boxes[5], 1);
            api.SetImage(pix);
            DumpRun(lines, "photo/styled", api, line_boxes, false);
            int[] box = line_boxes[3];
            for (int y = box[3] - 4; y < box[3] - 1; ++y)
            {
                for (int x = box[0]; x < box[2]; ++x)
                {
                    SetBit(pix, x, y);
                }
            }
            api.SetImage(pix);
            DumpRun(lines, "photo/underlined", api, line_boxes, false);
            Pix.Invert(pix, pix);
            api.SetImage(pix);
            DumpRun(lines, "photo/inverted", api, line_boxes, false);
        }
    }

    private bool TryGetEnvironment(out string reference, out string expectedPath, out string corpus)
    {
        reference = Environment.GetEnvironmentVariable("TESS_FONTSTYLE_REFERENCE") ?? string.Empty;
        string expectedFile = Environment.GetEnvironmentVariable("TESS_FONTSTYLE_EXPECTED") ?? string.Empty;
        corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR") ?? string.Empty;
        expectedPath = string.IsNullOrWhiteSpace(expectedFile) && !string.IsNullOrWhiteSpace(reference)
                           ? Path.Combine(reference, "fontstyle-expected.txt")
                           : expectedFile;
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(expectedPath) ||
            string.IsNullOrWhiteSpace(corpus))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                         "TESS_FONTSTYLE_REFERENCE, TESS_FONTSTYLE_EXPECTED and TESS_CORPUS_DIR are required in CI.");
            output.WriteLine("The font style reference or the corpus is not available; the check is skipped locally.");
            return false;
        }
        Assert.True(File.Exists(expectedPath), "Missing " + expectedPath);
        return true;
    }

    private static List<CaseRow> ReadCases(string path)
    {
        var rows = new List<CaseRow>();
        foreach (string line in File.ReadLines(path))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }
            string[] f = line.Split('\t');
            Assert.True(f.Length >= 4, "Bad case row: " + line);
            if (f[0] == "id")
            {
                continue;
            }
            rows.Add(new CaseRow { Id = f[0], Quality = f[1], Lang = f[2], Image = f[3] });
        }
        return rows;
    }

    private static List<string> MakeLines(string reference, string corpus, out int runs)
    {
        var lines = new List<string>();
        lines.Add("HARNESS\tfontstyle\t1");
        lines.Add("VERSION\t" + TessBaseApi.Version());
        DumpShapes(lines);
        DumpWeights(lines);
        DumpUnderlines(lines);
        DumpNameless(lines);
        DumpNewlines(lines);
        using (TessBaseApi api = StartApi(corpus, "fast", "eng", false))
        {
            DumpNumberStrings(lines, api);
        }

        List<CaseRow> cases = ReadCases(Path.Combine(reference, "cases.tsv"));
        var seen_per_model = new Dictionary<string, int>();
        var first_images = new SortedDictionary<string, List<Pix>>(StringComparer.Ordinal);
        runs = 0;
        foreach (CaseRow c in cases)
        {
            if (!UsedImage(c.Image))
            {
                continue;
            }
            string model = c.Quality + "|" + c.Lang;
            seen_per_model.TryGetValue(model, out int index);
            seen_per_model[model] = index + 1;
            if (c.Quality == "best" && index >= 3)
            {
                continue;
            }
            Pix pix = Pix.Read(Path.Combine(reference, "images", c.Image));
            var variants = new List<(string name, PageSegMode psm, bool attributes)>
            {
                ("psm7", PageSegMode.PSM_SINGLE_LINE, true),
            };
            if (index < 3)
            {
                variants.Add(("psm13", PageSegMode.PSM_RAW_LINE, true));
                variants.Add(("psm6", PageSegMode.PSM_SINGLE_BLOCK, true));
                variants.Add(("psm7_off", PageSegMode.PSM_SINGLE_LINE, false));
            }
            foreach ((string name, PageSegMode psm, bool attributes) in variants)
            {
                using TessBaseApi api = StartApi(corpus, c.Quality, c.Lang, attributes);
                api.SetPageSegMode(psm);
                api.SetImage(pix);
                DumpRun(lines, c.Id + "/" + name, api, null, index < 3 && name == "psm7");
                ++runs;
            }
            if (index < 3 && c.Quality == "fast")
            {
                if (!first_images.TryGetValue(c.Lang, out List<Pix>? list))
                {
                    list = new List<Pix>();
                    first_images[c.Lang] = list;
                }
                list.Add(pix);
            }
        }
        foreach (KeyValuePair<string, List<Pix>> entry in first_images)
        {
            if (entry.Value.Count < 3)
            {
                continue;
            }
            for (int inverted = 0; inverted < 2; ++inverted)
            {
                Pix page = ComposePage(entry.Value);
                if (inverted != 0)
                {
                    Pix.Invert(page, page);
                }
                using TessBaseApi api = StartApi(corpus, "fast", entry.Key, true);
                api.SetPageSegMode(PageSegMode.PSM_SINGLE_BLOCK);
                api.SetImage(page);
                DumpRun(lines, "page/" + entry.Key + (inverted != 0 ? "/inv" : "/page"), api, null, false);
                ++runs;
            }
        }
        DumpPhoto(lines, corpus);
        lines.Add("DONE\t" + runs);
        return lines;
    }

    [Fact]
    public void FontStyleMatchesNative()
    {
        if (!TryGetEnvironment(out string reference, out string expectedPath, out string corpus))
        {
            return;
        }
        List<string> expected = File.ReadAllLines(expectedPath).Where(l => l.Length != 0).ToList();
        List<string> actual = MakeLines(reference, corpus, out int runs);
        var failures = new List<string>();
        int count = Math.Min(expected.Count, actual.Count);
        for (int i = 0; i < count; ++i)
        {
            if (!string.Equals(expected[i], actual[i], StringComparison.Ordinal))
            {
                failures.Add("row " + i + "\n  native:  " + expected[i] + "\n  managed: " + actual[i]);
            }
        }
        if (expected.Count != actual.Count)
        {
            failures.Add("the native reference has " + expected.Count + " rows, the managed run " + actual.Count);
        }
        output.WriteLine("compared " + count + " rows (" + runs + " runs of the API) with the native reference; " +
                         expected.Count(l => l.StartsWith("W\t", StringComparison.Ordinal)) + " words, " +
                         expected.Count(l => l.StartsWith("W\t", StringComparison.Ordinal) && l.Split('\t')[5] != "0,0,0,0,0,0") +
                         " of them with an attribute");
        Assert.True(failures.Count == 0,
                    string.Join("\n", failures.Take(20)) + (failures.Count > 20 ? "\n... " + failures.Count + " in all" : string.Empty));
    }
}
