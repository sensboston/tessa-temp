// The hOCR, ALTO, PAGE, WordStr and LSTM box renderers against the real upstream 5.5.5 TessBaseAPI and renderers
// (tests/native/renderers/harness.cpp, published by tools/reference/350-renderers-reference.sh).
//
// The cases are the PSM 13 line images from the tessclass reference: fast and best models of eng, deu, ara and hin,
// including the sub-language cases. Native row fields are the input of LineLayoutStandIn while real page layout is not
// ported. Each test compares the public API output for page numbers 0 and 2, plus a five-renderer chain that writes three
// images to files and memory. The PAGE renderer's Created and LastChange values are normalized because they use the
// current UTC second; all remaining output bytes are compared exactly.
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

public sealed class RenderersReferenceTests
{
    private readonly ITestOutputHelper output;

    public RenderersReferenceTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public void HOcrEscapeMatchesNativeCStringEscaping()
    {
        Assert.Equal("a&lt;&gt;&amp;&quot;&#39;z", global::Tesseract.ApiRendererText.Escape("a<>&\"'z"));
        Assert.Equal("before", global::Tesseract.ApiRendererText.Escape("before\0after"));
    }

    private sealed class CaseRow
    {
        internal string Id = string.Empty;
        internal string Quality = string.Empty;
        internal string Language = string.Empty;
        internal string Image = string.Empty;
    }

    private sealed class Expected
    {
        internal readonly List<string> Header = new List<string>();
        internal readonly Dictionary<string, List<string>> ByCase = new Dictionary<string, List<string>>();
        internal int Done;
    }

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string B(bool value) => value ? "1" : "0";

