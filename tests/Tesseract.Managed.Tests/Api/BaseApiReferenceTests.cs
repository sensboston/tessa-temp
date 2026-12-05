// The TessBaseApi subset and the text and TSV renderers (M2.12) against the real upstream 5.5.5 TessBaseAPI and
// renderers (tests/native/baseapi/harness.cpp, written to baseapi-expected.txt by
// tools/reference/340-baseapi-reference.sh, dotproduct=generic).
//
// The cases are the line images of the tessclass reference (fast and best models of eng, deu, ara and hin, the
// sub-language cases and the edge-case images). For every case the harness runs the variant main, and for the first two
// cases of every (quality, language) also the variants that its header lists (lazy, lazy2, rect, rect_out, raw, dpi, wl,
// psm7, clear, reinit, end) on one TessBaseAPI and dumps what the API
// returns: the text (GetUTF8Text), the TSV text (GetTSVText, two page numbers), MeanTextConf, AllWordConfidences,
// GetPageSegMode, the scale factor and a hash of GetThresholdedImage, whether the iterators exist, the output of the
// real text and TSV renderers (chained, two images), the variables (GetIntVariable and the others, SetVariable,
// GetVariableAsString), IsValidWord, and the recognition result of the run. The managed run does the same steps in the
// same order and every dumped line is compared as text: the texts byte for byte.
//
// Two tests drive the managed API:
//  - the stand-in test uses the documented stand-in layout for PSM 13 (as IteratorsTestApi and
//    TessClassReferenceTests do): while BaselineDetect (M3.10) and make_single_word (M3.13) are not ported, the real
//    SegmentPage throws NotImplementedException and the same blocks are made from the stages that exist and the numbers
//    that the native reference gives the row (LineLayoutStandIn, the test only: the library has no stand-in). The
//    variant psm7 is not run (the stand-in is the layout of PSM 13), and the rows are not dumped (they are the input
//    of the stand-in).
//  - the real test runs the same steps with the real SegmentPage for all variants, psm7 included, and also compares
//    the rows. It is skipped with a message while SegmentPage throws NotImplementedException (RealPageLayoutFact) and
//    starts by itself when those stages land.
//
// The Devanagari split strategies are set to NO_SPLIT on both sides (the splitter is M3.14).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Leptonica;
using Tesseract.CCMain;
using Tesseract.CCStruct;
using Tesseract.Tests.CCMain;
using Xunit.Abstractions;
using BLOCK_RES_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK_RES>.Iterator;
using ROW_RES_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ROW_RES>.Iterator;

namespace Tesseract.Tests.Api;

public sealed class BaseApiReferenceTests
{
    private readonly ITestOutputHelper output;

    public BaseApiReferenceTests(ITestOutputHelper output) => this.output = output;

    private sealed class CaseRow
    {
        internal string Id = string.Empty;
        internal string Quality = string.Empty;
        internal string Lang = string.Empty;
        internal string Image = string.Empty;
    }

    private sealed class Expected
    {
        internal readonly List<string> Header = new List<string>();
        internal readonly Dictionary<string, List<string>> ByCase = new Dictionary<string, List<string>>();
        internal int Done;
    }

    // ---- the dumps, mirrored from the harness ------------------------------------------------------------------

    private static string N(long v) => v.ToString(CultureInfo.InvariantCulture);

    private static string Bits(float value) =>
        BitConverter.SingleToInt32Bits(value).ToString("x8", CultureInfo.InvariantCulture);

    private static string Bits64(double value) =>
        BitConverter.DoubleToInt64Bits(value).ToString("x16", CultureInfo.InvariantCulture);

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

    private static string TextField(byte[]? text) => text == null ? "null" : Hex(text);

    private static string PixText(Pix? pix)
    {
        if (pix == null)
        {
            return "null";
        }
        ulong hash = 14695981039346656037UL;
        for (int y = 0; y < pix.Height; ++y)
        {
            for (int x = 0; x < pix.Width; ++x)
            {
                pix.GetPixel(x, y, out uint v);
                for (int i = 0; i < 4; ++i)
                {
                    hash ^= (byte)(v >> (8 * i));
                    hash *= 1099511628211UL;
                }
            }
        }
        return N(pix.Width) + "x" + N(pix.Height) + "x" + N(pix.Depth) + ":" + hash.ToString("x16", CultureInfo.InvariantCulture);
    }

