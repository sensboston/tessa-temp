// Bit-for-bit reference tests for the remaining LSTM TessBaseAPI methods (M5.1).
// The native oracle is tests/native/m51/harness.cpp, built from upstream 5.5.5 by
// tools/reference/430-m51-reference.sh.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Leptonica;
using Tesseract.CCMain;
using Xunit;

namespace Tesseract.Tests.Api;

public sealed class M51ReferenceTests
{
    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Bits(float value) =>
        BitConverter.SingleToInt32Bits(value).ToString("x", CultureInfo.InvariantCulture);

    private static string Hex(byte[]? data)
    {
        if (data == null)
        {
            return "null";
        }
        if (data.Length == 0)
        {
            return "-";
        }
        StringBuilder result = new StringBuilder(data.Length * 2);
        for (int i = 0; i < data.Length; i++)
        {
            result.Append(data[i].ToString("x2", CultureInfo.InvariantCulture));
        }
        return result.ToString();
    }

    private static string Hex(string? text)
    {
        return text == null ? "null" : Hex(Encoding.UTF8.GetBytes(text));
    }

    private static string PixText(Pix? pix)
    {
        if (pix == null)
        {
            return "null";
        }
        ulong hash = 14695981039346656037UL;
        for (int y = 0; y < pix.Height; y++)
        {
            for (int x = 0; x < pix.Width; x++)
            {
                pix.GetPixel(x, y, out uint pixel);
                for (int i = 0; i < 4; i++)
                {
                    hash ^= (byte)(pixel >> (8 * i));
                    hash *= 1099511628211UL;
                }
            }
        }
        return N(pix.Width) + "x" + N(pix.Height) + "x" + N(pix.Depth) + ":" +
               hash.ToString("x", CultureInfo.InvariantCulture);
    }

    private static void DumpComponents(List<string> lines, string run, string name,
                                       List<BaseApiComponent>? components, bool blockIds, bool paraIds)
    {
        lines.Add("COMP\t" + run + "\t" + name + "\t" + N(components?.Count ?? -1) +
                  ComponentsText(components, blockIds, paraIds));
    }

    private static string ComponentsText(List<BaseApiComponent>? components, bool blockIds, bool paraIds)
    {
        if (components == null)
        {
            return string.Empty;
        }
        StringBuilder result = new StringBuilder();
        foreach (BaseApiComponent component in components)
        {
            result.Append('\t').Append(N(component.Left)).Append(',').Append(N(component.Top)).Append(',')
                .Append(N(component.Right)).Append(',').Append(N(component.Bottom)).Append(':')
                .Append(PixText(component.Image));
            if (blockIds)
            {
                result.Append(':').Append(N(component.BlockId));
            }
            if (paraIds)
            {
                result.Append(':').Append(N(component.ParagraphId));
            }
        }
        return result.ToString();
    }

    private static void DumpComponents(List<string> lines, string run, TessBaseApi api)
    {
        DumpComponents(lines, run, "regions", api.GetRegions(), false, false);
        DumpComponents(lines, run, "lines", api.GetTextlines(false, 0), true, true);
        DumpComponents(lines, run, "strips", api.GetStrips(), true, false);
        DumpComponents(lines, run, "words", api.GetWords(), false, false);
        DumpComponents(lines, run, "symbols", api.GetConnectedComponents(), false, false);
        for (int level = 0; level <= (int)PageIteratorLevel.RIL_SYMBOL; level++)
        {
            List<BaseApiComponent>? components = api.GetComponentImages((PageIteratorLevel)level, false, false, 0);
            DumpComponents(lines, run, "level" + N(level), components, true, true);
        }
    }

    private static void DumpRun(List<string> lines, string run, TessBaseApi api, int rc)
    {
        byte[]? box = api.GetBoxText(0);
        byte[]? unlv = api.GetUNLVText();
        bool direction = api.GetTextDirection(out int offset, out float slope);
        List<(int orientation, bool verticalWriting)> orientations = api.GetBlockTextOrientations();
        List<BaseApiComponent>? textBlocks = api.GetComponentImages(PageIteratorLevel.RIL_BLOCK, true, false, 0);
        int textLength = api.TextLength(out int blobs);
        StringBuilder row = new StringBuilder();
        row.Append("RUN\t").Append(run).Append('\t').Append(N(rc)).Append('\t')
            .Append(N(api.GetSourceYResolution())).Append('\t').Append(Bits(api.GetGradient())).Append('\t')
            .Append(direction ? "1" : "0").Append(',').Append(N(offset)).Append(',').Append(Bits(slope)).Append('\t')
            .Append(N(textLength)).Append(',').Append(N(blobs)).Append('\t').Append(Hex(box)).Append('\t')
            .Append(Hex(unlv)).Append('\t').Append(N(textBlocks?.Count ?? 0));
        if (textBlocks != null)
        {
            for (int i = 0; i < textBlocks.Count && i < orientations.Count; i++)
            {
                row.Append('\t').Append(N(orientations[i].orientation)).Append(',')
                    .Append(orientations[i].verticalWriting ? "1" : "0");
            }
        }
        lines.Add(row.ToString());
    }

    private static string ModelDirectory(string path)
    {
        string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return Path.GetFileName(trimmed);
    }