    private static string Hex(byte[]? bytes)
    {
        if (bytes == null)
        {
            return "null";
        }
        if (bytes.Length == 0)
        {
            return "-";
        }
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static string? DecodeText(string field)
    {
        if (field == "null")
        {
            return null;
        }
        if (field == "-")
        {
            return string.Empty;
        }
        return Encoding.UTF8.GetString(Convert.FromHexString(field));
    }

    private static byte[] NormalizePage(byte[] bytes)
    {
        string xml = Encoding.UTF8.GetString(bytes);
        xml = NormalizeElement(xml, "Created");
        xml = NormalizeElement(xml, "LastChange");
        return Encoding.UTF8.GetBytes(xml);
    }

    private static string NormalizeElement(string xml, string tag)
    {
        string start = "<" + tag + ">";
        string end = "</" + tag + ">";
        int startAt = xml.IndexOf(start, StringComparison.Ordinal);
        if (startAt < 0)
        {
            return xml;
        }
        startAt += start.Length;
        int endAt = xml.IndexOf(end, startAt, StringComparison.Ordinal);
        if (endAt >= 0)
        {
            // Native and managed outputs use the same placeholder in the reference comparison.
            xml = xml.Remove(startAt, endAt - startAt).Insert(startAt, "__TIMESTAMP__");
        }
        return xml;
    }

    private static Expected ParseExpected(string path)
    {
        var result = new Expected();
        foreach (string line in File.ReadAllLines(path))
        {
            string[] fields = line.Split('\t');
            switch (fields[0])
            {
                case "HARNESS":
                case "VERSION":
                    result.Header.Add(line);
                    break;
                case "DONE":
                    result.Done = int.Parse(fields[1], CultureInfo.InvariantCulture);
                    break;
                default:
                {
                    string key = fields[0] is "RUN" or "ROW" or "API" or "FILE" or "FILEHOCR"
                                     ? fields[1].Substring(0, fields[1].LastIndexOf('/'))
                                     : fields[1];
                    if (!result.ByCase.TryGetValue(key, out List<string>? list))
                    {
                        list = new List<string>();
                        result.ByCase[key] = list;
                    }
                    list.Add(line);
                    break;
                }
            }
        }
        Assert.True(result.Done > 0, "The renderer reference has no DONE row.");
        return result;
    }

    private static List<CaseRow> ReadCases(string path)
    {
        var cases = new List<CaseRow>();
        foreach (string line in File.ReadAllLines(path))
        {
            string[] fields = line.Split('\t');
            if (fields.Length < 4 || fields[0] == "id")
            {
                continue;
            }
            cases.Add(new CaseRow
            {
                Id = fields[0],
                Quality = fields[1],
                Language = fields[2],
                Image = fields[3],
            });
        }
        return cases;
    }

    private bool TryGetEnvironment(out string reference, out string expectedPath, out string corpus)
    {
        reference = Environment.GetEnvironmentVariable("TESS_RENDERERS_REFERENCE") ?? string.Empty;
        string expected = Environment.GetEnvironmentVariable("TESS_RENDERERS_EXPECTED") ?? string.Empty;
        corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR") ?? string.Empty;
        expectedPath = string.IsNullOrWhiteSpace(expected) && !string.IsNullOrWhiteSpace(reference)
                           ? Path.Combine(reference, "renderers-expected.txt")
                           : expected;
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(expectedPath) ||
            string.IsNullOrWhiteSpace(corpus))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                         "TESS_RENDERERS_REFERENCE, TESS_RENDERERS_EXPECTED and TESS_CORPUS_DIR are required in CI.");
            output.WriteLine("The renderer reference or corpus is not available; the check is skipped locally.");
            return false;
        }
        Assert.True(File.Exists(expectedPath), "Missing " + expectedPath);
        return true;
    }

    private static void DumpRows(List<string> lines, string run, TessBaseApi api)
    {
        if (api.PageRes == null)
        {
            return;
        }
        var blockIterator = new BLOCK_RES_IT(api.PageRes.block_res_list);
        int rowIndex = 0;
        for (blockIterator.MarkCyclePt(); !blockIterator.CycledList(); blockIterator.Forward())
        {
            var rowIterator = new ROW_RES_IT(blockIterator.Data().row_res_list);
            for (rowIterator.MarkCyclePt(); !rowIterator.CycledList(); rowIterator.Forward())
            {
                ROW row = rowIterator.Data().row!;
                lines.Add("ROW\t" + run + "\t" + N(rowIndex++) + "\t" + Bits(row.x_height()) + "," +
                          Bits(row.ascenders()) + "," + Bits(row.descenders()) + "," + Bits(row.body_size()) + "," +
                          N(row.kern()) + "," + N(row.space()) + "," + N(row.lmargin()) + "," + N(row.rmargin()) + "," +
                          N(row.word_list().Length()) + "\t" + Spline(row));
            }
        }
    }

    private static string Bits(float value) =>
        BitConverter.SingleToInt32Bits(value).ToString("x8", CultureInfo.InvariantCulture);

    private static string Bits64(double value) =>
        BitConverter.DoubleToInt64Bits(value).ToString("x16", CultureInfo.InvariantCulture);

    private static string Spline(ROW row)
    {
        QSPLINE baseline = row.baseline;
        if (baseline.segments == 0)
        {
            return "0/-/-";
        }
        var result = new StringBuilder(N(baseline.segments) + "/");
        for (int index = 0; index <= baseline.segments; ++index)
        {
            result.Append(index == 0 ? string.Empty : ",").Append(N(baseline.xcoords![index]));
        }
        result.Append('/');
        for (int index = 0; index < baseline.segments; ++index)
        {
            result.Append(index == 0 ? string.Empty : ",")
                .Append(Bits64(baseline.quadratics![index].a)).Append(':')
                .Append(Bits(baseline.quadratics[index].b)).Append(':')
                .Append(Bits(baseline.quadratics[index].c));
        }
        return result.ToString();
    }

    private static void DumpApiText(List<string> lines, string run, TessBaseApi api)
    {
        foreach (int pageNumber in new[] { 0, 2 })
        {
            byte[]? hocr = api.GetHOCRTextBytes(pageNumber);
            lines.Add("API\t" + run + "\thocr" + pageNumber + "\t" + Hex(hocr));
            Assert.Equal(DecodeText(Hex(hocr)), api.GetHOCRText(pageNumber));

            byte[]? alto = api.GetAltoTextBytes(pageNumber);
            lines.Add("API\t" + run + "\talto" + pageNumber + "\t" + Hex(alto));
            Assert.Equal(DecodeText(Hex(alto)), api.GetAltoText(pageNumber));

            byte[]? page = api.GetPAGETextBytes(pageNumber);
            Assert.Equal(DecodeText(Hex(page)), api.GetPAGEText(pageNumber));
            lines.Add("API\t" + run + "\tpage" + pageNumber + "\t" + Hex(page == null ? null : NormalizePage(page)));

            byte[]? wordstr = api.GetWordStrBoxTextBytes(pageNumber);
            lines.Add("API\t" + run + "\twordstr" + pageNumber + "\t" + Hex(wordstr));
            Assert.Equal(DecodeText(Hex(wordstr)), api.GetWordStrBoxText(pageNumber));

            byte[]? lstmbox = api.GetLSTMBoxTextBytes(pageNumber);
            lines.Add("API\t" + run + "\tlstmbox" + pageNumber + "\t" + Hex(lstmbox));
            Assert.Equal(DecodeText(Hex(lstmbox)), api.GetLSTMBoxText(pageNumber));
        }
    }

    private static byte[]? ReadOutput(string path)
    {
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    private static List<byte[]?> NormalizeOutputs(byte[]? hocr, byte[]? alto, byte[]? page, byte[]? wordstr,
                                                  byte[]? lstmbox)
    {
        return new List<byte[]?>
        {
            hocr,
            alto,
            page == null ? null : NormalizePage(page),
            wordstr,
            lstmbox,
        };
    }

    private static void AddFileLine(List<string> lines, string run, bool ok, int imageNumber,
                                    IReadOnlyList<byte[]?> outputs)
    {
        lines.Add("FILE\t" + run + "\t" + B(ok) + "\t" + N(imageNumber) + "\t" +
                  string.Join("\t", outputs.Select(Hex)));
    }

    private static void RunFileChain(List<string> lines, string run, TessBaseApi api, List<string> problems)
    {
        string directory = Path.Combine(Path.GetTempPath(), "tess-renderers-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string hocrBase = Path.Combine(directory, "hocr");
            string altoBase = Path.Combine(directory, "alto");
            string pageBase = Path.Combine(directory, "page");
            string wordstrBase = Path.Combine(directory, "wordstr");
            string lstmboxBase = Path.Combine(directory, "lstmbox");
            bool ok;
            int imageNumber;
            using (var hocr = new TessHOcrRenderer(hocrBase))
            {
                hocr.Insert(new TessAltoRenderer(altoBase));
                hocr.Insert(new TessPAGERenderer(pageBase));
                hocr.Insert(new TessWordStrBoxRenderer(wordstrBase));
                hocr.Insert(new TessLSTMBoxRenderer(lstmboxBase));
                ok = hocr.BeginDocument("title");
                ok = hocr.AddImage(api) && ok;
                ok = hocr.AddImage(api) && ok;
                ok = hocr.AddImage(api) && ok;
                imageNumber = hocr.ImageNum;
                ok = hocr.EndDocument() && ok;
                ok = hocr.Happy && ok;
            }
            List<byte[]?> fileOutputs = NormalizeOutputs(
                ReadOutput(hocrBase + ".hocr"),
                ReadOutput(altoBase + ".xml"),
                ReadOutput(pageBase + ".page.xml"),
                ReadOutput(wordstrBase + ".box"),
                ReadOutput(lstmboxBase + ".box"));
            AddFileLine(lines, run, ok, imageNumber, fileOutputs);

            using var hocrMemory = new TessHOcrRenderer();
            var altoMemory = new TessAltoRenderer();
            var pageMemory = new TessPAGERenderer();
            var wordstrMemory = new TessWordStrBoxRenderer();
            var lstmboxMemory = new TessLSTMBoxRenderer();
            hocrMemory.Insert(altoMemory);
            hocrMemory.Insert(pageMemory);
            hocrMemory.Insert(wordstrMemory);
            hocrMemory.Insert(lstmboxMemory);
            bool memoryOk = hocrMemory.BeginDocument("title");
            memoryOk = hocrMemory.AddImage(api) && memoryOk;
            memoryOk = hocrMemory.AddImage(api) && memoryOk;
            memoryOk = hocrMemory.AddImage(api) && memoryOk;
            int memoryImageNumber = hocrMemory.ImageNum;
            memoryOk = hocrMemory.EndDocument() && memoryOk;
            memoryOk = hocrMemory.Happy && memoryOk;
            List<byte[]?> memoryOutputs = NormalizeOutputs(
                hocrMemory.GetOutputBytes(),
                altoMemory.GetOutputBytes(),
                pageMemory.GetOutputBytes(),
                wordstrMemory.GetOutputBytes(),
                lstmboxMemory.GetOutputBytes());
            if (memoryOk != ok || memoryImageNumber != imageNumber)
            {
                problems.Add(run + ": the renderer file and memory chains report different status or image numbers");
            }
            for (int index = 0; index < fileOutputs.Count; ++index)
            {
                if (fileOutputs[index] == null || memoryOutputs[index] == null ||
                    !fileOutputs[index]!.SequenceEqual(memoryOutputs[index]!))
                {
                    problems.Add(run + ": the renderer file and memory outputs differ at index " + index);
                }
            }
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private static void RunHocrRenderer(List<string> lines, string run, TessBaseApi api, List<string> problems)
    {
        string directory = Path.Combine(Path.GetTempPath(), "tess-hocr-renderer-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string outputBase = Path.Combine(directory, "hocr-font-info");
            bool ok;
            int imageNumber;
            using (var renderer = new TessHOcrRenderer(outputBase, true))
            {
                ok = renderer.BeginDocument("title");
                ok = renderer.AddImage(api) && ok;
                imageNumber = renderer.ImageNum;
                ok = renderer.EndDocument() && ok;
                ok = renderer.Happy && ok;
            }
            byte[]? fileOutput = ReadOutput(outputBase + ".hocr");

            using var memoryRenderer = new TessHOcrRenderer(true);
            bool memoryOk = memoryRenderer.BeginDocument("title");
            memoryOk = memoryRenderer.AddImage(api) && memoryOk;
            int memoryImageNumber = memoryRenderer.ImageNum;
            memoryOk = memoryRenderer.EndDocument() && memoryOk;
            memoryOk = memoryRenderer.Happy && memoryOk;
            byte[]? memoryOutput = memoryRenderer.GetOutputBytes();
            if (memoryOk != ok || memoryImageNumber != imageNumber || fileOutput == null || memoryOutput == null ||
                !fileOutput.SequenceEqual(memoryOutput))
            {
                problems.Add(run + ": hOCR font-info file and memory outputs differ");
            }
            lines.Add("FILEHOCR\t" + run + "\t" + B(ok) + "\t" + N(imageNumber) + "\t" + Hex(fileOutput));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private static void RunHocrVariant(List<string> lines, string run, TessBaseApi api, Pix pix,
                                       Action<string> setRows, bool standIn, List<string> problems,
                                       int choiceMode, bool characterBoxes, bool fontInfo)
    {
        Assert.True(api.SetVariable("lstm_choice_mode", N(choiceMode)));
        Assert.True(api.SetVariable("hocr_char_boxes", B(characterBoxes)));
        Assert.True(api.SetVariable("hocr_font_info", B(fontInfo)));
        api.SetPageSegMode(PageSegMode.PSM_RAW_LINE);
        api.SetImage(pix);
        setRows(run);
        int recognizeRc = api.Recognize();
        lines.Add("RUN\t" + run + "\t0\t" + N(recognizeRc));
        if (!standIn)
        {
            DumpRows(lines, run, api);
        }
        if (recognizeRc >= 0)
        {
            byte[]? hocr = api.GetHOCRTextBytes(0);
            lines.Add("API\t" + run + "\thocr0\t" + Hex(hocr));
            Assert.Equal(DecodeText(Hex(hocr)), api.GetHOCRText(0));
            if (choiceMode == 1 && characterBoxes && fontInfo)
            {
                RunHocrRenderer(lines, run, api, problems);
            }
        }
    }

    private static void RunPageVariant(List<string> lines, string run, TessBaseApi api, Pix pix,
                                      Action<string> setRows, bool standIn)
    {
        Assert.True(api.SetVariable("page_xml_polygon", "1"));
        Assert.True(api.SetVariable("page_xml_level", "1"));
        api.SetPageSegMode(PageSegMode.PSM_RAW_LINE);
        api.SetImage(pix);
        setRows(run);
        int recognizeRc = api.Recognize();
        lines.Add("RUN\t" + run + "\t0\t" + N(recognizeRc));
        if (!standIn)
        {
            DumpRows(lines, run, api);
        }
        if (recognizeRc >= 0)
        {
            byte[]? page = api.GetPAGETextBytes(0);
            Assert.Equal(DecodeText(Hex(page)), api.GetPAGEText(0));
            lines.Add("API\t" + run + "\tpage0\t" + Hex(page == null ? null : NormalizePage(page)));
        }
    }

    private static List<string> RunCase(CaseRow value, string corpus, string reference,
                                        Dictionary<string, List<string>> rowsByRun, List<string> expectedLines,
                                        bool standIn, List<string> problems)
    {
        var lines = new List<string>();
        string datapath = Path.Combine(corpus, "models", "tessdata_" + value.Quality);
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
            api.SegmentPageHook = currentApi =>
            {
                try
                {
                    return currentApi.Tess!.SegmentPage(string.Empty, currentApi.BlockList!, null, null);
                }
                catch (NotImplementedException exception) when (exception.Message.Contains("M3.10", StringComparison.Ordinal) ||
                                                                exception.Message.Contains("M3.13", StringComparison.Ordinal))
                {
                    currentApi.BlockList!.Clear();
                    return LineLayoutStandIn.Substitute(currentApi.Tess!, currentApi.BlockList!, currentRows);
                }
            };
        }
        void SetRows(string run)
        {
            currentRows = rowsByRun.TryGetValue(run, out List<string>? rows) ? rows : new List<string>();
        }

        string mainRun = value.Id + "/main";
        int initRc = api.Init(datapath, value.Language, OcrEngineMode.OEM_LSTM_ONLY, null, variables);
        if (initRc != 0)
        {
            lines.Add("RUN\t" + mainRun + "\t" + N(initRc) + "\t-1");
            return lines;
        }
        string imagePath = Path.Combine(reference, "images", value.Image);
        if (!File.Exists(imagePath))
        {
            throw new FileNotFoundException("Missing renderer reference image " + imagePath);
        }
        Pix pix = Pix.Read(imagePath);
        api.SetPageSegMode(PageSegMode.PSM_RAW_LINE);
        api.SetImage(pix);
        SetRows(mainRun);
        int recognizeRc = api.Recognize();
        lines.Add("RUN\t" + mainRun + "\t" + N(initRc) + "\t" + N(recognizeRc));
        if (!standIn)
        {
            DumpRows(lines, mainRun, api);
        }
        if (recognizeRc >= 0)
        {
            DumpApiText(lines, mainRun, api);
            RunFileChain(lines, mainRun, api, problems);
        }

        foreach (string expectedLine in expectedLines)
        {
            string[] fields = expectedLine.Split('\t');
            if (fields[0] != "RUN" || fields[1] == mainRun)
            {
                continue;
            }
            string variantRun = fields[1];
            string variant = variantRun.Substring(variantRun.LastIndexOf('/') + 1);
            switch (variant)
            {
                case "lstm1_boxes":
                    RunHocrVariant(lines, variantRun, api, pix, SetRows, standIn, problems, 1, true, true);
                    break;
                case "lstm1_raw":
                    RunHocrVariant(lines, variantRun, api, pix, SetRows, standIn, problems, 1, false, false);
                    break;
                case "lstm2_boxes":
                    RunHocrVariant(lines, variantRun, api, pix, SetRows, standIn, problems, 2, true, true);
                    break;
                case "lstm2_ctc":
                    RunHocrVariant(lines, variantRun, api, pix, SetRows, standIn, problems, 2, false, false);
                    break;
                case "page_word_polygon":
                    RunPageVariant(lines, variantRun, api, pix, SetRows, standIn);
                    break;
                default:
                    throw new InvalidDataException("Unknown renderer variant " + variantRun);
            }
        }
        return lines;
    }

    private static string Shorten(string value)
    {
        return value.Length > 400 ? value.Substring(0, 400) + "..." : value;
    }

    private void Run(bool standIn)
    {
        if (!TryGetEnvironment(out string reference, out string expectedPath, out string corpus))
        {
            return;
        }
        Expected expected = ParseExpected(expectedPath);
        Assert.Equal(new[] { "HARNESS\trenderers\t1", "VERSION\t" + TessBaseApi.Version() }, expected.Header);
        List<CaseRow> cases = ReadCases(Path.Combine(reference, "cases.tsv"));
        Assert.Equal(expected.Done, cases.Count);

        var failures = new List<string>();
        int compared = 0;
        int runs = 0;
        foreach (CaseRow value in cases)
        {
            Assert.True(expected.ByCase.TryGetValue(value.Id, out List<string>? expectedLines),
                        "The renderer reference has no case " + value.Id);
            var rowsByRun = new Dictionary<string, List<string>>();
            foreach (string line in expectedLines!)
            {
                string[] fields = line.Split('\t');
                if (fields[0] == "ROW")
                {
                    if (!rowsByRun.TryGetValue(fields[1], out List<string>? rows))
                    {
                        rows = new List<string>();
                        rowsByRun[fields[1]] = rows;
                    }
                    rows.Add(line);
                }
            }
            List<string> actual;
            try
            {
                actual = RunCase(value, corpus, reference, rowsByRun, expectedLines, standIn, failures);
            }
            catch (Exception exception) when (exception is not Xunit.Sdk.XunitException)
            {
                throw new InvalidOperationException("Renderer case " + value.Id + " (" + value.Quality + "/" +
                                                    value.Language + " " + value.Image + "): " + exception, exception);
            }
            List<string> wanted = expectedLines.Where(line => !standIn || !line.StartsWith("ROW\t", StringComparison.Ordinal)).ToList();
            ++runs;
            int count = Math.Min(wanted.Count, actual.Count);
            for (int index = 0; index < count; ++index)
            {
                ++compared;
                if (wanted[index] != actual[index])
                {
                    failures.Add(value.Id + " (" + value.Quality + "/" + value.Language + " " + value.Image + ") line " +
                                 index + ":\n  expected " + Shorten(wanted[index]) + "\n  actual   " + Shorten(actual[index]));
                }
            }
            if (wanted.Count != actual.Count)
            {
                failures.Add(value.Id + ": " + wanted.Count + " reference lines but " + actual.Count + " managed lines");
            }
        }
        output.WriteLine(runs + " cases, " + compared + " lines compared, " + failures.Count + " differences");
        foreach (string failure in failures.Take(30))
        {
            output.WriteLine(failure);
        }
        Assert.True(failures.Count == 0, failures.Count + " differences; first: " +
                                          (failures.Count == 0 ? string.Empty : failures[0]));
    }

    [Fact]
    public void RenderersMatchNativeWithTheStandInLayout()
    {
        Run(true);
    }

    [RealPageLayoutFact]
    public void RenderersMatchNativeWithTheRealLayout()
    {
        Run(false);
    }
}
