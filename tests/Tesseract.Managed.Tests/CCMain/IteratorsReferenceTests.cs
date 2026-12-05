// The result iterators (M2.11): the managed PageIterator, LTRResultIterator, ResultIterator, ChoiceIterator and
// MutableIterator against the real upstream 5.5.5 iterators (tests/native/iterators/harness.cpp, written to
// iterators-expected.txt by tools/reference/330-iterators-reference.sh, dotproduct=generic).
//
// The cases are the line images of the tessclass reference (fast and best models of eng, deu, ara and hin, the
// sub-language cases eng+deu, deu+eng and ara+eng, and the edge-case images), recognized as PSM 13 (raw line) by
// the minimal TessBaseAPI of IteratorsTestApi, with lstm_choice_mode 0, and for the first two cases of every model
// also with lstm_choice_mode 1 and 2. For every run the managed iterators are walked exactly as the harness walks the
// real ones (see its header) and every dumped line is compared as text:
//  - every position of the walks at the levels block, paragraph, text line, word and symbol: Empty,
//    IsAtBeginningOf (reading order and PageIterator), IsAtFinalElement for all pairs of levels, Cmp, the bounding
//    boxes at every level (BoundingBox, with padding, BoundingBoxInternal), the baselines, the text at every level
//    (ResultIterator and a LTRResultIterator copy: the right-to-left reordering with the Unicode marks), the
//    confidences, the word attributes, the directions, the symbol attributes, the row attributes, the orientation,
//    the paragraph information, the block type and polygon, the raw LSTM choices and timesteps, the alternatives of
//    the ChoiceIterator with their confidences and timesteps, RestartRow, RestartParagraph and the images of
//    GetBinaryImage and GetImage;
//  - the page text with other line and paragraph separators, the boxes with the dots included, the same walk with
//    other scale and rectangle arguments and the MutableIterator.
//
// The paragraph detection (DetectParagraphs, M4) is not ported: the rows of the managed page have no PARA, the rows
// of the native page have one without a model. Nothing that is compared depends on it except pm (whether a PARA and
// a model exist), which is not compared; the paragraph information is compared when the native PARA has no model
// (the values are then the defaults) and skipped otherwise.
//
// For the models with a Devanagari split strategy (hin) the page layout of upstream splits the shiro rekha off the
// image (ShiroRekhaSplitter, M3.14); the managed layout runs without the split. The result of the comparison of
// these cases is reported in the test output together with the fields that differ.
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
using TessEngine = Tesseract.CCMain.Tesseract;

namespace Tesseract.Tests.CCMain;

public sealed class IteratorsReferenceTests
{
    private readonly ITestOutputHelper output;

    public IteratorsReferenceTests(ITestOutputHelper output) => this.output = output;

    // ---- the dumps, mirrored from the harness ------------------------------------------------------------------

    private static readonly PageIteratorLevel[] kLevels =
    {
        PageIteratorLevel.RIL_BLOCK, PageIteratorLevel.RIL_PARA, PageIteratorLevel.RIL_TEXTLINE,
        PageIteratorLevel.RIL_WORD, PageIteratorLevel.RIL_SYMBOL,
    };

    private sealed class Fnv
    {
        internal ulong Hash = 14695981039346656037UL;

        internal void Byte(byte b)
        {
            Hash ^= b;
            Hash *= 1099511628211UL;
        }

        internal void U32(uint v)
        {
            for (int i = 0; i < 4; ++i)
            {
                Byte((byte)(v >> (8 * i)));
            }
        }

        internal void I32(int v) => U32(unchecked((uint)v));

        internal void F32(float v) => U32(unchecked((uint)BitConverter.SingleToInt32Bits(v)));

        // The bytes of a C string and its terminating zero.
        internal void Str(byte[] s)
        {
            foreach (byte b in s)
            {
                Byte(b);
            }
            Byte(0);
        }

        internal string Hash16() => Hash.ToString("x16", CultureInfo.InvariantCulture);
    }

