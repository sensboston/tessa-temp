// TessPDFRenderer (M5.3) against the real upstream 5.5.5 renderer (tests/native/pdf/harness.cpp, written to
// pdf-expected.txt by tools/reference/360-pdf-reference.sh).
//
// The cases are the line images of the tessclass reference, the same cases as the baseapi reference: every case is
// rendered with the page image and the text layer (variant img), and the first two cases of every (quality, language)
// also as the text layer only (text) and as a chain of three images in one document (chain3). The managed run does the
// same steps in the same order: Init (OEM_LSTM_ONLY, dotproduct=generic, the Devanagari split strategies NO_SPLIT),
// SetPageSegMode(PSM_RAW_LINE), SetImage(Pix), then one TessPDFRenderer with BeginDocument, AddImage and EndDocument.
// The result is compared with PdfStructure: the objects, the dictionaries and the inflated stream data.
//
// Two layouts are tested:
//  - the stand-in test uses the documented stand-in layout for PSM 13 (see BaseApiReferenceTests and
//    LineLayoutStandIn): while BaselineDetect (M3.10) and make_single_word (M3.13) are not ported, the real SegmentPage
//    throws NotImplementedException and the blocks are made from the rows that the native baseapi reference gives for
//    the run main of the case (the ROW lines of baseapi-expected.txt);
//  - the real-layout test runs the same comparison with the real SegmentPage. It is skipped with a message while
//    SegmentPage throws NotImplementedException (RealPageLayoutFact) and starts by itself when those stages land.
//
// The data directory of the renderer is the empty directory of the reference, so both sides use the built-in font.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Leptonica;
using Tesseract.CCMain;
using Tesseract.Tests.CCMain;
using Xunit.Abstractions;

namespace Tesseract.Tests.Api;

public sealed class PdfReferenceTests
{
    private readonly ITestOutputHelper output;

    public PdfReferenceTests(ITestOutputHelper output) => this.output = output;

    // One row of cases.tsv: the id, the quality, the language and the image file.
    private sealed class CaseRow
    {
        internal string Id = string.Empty;
        internal string Quality = string.Empty;
        internal string Lang = string.Empty;
        internal string Image = string.Empty;
    }

    // One CASE row of pdf-expected.txt: the case, the variant, the file of the native PDF (relative to the reference)
    // and the native result of the renderer calls (true when every call returned true).
    private sealed class ExpectedRow
    {
        internal string Case = string.Empty;
        internal string Variant = string.Empty;
        internal string File = string.Empty;
        internal bool Ok;
    }

    private static readonly List<KeyValuePair<string, string>> Variables = new List<KeyValuePair<string, string>>
    {
        new KeyValuePair<string, string>("dotproduct", "generic"),
        new KeyValuePair<string, string>("ocr_devanagari_split_strategy", "0"),
        new KeyValuePair<string, string>("pageseg_devanagari_split_strategy", "0"),
    };