    private static string Spline(ROW row)
    {
        QSPLINE bl = row.baseline;
        if (bl.segments == 0)
        {
            return "0/-/-";
        }
        var s = new StringBuilder(N(bl.segments) + "/");
        for (int i = 0; i <= bl.segments; ++i)
        {
            s.Append(i != 0 ? "," : string.Empty).Append(N(bl.xcoords![i]));
        }
        s.Append('/');
        for (int i = 0; i < bl.segments; ++i)
        {
            s.Append(i != 0 ? "," : string.Empty)
             .Append(Bits64(bl.quadratics![i].a)).Append(':').Append(Bits(bl.quadratics[i].b)).Append(':')
             .Append(Bits(bl.quadratics[i].c));
        }
        return s.ToString();
    }

    // The rows of the page and the recognition result of the run (DumpRun of the harness).
    private static void DumpRun(List<string> lines, string run, TessBaseApi api, int initRc, int recRc, bool withRows)
    {
        int words = 0;
        if (api.PageRes != null)
        {
            var wit = new PAGE_RES_IT(api.PageRes);
            for (wit.restart_page(); wit.word() != null; wit.forward())
            {
                ++words;
            }
        }
        lines.Add("RUN\t" + run + "\t" + N(initRc) + "\t" + N(recRc) + "\t" + N(words));
        if (withRows)
        {
            DumpRows(lines, run, api);
        }
    }

    // The rows of the page.
    private static void DumpRows(List<string> lines, string run, TessBaseApi api)
    {
        if (api.PageRes != null)
        {
            var blockIt = new BLOCK_RES_IT(api.PageRes.block_res_list);
            int rowIndex = 0;
            for (blockIt.MarkCyclePt(); !blockIt.CycledList(); blockIt.Forward())
            {
                var rowIt = new ROW_RES_IT(blockIt.Data().row_res_list);
                for (rowIt.MarkCyclePt(); !rowIt.CycledList(); rowIt.Forward())
                {
                    ROW row = rowIt.Data().row!;
                    lines.Add("ROW\t" + run + "\t" + N(rowIndex++) + "\t" + Bits(row.x_height()) + "," +
                              Bits(row.ascenders()) + "," + Bits(row.descenders()) + "," + Bits(row.body_size()) + "," +
                              N(row.kern()) + "," + N(row.space()) + "," + N(row.lmargin()) + "," + N(row.rmargin()) + "," +
                              N(row.word_list().Length()) + "\t" + Spline(row));
                }
            }
        }
    }

    // What the getters return (Dump of the harness), in the same order of calls.
    private static void Dump(List<string> lines, string run, TessBaseApi api, bool tsvFirst, bool meanFirst,
                             bool thresholded = true)
    {
        string tsv0 = string.Empty;
        int mean = 0;
        if (tsvFirst)
        {
            tsv0 = TextField(api.GetTSVTextBytes(0));
        }
        if (meanFirst)
        {
            mean = api.MeanTextConf();
        }
        string utf8 = TextField(api.GetUTF8TextBytes());
        if (!tsvFirst)
        {
            tsv0 = TextField(api.GetTSVTextBytes(0));
        }
        string tsv2 = TextField(api.GetTSVTextBytes(2));
        if (!meanFirst)
        {
            mean = api.MeanTextConf();
        }
        int[]? conf = api.AllWordConfidences();
        string confs = conf == null ? "null" : (conf.Length == 0 ? "-" : string.Join(",", conf.Select(v => N(v))));
        lines.Add("GET\t" + run + "\tutf8\t" + utf8);
        lines.Add("GET\t" + run + "\ttsv0\t" + tsv0);
        lines.Add("GET\t" + run + "\ttsv2\t" + tsv2);
        lines.Add("GET\t" + run + "\tmean\t" + N(mean));
        lines.Add("GET\t" + run + "\tconfs\t" + confs);
        lines.Add("GET\t" + run + "\tpsm\t" + N((int)api.GetPageSegMode()));
        lines.Add("GET\t" + run + "\tscale\t" + N(api.GetThresholdedImageScaleFactor()));
        if (thresholded)
        {
            lines.Add("GET\t" + run + "\tthr\t" + PixText(api.GetThresholdedImage()));
        }
        lines.Add("GET\t" + run + "\titer\t" + (api.GetIterator() != null ? "1" : "0"));
        lines.Add("GET\t" + run + "\tmiter\t" + (api.GetMutableIterator() != null ? "1" : "0"));
    }