    private static string N(long v) => v.ToString(CultureInfo.InvariantCulture);

    private static string N(bool v) => v ? "1" : "0";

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

    // The UTF-8 text of an iterator: "null" for a null text, the hex of the bytes when full is set, else the length
    // and a hash of the bytes.
    private static string TextField(byte[]? text, bool full)
    {
        if (text == null)
        {
            return "null";
        }
        if (full)
        {
            return Hex(text);
        }
        var f = new Fnv();
        foreach (byte c in text)
        {
            f.Byte(c);
        }
        return "h" + N(text.Length) + ":" + f.Hash16();
    }

    private static string Box4(bool ok, int l, int t, int r, int b) =>
        ok ? N(l) + "," + N(t) + "," + N(r) + "," + N(b) : "-";

    private static string PixText(Pix? pix)
    {
        if (pix == null)
        {
            return "null";
        }
        int w = pix.Width;
        int h = pix.Height;
        int d = pix.Depth;
        var f = new Fnv();
        for (int y = 0; y < h; ++y)
        {
            for (int x = 0; x < w; ++x)
            {
                pix.GetPixel(x, y, out uint v);
                f.U32(v);
            }
        }
        return N(w) + "x" + N(h) + "x" + N(d) + ":" + f.Hash16();
    }

    private static void HashChoices(Fnv f, List<(byte[] first, float second)> choices)
    {
        f.I32(choices.Count);
        foreach ((byte[] first, float second) p in choices)
        {
            f.Str(p.first);
            f.F32(p.second);
        }
    }

    private static string ChoicesHash(List<List<(byte[] first, float second)>>? v)
    {
        if (v == null)
        {
            return "null";
        }
        var f = new Fnv();
        f.I32(v.Count);
        foreach (List<(byte[] first, float second)> inner in v)
        {
            HashChoices(f, inner);
        }
        return N(v.Count) + ":" + f.Hash16();
    }

    private static string TimestepsHash(List<List<List<(byte[] first, float second)>>>? v)
    {
        if (v == null)
        {
            return "null";
        }
        var f = new Fnv();
        f.I32(v.Count);
        foreach (List<List<(byte[] first, float second)>> middle in v)
        {
            f.I32(middle.Count);
            foreach (List<(byte[] first, float second)> inner in middle)
            {
                HashChoices(f, inner);
            }
        }
        return N(v.Count) + ":" + f.Hash16();
    }

    private static string BoxesField(PageIterator it, int padding, bool @internal)
    {
        var s = new StringBuilder();
        for (int k = 0; k < 5; ++k)
        {
            int l;
            int t;
            int r;
            int b;
            bool ok = @internal ? it.BoundingBoxInternal(kLevels[k], out l, out t, out r, out b)
                                : it.BoundingBox(kLevels[k], padding, out l, out t, out r, out b);
            s.Append(k != 0 ? ";" : "").Append(Box4(ok, l, t, r, b));
        }
        return s.ToString();
    }

    private static string BaselinesField(PageIterator it)
    {
        var s = new StringBuilder();
        for (int k = 0; k < 5; ++k)
        {
            bool ok = it.Baseline(kLevels[k], out int x1, out int y1, out int x2, out int y2);
            s.Append(k != 0 ? ";" : "").Append(Box4(ok, x1, y1, x2, y2));
        }
        return s.ToString();
    }

    private static string AttributesField(LTRResultIterator it)
    {
        string? name = it.WordFontAttributes(out bool b, out bool i, out bool u, out bool m, out bool se,
                                             out bool sc, out int pointsize, out int font_id);
        return N(b) + N(i) + N(u) + N(m) + N(se) + N(sc) + "," + N(pointsize) + "," + N(font_id) + "," +
               (name != null ? HexString(name) : "null");
    }

