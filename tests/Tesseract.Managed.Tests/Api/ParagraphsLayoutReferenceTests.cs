// Public API paragraph-output differential: PSM 6 and 13 against the upstream oracle.
// UTF-8, hOCR and TSV are compared byte-for-byte; level 3 TSV words and paragraph separators are asserted.
using System;
using System.IO;
using System.Text;
using Leptonica;
using Xunit;

namespace Tesseract.Tests.Api;

public sealed class ParagraphsLayoutReferenceTests
{
    private static string Hex(byte[]? bytes)
    {
        return bytes == null ? "null" : (bytes.Length == 0 ? "-" : Convert.ToHexString(bytes).ToLowerInvariant());
    }

    private static int CountToken(string text, string token)
    {
        int count = 0;
        int at = 0;
        while ((at = text.IndexOf(token, at, StringComparison.Ordinal)) >= 0)
        {
            ++count;
            at += token.Length;
        }
        return count;
    }

    [Fact]
    public void PublicParagraphOutputsMatchNativeForPsm6And13()
    {
        string? expected_path = Environment.GetEnvironmentVariable("TESS_PARAGRAPHS_LAYOUT_EXPECTED");
        string? reference_dir = Environment.GetEnvironmentVariable("TESS_PARAGRAPHS_LAYOUT_REFERENCE");
        string? corpus_dir = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        if (string.IsNullOrEmpty(expected_path) || string.IsNullOrEmpty(reference_dir) || string.IsNullOrEmpty(corpus_dir))
        {
            if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Fail("CI must set TESS_PARAGRAPHS_LAYOUT_EXPECTED, TESS_PARAGRAPHS_LAYOUT_REFERENCE and TESS_CORPUS_DIR.");
            }
            return;
        }
        string reference_expected = Path.Combine(reference_dir, "paragraphs-layout-expected.txt");
        Assert.True(File.Exists(expected_path), "Missing layout expected file: " + expected_path);
        Assert.True(File.Exists(reference_expected), "Missing layout reference file: " + reference_expected);
        string expected = File.ReadAllText(expected_path);
        Assert.Equal(expected, File.ReadAllText(reference_expected));

        string image_path = Path.Combine(corpus_dir, "pages", "phototest.tif");
        string models = Path.Combine(corpus_dir, "models", "tessdata_fast");
        Assert.True(File.Exists(image_path), "Missing page image: " + image_path);
        var actual = new StringBuilder();
        actual.Append("HARNESS\tparagraph-layout\t1\n");
        using var image = Pix.Read(image_path);
        using var api = new TessBaseApi();
        var variables = new[] { new System.Collections.Generic.KeyValuePair<string, string>("dotproduct", "generic") };
        Assert.Equal(0, api.Init(models, "eng", OcrEngineMode.OEM_LSTM_ONLY, null, variables));
        foreach (int psm in new[] { 6, 13 })
        {
            api.SetPageSegMode((PageSegMode)psm);
            api.SetImage(image);
            int recognize = api.Recognize();
            byte[]? utf8 = api.GetUTF8TextBytes();
            byte[]? hocr = api.GetHOCRTextBytes(0);
            byte[]? tsv = api.GetTSVTextBytes(0);
            actual.Append("CASE\t").Append(psm).Append('\t').Append(recognize).Append('\n');
            actual.Append("UTF8\t").Append(psm).Append('\t').Append(Hex(utf8)).Append('\n');
            actual.Append("HOCR\t").Append(psm).Append('\t').Append(Hex(hocr)).Append('\n');
            actual.Append("TSV\t").Append(psm).Append('\t').Append(Hex(tsv)).Append('\n');
            string utf8_text = utf8 == null ? string.Empty : Encoding.UTF8.GetString(utf8);
            string hocr_text = hocr == null ? string.Empty : Encoding.UTF8.GetString(hocr);
            string tsv_text = tsv == null ? string.Empty : Encoding.UTF8.GetString(tsv);
            int level3 = 0;
            foreach (string tsv_row in tsv_text.Split('\n'))
            {
                if (tsv_row.StartsWith("3\t", StringComparison.Ordinal))
                {
                    ++level3;
                }
            }
            actual.Append("METRICS\t").Append(psm).Append('\t').Append(CountToken(utf8_text, "\n\n"))
                  .Append('\t').Append(CountToken(hocr_text, "class=\'ocr_par\'")).Append('\t').Append(level3).Append('\n');
            Assert.Equal(0, recognize);
            if (psm == 6)
            {
                Assert.True(CountToken(utf8_text, "\n\n") > 0, "PSM 6 UTF-8 output must contain paragraph blank lines.");
                Assert.True(CountToken(hocr_text, "class=\'ocr_par\'") > 0, "PSM 6 hOCR must contain paragraphs.");
            }
            Assert.True(level3 > 0, "TSV must contain level 3 paragraph rows.");
            api.Clear();
        }
        actual.Append("DONE\t2\n");
        Assert.Equal(expected, actual.ToString());

    }
}
