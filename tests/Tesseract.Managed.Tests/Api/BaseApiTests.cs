// Tests of the TessBaseApi subset and the renderers (M2.12) that need no native reference.
//
// Ported from upstream unittest/baseapi_test.cc, the parts that need only the methods of the subset:
//  - SetRectangleIsClippedToImage (TesseractTest.SetRectangleIsClippedToImage): with InitForAnalysePage, as upstream;
//  - RecognizeWithoutLanguage (TesseractTest.RecognizeWithoutLanguage): the data path is an empty directory (no
//    traineddata is needed: the test is about a failed or empty Init);
//  - MultipleInstanceVariables (TestMultipleTessInstanceVariables): eng and hin from the corpus;
//  - EmptyPageOutputConsistency (TesseractTest.EmptyPageOutputConsistency): the text and TSV of a blank page; it runs
//    the real page layout, so it is skipped with a message while that layout throws NotImplementedException.
// Not ported (they need the legacy engine, the hOCR / ALTO / PAGE output, the OSD, the adaptive classifier, the
// component images, or test images that are not in the corpus): BasicTesseractTest, ClassificationBudgetTest,
// IteratesParagraphsEvenIfNotDetected, HOCR*, AdaptToWordStrTest, BasicLSTMTest, LSTMGeometryTest, Osd*,
// DetectOrientationScriptNeedsLegacyModel, InitConfigOnlyTest, TrainLineRecognizerWithoutModel, TestMultipleTessInstances,
// the PAGE and ALTO tests. The comparison with the real TessBaseAPI for PSM 13 is in BaseApiReferenceTests.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Leptonica;

namespace Tesseract.Tests.Api;