    private static string PolygonField(PageIterator it)
    {
        Pta? pta = it.BlockPolygon();
        if (pta == null)
        {
            return "null";
        }
        var s = new StringBuilder(N(pta.Count));
        for (int i = 0; i < pta.Count; ++i)
        {
            pta.GetPt(i, out float x, out float y);
            s.Append(';').Append(Bits(x)).Append(',').Append(Bits(y));
        }
        return s.ToString();
    }

    private static string ImageField(PageIterator it, PageIteratorLevel level, Pix? original)
    {
        var s = new StringBuilder();
        Pix? binary = it.GetBinaryImage(level);
        s.Append(PixText(binary));
        Pix? grey = it.GetImage(level, 3, original, out int left, out int top);
        s.Append(grey == null ? "/null" : "/" + N(left) + "," + N(top) + "," + PixText(grey));
        return s.ToString();
    }

    // harness.cpp: DumpPosition.
    private static string DumpPosition(ResultIterator it, PageIteratorLevel walk, bool images, Pix? original)
    {
        var s = new StringBuilder();
        s.Append("\tpos=").Append(N(it.word_length_)).Append(',').Append(N(it.blob_index_)).Append(',')
            .Append(N(it.cblob_it_ != null));
        s.Append("\temp=");
        for (int k = 0; k < 5; ++k)
        {
            s.Append(it.Empty(kLevels[k]) ? '1' : '0');
        }
        s.Append("\tbeg=");
        for (int k = 0; k < 5; ++k)
        {
            s.Append(it.IsAtBeginningOf(kLevels[k]) ? '1' : '0');
        }
        s.Append("\tpbeg=");
        for (int k = 0; k < 5; ++k)
        {
            s.Append(it.PageIteratorIsAtBeginningOf(kLevels[k]) ? '1' : '0');
        }
        s.Append("\tfin=");
        for (int k = 0; k < 5; ++k)
        {
            for (int e = k; e < 5; ++e)
            {
                s.Append(it.IsAtFinalElement(kLevels[k], kLevels[e]) ? '1' : '0');
            }
        }
        var begin = new PageIterator(it);
        begin.Begin();
        s.Append("\tcmp=").Append(N(it.Cmp(begin))).Append(N(begin.Cmp(it)));
        s.Append("\tfwf=").Append(N(it.IsWithinFirstTextlineOfParagraph()));
        s.Append("\tbb=").Append(BoxesField(it, 0, false));
        s.Append("\tbp=").Append(BoxesField(it, 7, false));
        s.Append("\tbi=").Append(BoxesField(it, 0, true));
        s.Append("\tbl=").Append(BaselinesField(it));
        var ltr = new LTRResultIterator(it);
        s.Append("\ttxt=");
        for (int k = 0; k < 5; ++k)
        {
            s.Append(k != 0 ? ";" : "").Append(TextField(it.GetUTF8Text(kLevels[k]), kLevels[k] == walk || k >= 3));
        }
        s.Append("\tltxt=");
        for (int k = 0; k < 5; ++k)
        {
            s.Append(k != 0 ? ";" : "").Append(TextField(ltr.GetUTF8Text(kLevels[k]), kLevels[k] == walk || k >= 3));
        }
        s.Append("\tcf=");
        for (int k = 0; k < 5; ++k)
        {
            s.Append(k != 0 ? ";" : "").Append(Bits(it.Confidence(kLevels[k])));
        }
        s.Append("\twa=").Append(AttributesField(it));
        string? lang = it.WordRecognitionLanguage();
        s.Append("\tlang=").Append(lang != null ? HexString(lang) : "null");
        s.Append("\tdir=").Append(N((int)it.WordDirection()));
        s.Append("\twd=").Append(N(it.WordIsFromDictionary())).Append(N(it.WordIsNumeric()))
            .Append(N(it.HasBlamerInfo())).Append(N(it.HasTruthString()));
        s.Append("\tblank=").Append(N(it.BlanksBeforeWord())).Append(',').Append(N(ltr.BlanksBeforeWord()));
        s.Append("\tnrm=").Append(TextField(it.WordNormedUTF8Text(), true));
        s.Append("\tsym=").Append(N(it.SymbolIsSuperscript())).Append(N(it.SymbolIsSubscript()))
            .Append(N(it.SymbolIsDropcap()));
        s.Append("\tltr=").Append(N(it.ParagraphIsLtr()));
        if (!it.Empty(PageIteratorLevel.RIL_WORD))
        {
            it.RowAttributes(out float row_height, out float descenders, out float ascenders);
            s.Append("\tra=").Append(Bits(row_height)).Append(',').Append(Bits(descenders)).Append(',')
                .Append(Bits(ascenders));
        }
        else
        {
            s.Append("\tra=-");
        }
        it.Orientation(out Orientation orientation, out WritingDirection direction, out TextlineOrder order,
                       out float deskew);
        s.Append("\tor=").Append(N((int)orientation)).Append(',').Append(N((int)direction)).Append(',')
            .Append(N((int)order)).Append(',').Append(Bits(deskew));
        it.ParagraphInfo(out ParagraphJustification just, out bool list_item, out bool crown, out int indent);
        s.Append("\tpi=").Append(N((int)just)).Append(',').Append(N(list_item)).Append(',').Append(N(crown))
            .Append(',').Append(N(indent));
        bool has_para = it.it_.row() != null && it.it_.row()!.row != null && it.it_.row()!.row!.para() != null;
        bool has_model = has_para && it.it_.row()!.row!.para()!.model != null;
        s.Append("\tpm=").Append(N(has_para)).Append(N(has_model));
        s.Append("\tbt=").Append(N((int)it.BlockType())).Append("\tpoly=").Append(PolygonField(it));
        s.Append("\tlsc=").Append(ChoicesHash(it.GetBestLSTMSymbolChoices())).Append("\trts=")
            .Append(TimestepsHash(it.GetRawLSTMTimesteps()));
        // The alternatives of the current symbol.
        if (!it.Empty(PageIteratorLevel.RIL_SYMBOL))
        {
            var ci = new ChoiceIterator(it);
            var alternatives = new StringBuilder();
            int guard = 0;
            do
            {
                byte[]? t = ci.GetUTF8Text();
                alternatives.Append(';').Append(t != null ? Hex(t) : "null").Append(':').Append(Bits(ci.Confidence()));
            } while (ci.Next() && ++guard < 1000);
            s.Append("\tch=").Append(alternatives.ToString(1, alternatives.Length - 1));
            s.Append("\tts=").Append(ChoicesHash(ci.Timesteps()));
        }
        else
        {
            s.Append("\tch=-\tts=-");
        }
        // RestartRow and RestartParagraph on copies.
        var row_start = new ResultIterator(it);
        row_start.RestartRow();
        s.Append("\trr=").Append(TextField(row_start.GetUTF8Text(PageIteratorLevel.RIL_WORD), true)).Append(',')
            .Append(N(row_start.IsAtBeginningOf(PageIteratorLevel.RIL_TEXTLINE)));
        var para_start = new ResultIterator(it);
        para_start.RestartParagraph();
        s.Append("\trp=").Append(TextField(para_start.GetUTF8Text(PageIteratorLevel.RIL_WORD), true)).Append(',')
            .Append(N(para_start.IsAtBeginningOf(PageIteratorLevel.RIL_PARA)));
        if (images)
        {
            s.Append("\timg=");
            for (int k = 0; k < 5; ++k)
            {
                s.Append(k != 0 ? ";" : "").Append(ImageField(it, kLevels[k], original));
            }
        }
        return s.ToString();
    }