    // The environment of the reference: the reference directory, the expected file, the rows of the baseapi reference
    // and the corpus. In CI a missing value fails the test; locally the test is skipped with a message.
    private bool TryGetEnvironment(out string reference, out string expectedPath, out string baseapiPath, out string corpus)
    {
        reference = Environment.GetEnvironmentVariable("TESS_PDF_REFERENCE") ?? string.Empty;
        string expectedFile = Environment.GetEnvironmentVariable("TESS_PDF_EXPECTED") ?? string.Empty;
        baseapiPath = Environment.GetEnvironmentVariable("TESS_BASEAPI_EXPECTED") ?? string.Empty;
        corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR") ?? string.Empty;
        expectedPath = string.IsNullOrWhiteSpace(expectedFile) && !string.IsNullOrWhiteSpace(reference)
                           ? Path.Combine(reference, "pdf-expected.txt")
                           : expectedFile;
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(expectedPath) ||
            string.IsNullOrWhiteSpace(baseapiPath) || string.IsNullOrWhiteSpace(corpus))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                         "TESS_PDF_REFERENCE, TESS_PDF_EXPECTED, TESS_BASEAPI_EXPECTED and TESS_CORPUS_DIR are required in CI.");
            output.WriteLine("The PDF reference, the baseapi reference or the corpus is not available; the check is skipped locally.");
            return false;
        }
        Assert.True(File.Exists(expectedPath), "Missing " + expectedPath);
        Assert.True(File.Exists(baseapiPath), "Missing " + baseapiPath);
        return true;
    }

    // The cases of cases.tsv, without the header and the comment lines.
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

    // The CASE rows of pdf-expected.txt, and the DONE count that must match them.
    private static List<ExpectedRow> ReadExpected(string path, out int done)
    {
        var rows = new List<ExpectedRow>();
        done = -1;
        foreach (string line in File.ReadLines(path))
        {
            string[] f = line.Split('\t');
            if (f[0] == "CASE")
            {
                Assert.True(f.Length >= 6, "Bad CASE row: " + line);
                rows.Add(new ExpectedRow { Case = f[1], Variant = f[2], File = f[3], Ok = f[5] == "ok" });
            }
            else if (f[0] == "DONE")
            {
                done = int.Parse(f[1], System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        return rows;
    }

    // The ROW lines of the baseapi reference for the run main of every case, grouped by the run name.
    private static Dictionary<string, List<string>> ReadRows(string path)
    {
        var rowsByRun = new Dictionary<string, List<string>>();
        foreach (string line in File.ReadLines(path))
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
        return rowsByRun;
    }

    // Renders one case with the managed API and returns the PDF bytes. ok receives the result of the renderer calls,
    // combined as the harness combines them.
    private static byte[] RenderManaged(CaseRow c, string variant, string corpus, string reference,
                                        Dictionary<string, List<string>> rowsByRun, bool standIn, out bool ok)
    {
        string datapath = Path.Combine(corpus, "models", "tessdata_" + c.Quality);
        bool textonly = variant == "text";
        int images = variant == "chain3" ? 3 : 1;
        string nodata = Path.Combine(reference, "nodata");
        List<string> currentRows = rowsByRun.TryGetValue(c.Id + "/main", out List<string>? r) ? r : new List<string>();

        using var api = new TessBaseApi();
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
        int initRc = api.Init(datapath, c.Lang, OcrEngineMode.OEM_LSTM_ONLY, null, Variables);
        Assert.True(initRc == 0, "Init failed for " + c.Id + " with " + initRc);
        api.SetPageSegMode(PageSegMode.PSM_RAW_LINE);
        Pix pix = Pix.Read(Path.Combine(reference, "images", c.Image));
        api.SetImage(pix);

        using var renderer = new TessPDFRenderer(nodata, textonly);
        ok = renderer.BeginDocument("Tesseract PDF reference");
        for (int i = 0; i < images; ++i)
        {
            ok = renderer.AddImage(api) && ok;
        }
        ok = renderer.EndDocument() && ok;
        byte[]? bytes = renderer.GetOutputBytes();
        Assert.NotNull(bytes);
        return bytes!;
    }

    private void Run(bool standIn)
    {
        if (!TryGetEnvironment(out string reference, out string expectedPath, out string baseapiPath, out string corpus))
        {
            return;
        }
        List<CaseRow> cases = ReadCases(Path.Combine(reference, "cases.tsv"));
        var casesById = cases.ToDictionary(c => c.Id);
        List<ExpectedRow> expected = ReadExpected(expectedPath, out int done);
        Assert.True(done == expected.Count, "DONE " + done + " does not match " + expected.Count + " CASE rows");
        Dictionary<string, List<string>> rowsByRun = ReadRows(baseapiPath);

        var failures = new List<string>();
        int compared = 0;
        int failedNative = 0;
        foreach (ExpectedRow row in expected)
        {
            Assert.True(casesById.TryGetValue(row.Case, out CaseRow? c), "The reference has no case " + row.Case);
            byte[] nativeBytes = File.ReadAllBytes(Path.Combine(reference, row.File));
            byte[] managedBytes = RenderManaged(c!, row.Variant, corpus, reference, rowsByRun, standIn, out bool ok);
            foreach (string problem in PdfStructure.Compare(nativeBytes, managedBytes))
            {
                failures.Add(row.Case + "/" + row.Variant + ": " + problem);
            }
            if (ok != row.Ok)
            {
                failures.Add(row.Case + "/" + row.Variant + ": the renderer calls return " + ok + ", native " + row.Ok);
            }
            if (!row.Ok)
            {
                ++failedNative;
            }
            ++compared;
        }
        output.WriteLine("compared " + compared + " PDFs with the native reference; " + failedNative +
                         " of them with an image the renderer rejects (AddImage false on both sides)");
        Assert.True(failures.Count == 0,
                    string.Join("\n", failures.Take(20)) + (failures.Count > 20 ? "\n... " + failures.Count + " in all" : string.Empty));
    }

    [Fact]
    public void PdfsMatchNativeWithTheStandInLayout() => Run(true);

    [RealPageLayoutFact]
    public void PdfsMatchNativeWithTheRealLayout() => Run(false);
}