    private static string ReadHex(string path) => File.Exists(path) ? Hex(File.ReadAllBytes(path)) : "-";

    // The real renderers: a text and a TSV renderer chained, two images. Once with files and once in memory (the
    // output must be the same).
    private static void DumpRenderers(List<string> lines, string run, TessBaseApi api, List<string> problems)
    {
        string baseDir = Path.Combine(Path.GetTempPath(), "tess-baseapi-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(baseDir);
        try
        {
            string baseTxt = Path.Combine(baseDir, "render1");
            string baseTsv = Path.Combine(baseDir, "render2");
            bool ok = true;
            int imagenum;
            using (var text = new TessTextRenderer(baseTxt))
            {
                text.Insert(new TessTsvRenderer(baseTsv));
                ok = text.BeginDocument("title") && ok;
                ok = text.AddImage(api) && ok;
                ok = text.AddImage(api) && ok;
                imagenum = text.ImageNum;
                ok = text.EndDocument() && ok;
                ok = text.Happy && ok;
            }
            string txtHex = ReadHex(baseTxt + ".txt");
            string tsvHex = ReadHex(baseTsv + ".tsv");
            lines.Add("REND\t" + run + "\t" + (ok ? "1" : "0") + "\t" + N(imagenum) + "\t" + txtHex + "\t" + tsvHex);

            // The same in memory.
            using var memText = new TessTextRenderer();
            var memTsv = new TessTsvRenderer();
            memText.Insert(memTsv);
            memText.BeginDocument("title");
            memText.AddImage(api);
            memText.AddImage(api);
            memText.EndDocument();
            if (Hex(memText.GetOutputBytes()!) != txtHex || Hex(memTsv.GetOutputBytes()!) != tsvHex)
            {
                problems.Add(run + ": the renderers in memory give another output than the renderers with files");
            }
        }
        finally
        {
            Directory.Delete(baseDir, true);
        }
    }

    // The 8 bit grey bytes of a Pix, one row after the other.
    private static byte[] GreyBytes(Pix pix, out int w, out int h)
    {
        Pix grey = pix.ConvertTo8(false);
        w = grey.Width;
        h = grey.Height;
        var bytes = new byte[w * h];
        for (int y = 0; y < h; ++y)
        {
            for (int x = 0; x < w; ++x)
            {
                grey.GetPixel(x, y, out uint v);
                bytes[y * w + x] = (byte)v;
            }
        }
        return bytes;
    }

    private static void VarRows(List<string> lines, string id, TessBaseApi api)
    {
        string[] names =
        {
            "tessedit_pageseg_mode", "user_defined_dpi", "thresholding_method", "lstm_choice_mode",
            "paragraph_text_based", "invert_threshold", "page_separator", "no_such_parameter",
        };
        foreach (string name in names)
        {
            int iv = -7;
            bool bv = false;
            double dv = -7.0;
            bool fi = api.GetIntVariable(name, out int ti);
            if (fi)
            {
                iv = ti;
            }
            bool fb = api.GetBoolVariable(name, out bool tb);
            if (fb)
            {
                bv = tb;
            }
            bool fd = api.GetDoubleVariable(name, out double td);
            if (fd)
            {
                dv = td;
            }
            string? sv = api.GetStringVariable(name);
            bool fs = api.GetVariableAsString(name, out string asString);
            lines.Add("VAR\t" + id + "\t" + name + "\t" + (fi ? "1" : "0") + "," + N(iv) + "\t" + (fb ? "1" : "0") + "," +
                      (bv ? "1" : "0") + "\t" + (fd ? "1" : "0") + "," + Bits64(dv) + "\t" +
                      (sv != null ? HexString(sv) : "null") + "\t" + (fs ? "1" : "0") + "," + HexString(asString));
        }
    }

    private static string B(bool value) => value ? "1" : "0";

    // ---- the run of one case ---------------------------------------------------------------------------------

    // The steps of the harness for one case on the managed API. standIn selects the stand-in layout (see the header).
    private static List<string> RunCase(CaseRow c, string corpus, string reference, Dictionary<string, List<string>> rowsByRun,
                                        bool standIn, bool extended, List<string> problems)
    {
        var lines = new List<string>();
        string datapath = Path.Combine(corpus, "models", "tessdata_" + c.Quality);
        var variables = new List<KeyValuePair<string, string>>
        {
            new KeyValuePair<string, string>("dotproduct", "generic"),
            new KeyValuePair<string, string>("ocr_devanagari_split_strategy", "0"),
            new KeyValuePair<string, string>("pageseg_devanagari_split_strategy", "0"),
        };
        using var api = new TessBaseApi();
        List<string> currentRows = new List<string>();
        if (standIn)
        {
            api.SegmentPageHook = a =>
            {
                try
                {
                    return a.Tess!.SegmentPage(string.Empty, a.BlockList!, null, null);
                }
                catch (NotImplementedException e) when (e.Message.Contains("M3.10") || e.Message.Contains("M3.13"))
                {
                    a.BlockList!.Clear();
                    return LineLayoutStandIn.Substitute(a.Tess!, a.BlockList!, currentRows);
                }
            };
        }
        void Rows(string run) => currentRows = rowsByRun.TryGetValue(run, out List<string>? r) ? r : new List<string>();

        int initRc = api.Init(datapath, c.Lang, OcrEngineMode.OEM_LSTM_ONLY, null, variables);
        if (initRc != 0)
        {
            lines.Add("RUN\t" + c.Id + "/main\t" + N(initRc) + "\t-1\t0");
            return lines;
        }
        string imagePath = Path.Combine(reference, "images", c.Image);
        Assert.True(File.Exists(imagePath), "Missing image " + imagePath);
        Pix pix = Pix.Read(imagePath);
        int w = pix.Width;
        int h = pix.Height;
        bool rows = !standIn;
        lines.Add("PSM0\t" + c.Id + "\t" + N((int)api.GetPageSegMode()));
        VarRows(lines, c.Id, api);
        lines.Add("SETVAR\t" + c.Id + "\tno_such_parameter\t" + B(api.SetVariable("no_such_parameter", "1")));
        lines.Add("SETVAR\t" + c.Id + "\tuser_defined_dpi_text\t" + B(api.SetVariable("user_defined_dpi", "abc")));
        lines.Add("SETVAR\t" + c.Id + "\tpage_separator\t" + B(api.SetVariable("page_separator", "\u000c")));
        foreach (string word in new[] { "the", "and", "xqzv", "Haus", "und", "a", "1234", "م" })
        {
            lines.Add("WORD\t" + c.Id + "\t" + HexString(word) + "\t" + N(api.IsValidWord(word)));
        }

        {
            string run = c.Id + "/main";
            Rows(run);
            api.SetPageSegMode(PageSegMode.PSM_RAW_LINE);
            api.SetImage(pix);
            int rc = api.Recognize();
            DumpRun(lines, run, api, initRc, rc, rows);
            Dump(lines, run, api, false, false);
            DumpRenderers(lines, run, api, problems);
        }
        if (!extended)
        {
            return lines;
        }
        {
            string run = c.Id + "/lazy";
            Rows(run);
            api.SetImage(pix);
            Dump(lines, run, api, true, false);
            DumpRun(lines, run, api, initRc, 0, rows);
        }
        {
            string run = c.Id + "/lazy2";
            Rows(run);
            api.SetImage(pix);
            Dump(lines, run, api, false, true);
            DumpRun(lines, run, api, initRc, 0, rows);
        }
        {
            string run = c.Id + "/rect";
            Rows(run);
            api.SetImage(pix);
            api.SetRectangle(w / 4, 0, w / 2, h);
            int rc = api.Recognize();
            DumpRun(lines, run, api, initRc, rc, rows);
            Dump(lines, run, api, false, false);
        }
        {
            string run = c.Id + "/rect_out";
            Rows(run);
            api.SetImage(pix);
            api.SetRectangle(w + 5, 0, 10, 10);
            int rc = api.Recognize();
            DumpRun(lines, run, api, initRc, rc, rows);
            Dump(lines, run, api, false, false);
        }
        {
            string run = c.Id + "/raw";
            Rows(run);
            byte[] bytes = GreyBytes(pix, out int rw, out int rh);
            api.SetImage(bytes, rw, rh, 1, rw);
            int rc = api.Recognize();
            DumpRun(lines, run, api, initRc, rc, rows);
            Dump(lines, run, api, false, false);
        }
        {
            string run = c.Id + "/dpi";
            Rows(run);
            api.SetImage(pix);
            api.SetSourceResolution(150);
            int rc = api.Recognize();
            DumpRun(lines, run, api, initRc, rc, rows);
            Dump(lines, run, api, false, false);
        }
        {
            string run = c.Id + "/wl";
            Rows(run);
            api.SetImage(pix);
            lines.Add("SETVAR\t" + c.Id + "\ttessedit_char_whitelist\t" +
                      B(api.SetVariable("tessedit_char_whitelist", "0123456789")));
            int rc = api.Recognize();
            DumpRun(lines, run, api, initRc, rc, rows);
            Dump(lines, run, api, false, false);
            api.SetVariable("tessedit_char_whitelist", string.Empty);
        }
        if (!standIn)
        {
            string run = c.Id + "/psm7";
            Rows(run);
            api.SetPageSegMode(PageSegMode.PSM_SINGLE_LINE);
            api.SetImage(pix);
            int rc = api.Recognize();
            DumpRun(lines, run, api, initRc, rc, rows);
            Dump(lines, run, api, false, false);
            api.SetPageSegMode(PageSegMode.PSM_RAW_LINE);
        }
        else
        {
            // The variant is not run with the stand-in; the page segmentation mode is the one the harness restores.
            api.SetPageSegMode(PageSegMode.PSM_RAW_LINE);
        }
        {
            string run = c.Id + "/clear";
            Rows(run);
            api.SetImage(pix);
            int rc = api.Recognize();
            if (rows)
            {
                DumpRows(lines, run, api); // The page is gone after Clear(): the rows are the input of the stand-in.
            }
            api.Clear();
            DumpRun(lines, run, api, initRc, rc, rows);
            Dump(lines, run, api, false, false, false);
        }
        {
            string run = c.Id + "/reinit";
            Rows(run);
            int rc2 = api.Init(datapath, c.Lang, OcrEngineMode.OEM_LSTM_ONLY, null, variables);
            lines.Add("SETVAR\t" + c.Id + "\treinit\t" + N(rc2));
            api.SetImage(pix);
            int rc = api.Recognize();
            DumpRun(lines, run, api, initRc, rc, rows);
            Dump(lines, run, api, false, false);
        }
        {
            string run = c.Id + "/end";
            Rows(run);
            api.End();
            lines.Add("GET\t" + run + "\tutf8_after_end\t" + TextField(api.GetUTF8TextBytes()));
            lines.Add("GET\t" + run + "\tmean_after_end\t" + N(api.MeanTextConf()));
            int rc2 = api.Init(datapath, c.Lang, OcrEngineMode.OEM_LSTM_ONLY, null, variables);
            api.SetPageSegMode(PageSegMode.PSM_RAW_LINE);
            api.SetImage(pix);
            int rc = api.Recognize();
            DumpRun(lines, run, api, rc2, rc, rows);
            Dump(lines, run, api, false, false);
        }
        return lines;
    }

    // ---- the reference ---------------------------------------------------------------------------------------

    private static Expected ParseExpected(string path)
    {
        var expected = new Expected();
        foreach (string line in File.ReadAllLines(path))
        {
            string[] f = line.Split('\t');
            switch (f[0])
            {
                case "HARNESS":
                case "VERSION":
                case "FRESH":
                    expected.Header.Add(line);
                    break;
                case "DONE":
                    expected.Done = int.Parse(f[1], CultureInfo.InvariantCulture);
                    break;
                default:
                {
                    // RUN, ROW, GET and REND name a run (<case>/<variant>); the other rows name the case.
                    string key = f[0] is "RUN" or "ROW" or "GET" or "REND" ? f[1].Substring(0, f[1].LastIndexOf('/')) : f[1];
                    if (!expected.ByCase.TryGetValue(key, out List<string>? list))
                    {
                        list = new List<string>();
                        expected.ByCase[key] = list;
                    }
                    list.Add(line);
                    break;
                }
            }
        }
        Assert.True(expected.Done > 0, "The reference has no DONE row: the harness did not finish.");
        return expected;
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

    private bool TryGetEnvironment(out string reference, out string expectedPath, out string corpus)
    {
        reference = Environment.GetEnvironmentVariable("TESS_BASEAPI_REFERENCE") ?? string.Empty;
        string expectedFile = Environment.GetEnvironmentVariable("TESS_BASEAPI_EXPECTED") ?? string.Empty;
        corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR") ?? string.Empty;
        expectedPath = string.IsNullOrWhiteSpace(expectedFile) && !string.IsNullOrWhiteSpace(reference)
                           ? Path.Combine(reference, "baseapi-expected.txt")
                           : expectedFile;
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(corpus) ||
            string.IsNullOrWhiteSpace(expectedPath))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                         "TESS_BASEAPI_REFERENCE, TESS_BASEAPI_EXPECTED and TESS_CORPUS_DIR are required in CI.");
            output.WriteLine("The baseapi reference or the corpus is not available; the check is skipped locally.");
            return false;
        }
        Assert.True(File.Exists(expectedPath), "Missing " + expectedPath);
        return true;
    }

    private static string Shorten(string s) => s.Length > 400 ? s.Substring(0, 400) + "..." : s;

    private void Run(bool standIn, Func<CaseRow, bool> filter)
    {
        if (!TryGetEnvironment(out string reference, out string expectedPath, out string corpus))
        {
            return;
        }
        Expected expected = ParseExpected(expectedPath);
        List<CaseRow> cases = ReadCases(Path.Combine(reference, "cases.tsv"));
        // The variants after main run for the first two cases of every (quality, language), as in the harness.
        var extendedCases = new HashSet<string>();
        var seenPerModel = new Dictionary<string, int>();
        foreach (CaseRow c in cases)
        {
            string key = c.Quality + "|" + c.Lang;
            seenPerModel.TryGetValue(key, out int seen);
            seenPerModel[key] = seen + 1;
            if (seen < 2)
            {
                extendedCases.Add(c.Id);
            }
        }
        var failures = new List<string>();
        int compared = 0;
        int runs = 0;
        foreach (CaseRow c in cases.Where(filter))
        {
            Assert.True(expected.ByCase.TryGetValue(c.Id, out List<string>? expectedLines), "The reference has no case " + c.Id);
            // The rows of every run, as input of the stand-in.
            var rowsByRun = new Dictionary<string, List<string>>();
            foreach (string line in expectedLines!)
            {
                string[] f = line.Split('\t');
                if (f[0] == "ROW")
                {
                    if (!rowsByRun.TryGetValue(f[1], out List<string>? list))
                    {
                        list = new List<string>();
                        rowsByRun[f[1]] = list;
                    }
                    list.Add(line);
                }
            }
            var problems = new List<string>();
            List<string> actual;
            try
            {
                actual = RunCase(c, corpus, reference, rowsByRun, standIn, extendedCases.Contains(c.Id), problems);
            }
            catch (Exception e) when (e is not Xunit.Sdk.XunitException)
            {
                throw new InvalidOperationException("Case " + c.Id + " (" + c.Quality + "/" + c.Lang + " " + c.Image + "): " + e, e);
            }
            failures.AddRange(problems);
            List<string> want = expectedLines.Where(l =>
            {
                string[] f = l.Split('\t');
                if (standIn && (f[0] == "ROW" || ((f[0] == "RUN" || f[0] == "GET" || f[0] == "REND") && f[1].EndsWith("/psm7", StringComparison.Ordinal))))
                {
                    return false;
                }
                return true;
            }).ToList();
            ++runs;
            int count = Math.Min(want.Count, actual.Count);
            for (int i = 0; i < count; ++i)
            {
                ++compared;
                if (want[i] != actual[i])
                {
                    failures.Add(c.Id + " (" + c.Quality + "/" + c.Lang + " " + c.Image + ") line " + i + ":\n  expected " +
                                 Shorten(want[i]) + "\n  but got " + Shorten(actual[i]));
                }
            }
            if (want.Count != actual.Count)
            {
                failures.Add(c.Id + ": " + want.Count + " lines expected but " + actual.Count + " made");
            }
        }
        output.WriteLine(runs + " cases, " + compared + " lines compared, " + failures.Count + " differences");
        foreach (string failure in failures.Take(30))
        {
            output.WriteLine(failure);
        }
        Assert.True(failures.Count == 0, failures.Count + " differences, the first: " + (failures.Count > 0 ? failures[0] : string.Empty));
        Assert.True(runs > 0);
    }

    private static bool IsEdge(CaseRow c) => c.Image.StartsWith("edge_", StringComparison.Ordinal);

    private static bool IsSub(CaseRow c) => c.Lang.Contains('+');

    private static bool Latin(CaseRow c) => !IsEdge(c) && !IsSub(c) && (c.Lang == "eng" || c.Lang == "deu");

    private static bool Arabic(CaseRow c) => !IsEdge(c) && !IsSub(c) && c.Lang == "ara";

    private static bool Hindi(CaseRow c) => !IsEdge(c) && !IsSub(c) && c.Lang == "hin";

    private static bool SubOrEdge(CaseRow c) => IsEdge(c) || IsSub(c);

    // ---- the tests -------------------------------------------------------------------------------------------

    [Fact]
    public void FreshApiMatchesNative()
    {
        if (!TryGetEnvironment(out _, out string expectedPath, out _))
        {
            return;
        }
        Expected expected = ParseExpected(expectedPath);
        var actual = new List<string> { "HARNESS\tbaseapi\t1", "VERSION\t" + TessBaseApi.Version() };
        using (var fresh = new TessBaseApi())
        {
            actual.Add("FRESH\tpsm\t" + N((int)fresh.GetPageSegMode()));
            actual.Add("FRESH\titer\t" + (fresh.GetIterator() != null ? "1" : "0"));
            actual.Add("FRESH\tutf8\t" + TextField(fresh.GetUTF8TextBytes()));
            actual.Add("FRESH\tmean\t" + N(fresh.MeanTextConf()));
            actual.Add("FRESH\tconfs\t" + (fresh.AllWordConfidences() != null ? "1" : "0"));
            actual.Add("FRESH\tsetvar\t" + B(fresh.SetVariable("tessedit_char_whitelist", "abc")));
            actual.Add("FRESH\tinit\t" + N(fresh.Init("/nonexistent-tessdata-directory", "eng", OcrEngineMode.OEM_LSTM_ONLY)));
            fresh.End();
        }
        Assert.Equal(expected.Header, actual);
    }

    [Fact]
    public void LatinLinesMatchNativeWithTheStandInLayout() => Run(true, Latin);

    [Fact]
    public void ArabicLinesMatchNativeWithTheStandInLayout() => Run(true, Arabic);

    [Fact]
    public void HindiLinesMatchNativeWithTheStandInLayout() => Run(true, Hindi);

    [Fact]
    public void SubLanguageAndEdgeCasesMatchNativeWithTheStandInLayout() => Run(true, SubOrEdge);

    [RealPageLayoutFact]
    public void LatinLinesMatchNativeWithTheRealLayout() => Run(false, Latin);

    [RealPageLayoutFact]
    public void ArabicLinesMatchNativeWithTheRealLayout() => Run(false, Arabic);

    [RealPageLayoutFact]
    public void HindiLinesMatchNativeWithTheRealLayout() => Run(false, Hindi);

    [RealPageLayoutFact]
    public void SubLanguageAndEdgeCasesMatchNativeWithTheRealLayout() => Run(false, SubOrEdge);
}