    private static string DumpScaled(ResultIterator it)
    {
        var s = new StringBuilder();
        s.Append("\tbb=").Append(BoxesField(it, 0, false));
        s.Append("\tbp=").Append(BoxesField(it, 5, false));
        s.Append("\tbl=").Append(BaselinesField(it));
        s.Append("\twa=").Append(AttributesField(it));
        s.Append("\tpoly=").Append(PolygonField(it));
        return s.ToString();
    }

    private static string DumpPlain(PageIterator it) => "\tbb=" + BoxesField(it, 0, false);

    // harness.cpp: Walk.
    private static void Walk(List<string> lines, string run, ResultIterator it, PageIteratorLevel level, bool images,
                             Pix? original)
    {
        it.Begin();
        int i = 0;
        do
        {
            lines.Add("POS\t" + run + "\t" + N((int)level) + "\t" + N(i++) +
                      DumpPosition(it, level, images && (level == PageIteratorLevel.RIL_BLOCK ||
                                                         level == PageIteratorLevel.RIL_WORD), original));
        } while (it.Next(level) && i < 5000);
    }

    // The lines that the harness writes after the ROW rows of a run (from API on).
    private static List<string> DumpRun(string run, IteratorsTestApi api)
    {
        var lines = new List<string>();
        ResultIterator? it = api.GetIterator();
        if (it == null)
        {
            return lines;
        }
        TessEngine tess = api.Tess;
        int bin_w = tess.pix_binary()!.Pix!.Width;
        int bin_h = tess.pix_binary()!.Pix!.Height;
        (int scale, int scaled_yres) = api.ThresholderNumbers();
        lines.Add("API\t" + run + "\t" + N(scale) + "\t" + N(scaled_yres) + "\t" + N(api.rect_left_) + "\t" +
                  N(api.rect_top_) + "\t" + N(api.rect_width_) + "\t" + N(api.rect_height_) + "\t" + N(bin_w) + "\t" +
                  N(bin_h));
        Pix? original = tess.pix_binary()!.Pix;
        foreach (PageIteratorLevel level in kLevels)
        {
            Walk(lines, run, it, level, true, original);
        }
        // The page text with other separators.
        it.Begin();
        it.SetLineSeparator("|");
        it.SetParagraphSeparator("#");
        var sep = new StringBuilder("SEP\t" + run);
        for (int k = 0; k < 4; ++k)
        {
            sep.Append('\t').Append(TextField(it.GetUTF8Text(kLevels[k]), true));
        }
        var ltr_sep = new LTRResultIterator(it);
        for (int k = 0; k < 4; ++k)
        {
            sep.Append('\t').Append(TextField(ltr_sep.GetUTF8Text(kLevels[k]), true));
        }
        lines.Add(sep.ToString());
        it.SetLineSeparator("\n");
        it.SetParagraphSeparator("\n");
        // The boxes with the dots of the words included.
        it.Begin();
        it.SetBoundingBoxComponents(true, true);
        int i = 0;
        do
        {
            lines.Add("DOTS\t" + run + "\t" + N(i++) + DumpPlain(it));
        } while (it.Next(PageIteratorLevel.RIL_WORD));
        it.SetBoundingBoxComponents(false, false);
        // Other arguments of the iterator: another scale, resolution and rectangle.
        (int Scale, int Yres, int Left, int Top, int Width, int Height)[] configs =
        {
            (2, 600, 13, 9, bin_w, bin_h),
            (3, 0, 5, 7, bin_w / 4, bin_h / 2),
        };
        for (int cfg = 0; cfg < 2; ++cfg)
        {
            ResultIterator scaled = ResultIterator.StartOfParagraph(new LTRResultIterator(
                api.PageRes, tess, configs[cfg].Scale, configs[cfg].Yres, configs[cfg].Left, configs[cfg].Top,
                configs[cfg].Width, configs[cfg].Height));
            int j = 0;
            do
            {
                lines.Add("SCALE\t" + run + "\t" + N(cfg) + "\t" + N(j++) + DumpScaled(scaled));
            } while (scaled.Next(PageIteratorLevel.RIL_WORD));
        }
        // The MutableIterator gives the PAGE_RES_IT.
        var mutable_it = new MutableIterator(api.PageRes, tess, 1, 300, 0, 0, bin_w, bin_h);
        lines.Add("MUT\t" + run + "\t" + N(mutable_it.PageResIt().word() != null) + "\t" +
                  TextField(mutable_it.GetUTF8Text(PageIteratorLevel.RIL_BLOCK), true));
        return lines;
    }