public sealed class BaseApiTests
{
    private static string? CorpusModels()
    {
        string corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(corpus))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                         "TESS_CORPUS_DIR is required in CI.");
            return null;
        }
        return Path.Combine(corpus, "models", "tessdata_fast");
    }

    private static Pix WhitePix(int width, int height)
    {
        Pix pix = Pix.Create(width, height, 8);
        for (int y = 0; y < height; ++y)
        {
            for (int x = 0; x < width; ++x)
            {
                pix.SetPixel(x, y, 255);
            }
        }
        return pix;
    }

    private static void ClearRect(Pix pix, int left, int top, int width, int height)
    {
        for (int y = top; y < top + height; ++y)
        {
            for (int x = left; x < left + width; ++x)
            {
                pix.SetPixel(x, y, 0);
            }
        }
    }

    [Fact]
    public void VersionIsTheUpstreamVersion()
    {
        Assert.Equal("5.5.5", TessBaseApi.Version());
        Assert.Equal(UpstreamInfo.Version, TessBaseApi.Version());
    }

    // baseapi_test.cc: TesseractTest.SetRectangleIsClippedToImage.
    [Fact]
    public void SetRectangleIsClippedToImage()
    {
        Pix src = WhitePix(100, 60);
        ClearRect(src, 10, 10, 30, 20);
        (int Left, int Top, int Width, int Height, int ExpectedWidth, int ExpectedHeight)[] cases =
        {
            (10, 10, 20, 20, 20, 20),        // Inside the image: unchanged.
            (80, 40, 50, 50, 20, 20),        // Beyond the right and bottom edges.
            (-10, -10, 30, 30, 20, 20),      // Beyond the left and top edges.
            (90, 0, 1000000000, 60, 10, 60), // Huge width must not overflow.
        };
        foreach (var test in cases)
        {
            using var api = new TessBaseApi();
            api.InitForAnalysePage();
            api.SetImage(src);
            api.SetRectangle(test.Left, test.Top, test.Width, test.Height);
            Pix? thresholded = api.GetThresholdedImage();
            Assert.NotNull(thresholded);
            Assert.Equal(test.ExpectedWidth, thresholded!.Width);
            Assert.Equal(test.ExpectedHeight, thresholded.Height);
        }
        // An empty rectangle, or one that is entirely outside of the image, cannot be recognized: this must fail
        // cleanly.
        int[][] emptyRects = { new[] { 0, 0, 0, 0 }, new[] { 10, 10, 0, 20 }, new[] { 200, 200, 10, 10 }, new[] { -50, 0, 20, 20 } };
        foreach (int[] rect in emptyRects)
        {
            using var api = new TessBaseApi();
            api.InitForAnalysePage();
            api.SetImage(src);
            api.SetRectangle(rect[0], rect[1], rect[2], rect[3]);
            Assert.Null(api.GetThresholdedImage());
        }
    }

    // baseapi_test.cc: TesseractTest.RecognizeWithoutLanguage.
    [Fact]
    public void RecognizeWithoutLanguage()
    {
        string empty = Path.Combine(Path.GetTempPath(), "tess-no-models-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(empty);
        try
        {
            // A white page with a row of hollow black boxes, so that layout analysis finds a text line to recognize.
            Pix text = WhitePix(600, 120);
            for (int x = 20; x < 560; x += 36)
            {
                ClearRect(text, x, 30, 22, 4);
                ClearRect(text, x, 70, 22, 4);
                ClearRect(text, x, 30, 4, 44);
                ClearRect(text, x + 18, 30, 4, 44);
            }
            {
                using var api = new TessBaseApi();
                Assert.Equal(0, api.Init(empty, null));
                api.SetImage(text);
                Assert.Equal(-1, api.Recognize());
                Assert.Null(api.GetUTF8Text());
                Assert.Null(api.GetTSVText(0));
                Assert.Equal(0, api.MeanTextConf());
                Assert.Null(api.AllWordConfidences());
            }
            {
                using var api = new TessBaseApi();
                Assert.Equal(-1, api.Init(empty, "no_such_language"));
                api.SetImage(text);
                Assert.Equal(-1, api.Recognize());
                Assert.Null(api.GetUTF8Text());
            }
        }
        finally
        {
            Directory.Delete(empty, true);
        }
    }

    // baseapi_test.cc: language accessors, source metadata and input image accessors.
    [Fact]
    public void M51BaseApiMetadataAccessors()
    {
        string? models = CorpusModels();
        if (models == null)
        {
            return;
        }

        using var api = new TessBaseApi();
        Assert.Equal(0, api.Init(models, "eng"));
        Assert.Equal("eng", api.GetInitLanguagesAsString());
        Assert.Equal(new[] { "eng" }, api.GetLoadedLanguagesAsVector());
        Assert.Contains("eng", api.GetAvailableLanguagesAsVector());
        Assert.False(string.IsNullOrEmpty(api.GetDatapath()));
        api.SetInputName("page.tif");
        Assert.Equal("page.tif", api.GetInputName());
        Assert.True(api.PrintVariables().Contains("tessedit_pageseg_mode", StringComparison.Ordinal));
        Assert.True(api.SetDebugVariable("paragraph_debug_level", "1"));
        Assert.True(api.GetIntVariable("paragraph_debug_level", out int debugLevel));
        Assert.Equal(1, debugLevel);
        int characterId = api.Tess!.unicharset.unichar_to_id("A");
        Assert.True(api.IsValidCharacter("A"));
        Assert.Equal("A", api.GetUnichar(characterId));
        Assert.True(api.NumDawgs() >= 0);
        Assert.Null(api.GetDawg(api.NumDawgs()));
        Assert.Equal(OcrEngineMode.OEM_DEFAULT, api.oem());
        TessBaseApi.ClearPersistentCache();

        Pix image = WhitePix(48, 32);
        api.SetImage(image);
        api.SetSourceResolution(300);
        Assert.Equal(300, api.GetSourceYResolution());
        Assert.NotNull(api.GetInputImage());
        Assert.Equal(image.Width, api.GetInputImage()!.Width);
        Assert.Equal(0.0f, api.GetGradient());
    }

    // baseapi_test.cc: TestMultipleTessInstanceVariables. Two instances keep their own variables.
    [Fact]
    public void MultipleInstanceVariables()
    {
        string? models = CorpusModels();
        if (models == null)
        {
            return;
        }
        string illegalName = "an_illegal_name";
        string[] langs = { "eng", "hin" };
        string intParamName = "tessedit_pageseg_mode";
        int[] intParam = { 1, 2 };
        string[] intParamStr = { "1", "2" };
        string boolParamName = "tessedit_ambigs_training";
        bool[] boolParam = { false, true };
        string[] boolParamStr = { "F", "T" };
        string strParamName = "tessedit_char_blacklist";
        string[] strParam = { "abc", "def" };
        string doubleParamName = "segment_penalty_dict_frequent_word";
        string[] doubleParamStr = { "0.01", "2" };
        double[] doubleParam = { 0.01, 2 };

        using var tess1 = new TessBaseApi();
        using var tess2 = new TessBaseApi();
        for (int i = 0; i < 2; ++i)
        {
            TessBaseApi api = i == 0 ? tess1 : tess2;
            api.Init(models, langs[i]);
            api.SetVariable(illegalName, "none");
            api.SetVariable(intParamName, intParamStr[i]);
            api.SetVariable(boolParamName, boolParamStr[i]);
            api.SetVariable(strParamName, strParam[i]);
            api.SetVariable(doubleParamName, doubleParamStr[i]);
        }
        for (int i = 0; i < 2; ++i)
        {
            TessBaseApi api = i == 0 ? tess1 : tess2;
            Assert.Null(api.GetStringVariable(illegalName));
            Assert.True(api.GetIntVariable(intParamName, out int intVar));
            Assert.Equal(intParam[i], intVar);
            Assert.True(api.GetBoolVariable(boolParamName, out bool boolVar));
            Assert.Equal(boolParam[i], boolVar);
            Assert.Equal(strParam[i], api.GetStringVariable(strParamName));
            Assert.True(api.GetDoubleVariable(doubleParamName, out double doubleVar));
            Assert.Equal(doubleParam[i], doubleVar);
        }
    }

    // baseapi_test.cc: TesseractTest.EmptyPageOutputConsistency. The page layout is the real one.
    [RealPageLayoutFact]
    public void EmptyPageOutputConsistency()
    {
        string? models = CorpusModels();
        if (models == null)
        {
            return;
        }
        using var api = new TessBaseApi();
        Assert.Equal(0, api.Init(models, "eng", OcrEngineMode.OEM_LSTM_ONLY));
        // Create a blank white image (no text to detect).
        api.SetImage(WhitePix(200, 200));
        Assert.Equal(0, api.Recognize());

        // All output formats should return non-null, even on an empty page.
        Assert.NotNull(api.GetUTF8Text());
        Assert.NotNull(api.GetTSVText(0));
    }

    // The variable access of one API object (the Init variables, SetVariable, the getters) without an image.
    [Fact]
    public void VariablesBeforeAndAfterInit()
    {
        string? models = CorpusModels();
        if (models == null)
        {
            return;
        }
        using var api = new TessBaseApi();
        Assert.Equal(PageSegMode.PSM_SINGLE_BLOCK, api.GetPageSegMode());
        Assert.Null(api.GetStringVariable("page_separator"));
        var variables = new List<KeyValuePair<string, string>>
        {
            new KeyValuePair<string, string>("lstm_choice_mode", "2"),
            new KeyValuePair<string, string>("tessedit_char_whitelist", "abc"),
        };
        Assert.Equal(0, api.Init(models, "eng", OcrEngineMode.OEM_LSTM_ONLY, null, variables));
        Assert.True(api.GetIntVariable("lstm_choice_mode", out int mode));
        Assert.Equal(2, mode);
        Assert.Equal("abc", api.GetStringVariable("tessedit_char_whitelist"));
        Assert.Equal("\u000c", api.GetStringVariable("page_separator"));
        api.SetPageSegMode(PageSegMode.PSM_RAW_LINE);
        Assert.Equal(PageSegMode.PSM_RAW_LINE, api.GetPageSegMode());
        Assert.True(api.GetIntVariable("tessedit_pageseg_mode", out int psm));
        Assert.Equal(13, psm);
        Assert.True(api.SetVariable("tessedit_pageseg_mode", "7"));
        Assert.Equal(PageSegMode.PSM_SINGLE_LINE, api.GetPageSegMode());
        Assert.False(api.SetVariable("no_such_parameter", "1"));
        Assert.True(api.GetVariableAsString("tessedit_char_whitelist", out string text));
        Assert.Equal("abc", text);
        Assert.False(api.GetVariableAsString("no_such_parameter", out string none));
        Assert.Equal(string.Empty, none);
        // Init again with the same arguments keeps the engine (and its variables); another language starts again.
        Assert.Equal(0, api.Init(models, "eng", OcrEngineMode.OEM_LSTM_ONLY, null, variables));
        Assert.Equal(PageSegMode.PSM_SINGLE_LINE, api.GetPageSegMode());
        Assert.Equal(0, api.Init(models, "deu", OcrEngineMode.OEM_LSTM_ONLY));
        Assert.Equal(PageSegMode.PSM_SINGLE_BLOCK, api.GetPageSegMode());
        Assert.Equal(-1, api.Init(models, "no_such_language", OcrEngineMode.OEM_LSTM_ONLY));
        api.End();
        Assert.Equal(PageSegMode.PSM_SINGLE_BLOCK, api.GetPageSegMode());
    }

    // The values of std::to_string(float): "%f" of the value as double, the exact value rounded half to even.
    [Theory]
    [InlineData(0.0f, "0.000000")]
    [InlineData(-0.0f, "-0.000000")]
    [InlineData(1.0f, "1.000000")]
    [InlineData(100.0f, "100.000000")]
    [InlineData(0.5f, "0.500000")]
    [InlineData(-96.5f, "-96.500000")]
    [InlineData(0.0078125f, "0.007812")]   // exact tie: round half to even (.NET would give 0.007813)
    [InlineData(0.0234375f, "0.023438")]   // exact tie: 0.0234375 -> even digit 8
    [InlineData(93.0078125f, "93.007812")]
    [InlineData(96.12345f, "96.123451")]   // 96.1234512329...
    [InlineData(1e-7f, "0.000000")]
    [InlineData(123456789.0f, "123456792.000000")]
    [InlineData(float.PositiveInfinity, "inf")]
    [InlineData(float.NegativeInfinity, "-inf")]
    public void StdStringFloat(float value, string expected)
    {
        Assert.Equal(expected, StdString.Float(value));
    }

    // A renderer for the tests of the base class.
    private sealed class MarkRenderer : TessResultRenderer
    {
        private readonly string mark_;

        internal MarkRenderer(string mark)
            : base("mem")
        {
            mark_ = mark;
        }

        internal MarkRenderer(string mark, Stream output, bool leaveOpen)
            : base(output, "mrk", leaveOpen)
        {
            mark_ = mark;
        }

        protected override bool BeginDocumentHandler()
        {
            AppendString("<" + mark_ + ":" + Title + ">");
            return true;
        }

        protected override bool AddImageHandler(TessBaseApi api)
        {
            AppendString("[" + mark_ + ImageNum + "]");
            return true;
        }

        protected override bool EndDocumentHandler()
        {
            AppendString("</" + mark_ + ">");
            return true;
        }
    }

    // renderer.cpp: the document life cycle and the list of renderers (insert).
    [Fact]
    public void RendererListAndLifeCycle()
    {
        var a = new MarkRenderer("a");
        var b = new MarkRenderer("b");
        var c = new MarkRenderer("c");
        a.Insert(b);
        a.Insert(c); // c goes after a and before b: the new one is put in front of the rest.
        Assert.Same(c, a.Next);
        Assert.Same(b, c.Next);
        Assert.Null(b.Next);
        Assert.Equal(-1, a.ImageNum);
        Assert.Equal("mem", a.FileExtension);

        using var api = new TessBaseApi();
        Assert.True(a.BeginDocument("T"));
        Assert.Equal("T", a.Title);
        Assert.True(a.AddImage(api));
        Assert.True(a.AddImage(api));
        Assert.Equal(1, a.ImageNum);
        Assert.Equal(1, b.ImageNum);
        Assert.True(a.EndDocument());
        Assert.Equal("<a:T>[a0][a1]</a>", a.GetOutput());
        Assert.Equal("<c:T>[c0][c1]</c>", c.GetOutput());
        Assert.Equal("<b:T>[b0][b1]</b>", b.GetOutput());
        // Starting again clears the image number (the output of memory renderers keeps growing, as a file would).
        Assert.True(a.BeginDocument("U"));
        Assert.Equal(-1, a.ImageNum);
        a.Dispose();
        Assert.Null(a.Next);
    }

    [Fact]
    public void RendererWritesToStreamAndFile()
    {
        var stream = new MemoryStream();
        using (var r = new MarkRenderer("s", stream, true))
        {
            using var api = new TessBaseApi();
            Assert.True(r.BeginDocument("X"));
            Assert.True(r.AddImage(api));
            Assert.True(r.EndDocument());
            Assert.Null(r.GetOutput());
        }
        Assert.Equal("<s:X>[s0]</s>", Encoding.UTF8.GetString(stream.ToArray()));

        string basePath = Path.Combine(Path.GetTempPath(), "tess-render-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var text = new TessTextRenderer(basePath))
            {
                Assert.True(text.Happy);
                Assert.Equal("txt", text.FileExtension);
            }
            Assert.True(File.Exists(basePath + ".txt"));
            // A path that cannot be created makes the renderer unhappy, and then it refuses the document.
            using var bad = new TessTsvRenderer(Path.Combine(basePath + "-no-such-dir", "x"));
            Assert.False(bad.Happy);
            Assert.False(bad.BeginDocument("t"));
        }
        finally
        {
            File.Delete(basePath + ".txt");
        }
    }

    [Fact]
    public void TsvRendererWritesTheHeaderAndFailsWithoutAnImage()
    {
        using var api = new TessBaseApi();
        using var tsv = new TessTsvRenderer();
        Assert.True(tsv.BeginDocument("t"));
        Assert.False(tsv.AddImage(api)); // no engine, no image: GetTSVText returns null
        Assert.True(tsv.EndDocument());
        Assert.Equal("level\tpage_num\tblock_num\tpar_num\tline_num\tword_num\tleft\ttop\twidth\theight\tconf\ttext\n",
                     tsv.GetOutput());
        using var text = new TessTextRenderer();
        Assert.True(text.BeginDocument("t"));
        Assert.False(text.AddImage(api));
        Assert.Equal(string.Empty, text.GetOutput());
    }
}