    private static void DumpMetadata(List<string> lines, string quality, TessBaseApi api)
    {
        List<string> loaded = api.GetLoadedLanguagesAsVector();
        List<string> available = api.GetAvailableLanguagesAsVector();
        StringBuilder row = new StringBuilder("META\t").Append(quality).Append('\t')
            .Append(Hex(ModelDirectory(api.GetDatapath()))).Append('\t').Append(Hex(api.GetInitLanguagesAsString()));
        foreach (string language in loaded)
        {
            row.Append('\t').Append(Hex(language));
        }
        lines.Add(row.ToString());
        foreach (string language in available)
        {
            lines.Add("LANG\t" + quality + "\t" + Hex(language));
        }
    }

    private static void DumpPage(List<string> lines, string quality, string corpus, string page, PageSegMode mode,
                                 TessBaseApi api)
    {
        Pix pix = Pix.Read(Path.Combine(corpus, "pages", page));
        api.SetPageSegMode(mode);
        api.SetInputName(page);
        api.SetImage(pix);
        int rc = api.Recognize();
        string run = quality + "/" + page + "/" + N((int)mode);
        api.SetSourceResolution(300);
        lines.Add("INPUT\t" + run + "\t" + Hex(api.GetInputName()) + "\t" + PixText(api.GetInputImage()) +
                  "\t" + N(api.GetSourceYResolution()));
        DumpRun(lines, run, api, rc);
        DumpComponents(lines, run, api);
    }

    private static void DumpTesseractRect(List<string> lines, string quality, string corpus, TessBaseApi api)
    {
        Pix pix = Pix.Read(Path.Combine(corpus, "pages", "phototest.tif"));
        Pix grey = pix.ConvertTo8(false);
        int width = grey.Width;
        int height = grey.Height;
        byte[] bytes = new byte[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                grey.GetPixel(x, y, out uint pixel);
                bytes[y * width + x] = (byte)pixel;
            }
        }
        api.SetPageSegMode(PageSegMode.PSM_SINGLE_BLOCK);
        lines.Add("RECT\t" + quality + "\t" + Hex(api.TesseractRect(bytes, 1, width, 0, 0, width, height)));
    }

    private static bool TryEnvironment(out string reference, out string expectedPath, out string corpus)
    {
        reference = Environment.GetEnvironmentVariable("TESS_M51_REFERENCE") ?? string.Empty;
        string expected = Environment.GetEnvironmentVariable("TESS_M51_EXPECTED") ?? string.Empty;
        corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR") ?? string.Empty;
        expectedPath = string.IsNullOrWhiteSpace(expected) && !string.IsNullOrWhiteSpace(reference)
                           ? Path.Combine(reference, "m51-expected.txt")
                           : expected;
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(expectedPath) ||
            string.IsNullOrWhiteSpace(corpus))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                         "TESS_M51_REFERENCE, TESS_M51_EXPECTED and TESS_CORPUS_DIR are required in CI.");
            return false;
        }
        Assert.True(File.Exists(expectedPath), "Missing " + expectedPath);
        return true;
    }

    [Fact]
    public void RemainingBaseApiMethodsMatchTheNativeReference()
    {
        if (!TryEnvironment(out string reference, out string expectedPath, out string corpus))
        {
            return;
        }
        string[] pages = { "phototest.tif", "phototest_2.tif", "eurotext.tif", "segmodeimg.tif",
                           "phototestrot.tif", "8071_093.3B.tif", "8087_054.3G.tif" };
        PageSegMode[] modes = { PageSegMode.PSM_SINGLE_BLOCK, PageSegMode.PSM_SINGLE_LINE,
                                PageSegMode.PSM_SINGLE_WORD, PageSegMode.PSM_RAW_LINE };
        string[] qualities = { "fast", "best" };
        List<string> actual = new List<string> { "HARNESS\tm51\t1" };
        int runs = 0;
        foreach (string quality in qualities)
        {
            using var api = new TessBaseApi();
            string model = Path.Combine(corpus, "models", "tessdata_" + quality);
            KeyValuePair<string, string>[] variables = { new("dotproduct", "generic") };
            Assert.Equal(0, api.Init(model, "eng", OcrEngineMode.OEM_LSTM_ONLY, variables: variables));
            actual.Add("INIT\t" + quality + "\t0");
            DumpMetadata(actual, quality, api);
            foreach (string page in pages)
            {
                foreach (PageSegMode mode in modes)
                {
                    DumpPage(actual, quality, corpus, page, mode, api);
                    runs++;
                }
            }
            DumpTesseractRect(actual, quality, corpus, api);
            string tiff = Path.Combine(reference, "m51-multipage.tif");
            api.SetPageSegMode(PageSegMode.PSM_SINGLE_BLOCK);
            using var textRenderer = new TessTextRenderer();
            var tsvRenderer = new TessTsvRenderer();
            textRenderer.Insert(tsvRenderer);
            bool processed = api.ProcessPages(tiff, null, 0, textRenderer);
            actual.Add("PROCESS\t" + quality + "\t" + (processed ? "1" : "0") + "\t" +
                       Hex(textRenderer.GetOutputBytes()) + "\t" + Hex(tsvRenderer.GetOutputBytes()));
        }
        actual.Add("DONE\t" + N(runs));
        string[] expected = File.ReadAllLines(expectedPath);
        Assert.Equal(expected, actual);
    }
}