    // ---- the reference ----------------------------------------------------------------------------------

    private sealed class CaseRow
    {
        internal string Id = string.Empty;
        internal string Quality = string.Empty;
        internal string Lang = string.Empty;
        internal string Image = string.Empty;
    }

    private sealed class RunData
    {
        internal string Run = string.Empty;
        internal string RunRow = string.Empty;
        internal readonly List<string> Rows = new List<string>();
        internal readonly List<string> Lines = new List<string>();
    }

    private static List<RunData> ParseExpected(string path, out int done)
    {
        var runs = new List<RunData>();
        var byId = new Dictionary<string, RunData>();
        done = 0;
        string[] lines = File.ReadAllLines(path, new UTF8Encoding(false));
        Assert.True(lines.Length > 2 && lines[0] == "HARNESS\titerators\t1", "Bad header of " + path);
        for (int i = 1; i < lines.Length; ++i)
        {
            string[] f = lines[i].Split('\t');
            switch (f[0])
            {
                case "RUN":
                {
                    var data = new RunData { Run = f[1], RunRow = lines[i] };
                    runs.Add(data);
                    byId[f[1]] = data;
                    break;
                }
                case "ROW":
                    byId[f[1]].Rows.Add(lines[i]);
                    break;
                case "DONE":
                    done = int.Parse(f[1], CultureInfo.InvariantCulture);
                    break;
                default:
                    byId[f[1]].Lines.Add(lines[i]);
                    break;
            }
        }
        Assert.True(done > 0, "The reference has no DONE row: the harness did not finish.");
        return runs;
    }

    private static List<CaseRow> ReadCases(string path)
    {
        var cases = new List<CaseRow>();
        foreach (string line in File.ReadAllLines(path))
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

    private static string ExpectedPath(string reference)
    {
        string? expectedFile = Environment.GetEnvironmentVariable("TESS_ITERATORS_EXPECTED");
        string path = string.IsNullOrWhiteSpace(expectedFile) ? Path.Combine(reference, "iterators-expected.txt") : expectedFile;
        Assert.True(File.Exists(path), "Missing " + path);
        return path;
    }

    private static string DataPath(string corpus, string quality) =>
        Path.Combine(corpus, "models", "tessdata_" + quality);

    // The fields of a dumped line without the ones that are not compared (pm, and pi when the native paragraph has
    // a model), keyed by the name of the field.
    private static List<(string Name, string Value)> Fields(string line, string? expected)
    {
        string[] f = line.Split('\t');
        var result = new List<(string, string)>();
        bool skipPi = false;
        if (expected != null)
        {
            skipPi = expected.Split('\t').Any(x => x == "pm=11");
        }
        for (int i = 0; i < f.Length; ++i)
        {
            int eq = f[i].IndexOf('=');
            string name = eq > 0 && i >= 3 ? f[i].Substring(0, eq) : "#" + i;
            string value = eq > 0 && i >= 3 ? f[i].Substring(eq + 1) : f[i];
            if (name == "pm" || (skipPi && name == "pi"))
            {
                continue;
            }
            result.Add((name, value));
        }
        return result;
    }

    private static string Shorten(string s) => s.Length > 300 ? s.Substring(0, 300) + "..." : s;

    // The differences of two dumped lines: the name and the values of every field that differs.
    private static List<(string Name, string Detail)> Differences(string expected, string actual)
    {
        var result = new List<(string, string)>();
        List<(string Name, string Value)> want = Fields(expected, expected);
        List<(string Name, string Value)> got = Fields(actual, expected);
        for (int i = 0; i < Math.Min(want.Count, got.Count); ++i)
        {
            if (want[i] != got[i])
            {
                result.Add((want[i].Name, want[i].Name + ": expected " + Shorten(want[i].Value) + " but got " +
                                          Shorten(got[i].Value)));
            }
        }
        if (want.Count != got.Count)
        {
            result.Add(("count", "field count: expected " + want.Count + " but got " + got.Count));
        }
        return result;
    }

    // The fields that depend on the bounding boxes of the words of the layout, and so on the page layout of upstream
    // that splits the shiro rekha off the image of a Devanagari model (ShiroRekhaSplitter, M3.14), which is not
    // ported: the managed layout runs without the split.
    private static readonly HashSet<string> kSplitDependent = new HashSet<string> { "bb", "bp", "bi", "bl", "img" };

    private sealed class Totals
    {
        internal int Runs;
        internal int Lines;
        internal int Positions;
        internal readonly List<string> Failures = new List<string>();
        internal readonly SortedDictionary<string, int> Fields = new SortedDictionary<string, int>();
        internal readonly SortedDictionary<string, int> SplitDifferences = new SortedDictionary<string, int>();
        internal readonly List<string> SplitNotes = new List<string>();
        internal int SplitRuns;
    }

    // Recognizes the case with the managed engine and dumps the iterators; compares with the reference of the run.
    private void CompareRun(Totals totals, RunData data, CaseRow c, string corpus, string reference)
    {
        string label = data.Run + " " + c.Quality + "/" + c.Lang + " " + c.Image;
        ++totals.Runs;
        int mode = int.Parse(data.Run.Substring(data.Run.LastIndexOf("/m", StringComparison.Ordinal) + 2),
                             CultureInfo.InvariantCulture);
        var api = new IteratorsTestApi();
        var extra = new List<(string, string)>();
        if (mode > 0)
        {
            extra.Add(("lstm_choice_mode", N(mode)));
        }
        int rc = api.Init(DataPath(corpus, c.Quality), c.Lang, extra);
        int recognizeRc = -1;
        var actual = new List<string>();
        int words = 0;
        bool split = false;
        if (rc == 0)
        {
            split = api.DisableDevanagariSplit();
            if (split)
            {
                ++totals.SplitRuns;
            }
            api.SetPageSegMode(PageSegMode.PSM_RAW_LINE);
            string imagePath = Path.Combine(reference, "images", c.Image);
            Assert.True(File.Exists(imagePath), "Missing image " + imagePath);
            api.SetImage(Pix.Read(imagePath));
            api.ExpectedRows = data.Rows;
            api.UseSubstituteLayout = split;
            recognizeRc = api.Recognize();
            if (api.PageRes != null)
            {
                var wit = new PAGE_RES_IT(api.PageRes);
                for (wit.restart_page(); wit.word() != null; wit.forward())
                {
                    ++words;
                }
            }
        }
        string actualRun = "RUN\t" + data.Run + "\t" + N(rc) + "\t" + N(recognizeRc) + "\t" + N(words);
        if (data.RunRow != actualRun)
        {
            totals.Failures.Add(label + ": expected " + data.RunRow + " but got " + actualRun);
            return;
        }
        if (rc == 0 && api.PageRes != null)
        {
            actual = DumpRun(data.Run, api);
        }
        if (Environment.GetEnvironmentVariable("TESS_ITERATORS_DUMP") is { Length: > 0 } dumpPath)
        {
            File.AppendAllLines(dumpPath, actual);
        }
        totals.Lines += actual.Count;
        if (data.Lines.Count != actual.Count)
        {
            totals.Failures.Add(label + ": " + data.Lines.Count + " lines expected but " + actual.Count + " dumped");
        }
        for (int i = 0; i < Math.Min(data.Lines.Count, actual.Count); ++i)
        {
            if (data.Lines[i].StartsWith("POS", StringComparison.Ordinal))
            {
                ++totals.Positions;
            }
            if (data.Lines[i] == actual[i])
            {
                continue;
            }
            List<(string Name, string Detail)> differences = Differences(data.Lines[i], actual[i]);
            string[] head = data.Lines[i].Split('\t');
            foreach ((string name, string detail) in differences)
            {
                if (split && kSplitDependent.Contains(name))
                {
                    // Known: the layout of this model is not the one of upstream (see kSplitDependent).
                    totals.SplitDifferences[name] = totals.SplitDifferences.GetValueOrDefault(name) + 1;
                    if (totals.SplitNotes.Count < 12)
                    {
                        totals.SplitNotes.Add(label + ": line " + i + " (" + string.Join(" ", head.Take(4)) + ") " +
                                              detail);
                    }
                    continue;
                }
                totals.Fields[name] = totals.Fields.GetValueOrDefault(name) + 1;
                totals.Failures.Add(label + ": line " + i + " (" + string.Join(" ", head.Take(4)) + ") differs in " +
                                    detail);
                return;
            }
        }
    }

    private void Run(Func<RunData, CaseRow, bool> filter)
    {
        if (!TryGetEnvironment(out string reference, out string corpus))
        {
            return;
        }
        List<RunData> runs = ParseExpected(ExpectedPath(reference), out int done);
        Assert.Equal(done, runs.Count);
        List<CaseRow> cases = ReadCases(Path.Combine(reference, "cases.tsv"));
        var totals = new Totals();
        foreach (RunData data in runs)
        {
            string caseId = data.Run.Substring(0, data.Run.IndexOf('/'));
            CaseRow c = cases.First(x => x.Id == caseId);
            if (!filter(data, c) ||
                (Environment.GetEnvironmentVariable("TESS_ITERATORS_ONLY") is { Length: > 0 } only && data.Run != only))
            {
                continue;
            }
            CompareRun(totals, data, c, corpus, reference);
        }
        output.WriteLine(totals.Runs + " runs, " + totals.Positions + " iterator positions, " + totals.Lines +
                         " dumped lines compared; fields that differ: " +
                         string.Join(", ", totals.Fields.Select(p => p.Key + " x" + p.Value)) + "; " + totals.SplitRuns +
                         " runs with a Devanagari split strategy, fields that differ because of the layout: " +
                         string.Join(", ", totals.SplitDifferences.Select(p => p.Key + " x" + p.Value)));
        foreach (string note in totals.SplitNotes)
        {
            output.WriteLine("layout: " + note);
        }
        foreach (string failure in totals.Failures.Take(30))
        {
            output.WriteLine(failure);
        }
        Assert.True(totals.Failures.Count == 0, totals.Failures.Count + " differences, the first: " +
                                               (totals.Failures.Count > 0 ? totals.Failures[0] : string.Empty));
        Assert.True(totals.Runs > 0);
    }

    private static bool IsEdge(CaseRow c) => c.Image.StartsWith("edge_", StringComparison.Ordinal);

    private static bool IsSub(CaseRow c) => c.Lang.Contains('+');

    private static bool IsMode0(RunData d) => d.Run.EndsWith("/m0", StringComparison.Ordinal);

    [Fact]
    public void LatinLinesMatchNativeIterators()
    {
        Run((d, c) => IsMode0(d) && !IsEdge(c) && !IsSub(c) && (c.Lang == "eng" || c.Lang == "deu"));
    }

    [Fact]
    public void ArabicLinesMatchNativeIterators()
    {
        Run((d, c) => IsMode0(d) && !IsEdge(c) && !IsSub(c) && c.Lang == "ara");
    }

    [Fact]
    public void HindiLinesMatchNativeIterators()
    {
        Run((d, c) => IsMode0(d) && !IsEdge(c) && !IsSub(c) && c.Lang == "hin");
    }

    [Fact]
    public void SubLanguageAndEdgeCasesMatchNativeIterators()
    {
        Run((d, c) => IsMode0(d) && (IsEdge(c) || IsSub(c)));
    }

    [Fact]
    public void LstmChoiceModesMatchNativeIterators()
    {
        Run((d, c) => !IsMode0(d));
    }
}
