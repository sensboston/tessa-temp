// Tests of the SIMD float dot product kernels of Arch/FloatSimdKernels.cs (M6.2).
//
// The kernels are not bit-equal to DotProductGeneric (another order of the additions, FMA),
// so they are checked against an exact sum in double precision with the tolerance of
// docs/SIMD.md, and against the generic sum with twice that tolerance. The end to end tests
// run the tessdata_best models of the corpus with the generic path and with every kernel
// that runs on this machine: the text must be identical and every layer output must be
// within the stated tolerance.
//
// These tests change the process wide selection of the kernel (as the parameter dotproduct
// does), so they run in a collection that never runs in parallel with other tests.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Leptonica;
using Tesseract.Arch;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Lstm;
using Xunit.Abstractions;

namespace Tesseract.Tests.Arch;

[CollectionDefinition("FloatSimd", DisableParallelization = true)]
public sealed class FloatSimdCollection
{
}

[Collection("FloatSimd")]
public sealed class FloatSimdKernelTests : IDisposable
{
    private readonly ITestOutputHelper output;
    private readonly string savedDotProduct;

    public FloatSimdKernelTests(ITestOutputHelper output)
    {
        this.output = output;
        savedDotProduct = SimdDetect.dotproduct;
    }

    public void Dispose()
    {
        SimdDetect.dotproduct = "generic";
        SimdDetect.Update();
        SimdDetect.dotproduct = savedDotProduct;
        SimdDetect.Update();
    }

    private static void Select(string name)
    {
        SimdDetect.dotproduct = name;
        SimdDetect.Update();
    }

    // The relative bound of a recursive sum of n products, for the sum of the absolute values
    // of the products: n * 2^-24 (the unit roundoff of float is 2^-24), plus a few units for
    // the products and the reduction. Both the generic and a SIMD sum are within it of the
    // exact value, so two sums are within twice the bound of each other.
    private static double Bound(int n)
    {
        return (n + 8) * Math.Pow(2.0, -24);
    }

    private static void Fill(Random rnd, float[] a, int mode)
    {
        for (int i = 0; i < a.Length; ++i)
        {
            switch (mode)
            {
                case 0:
                    a[i] = (float)(rnd.NextDouble() * 2.0 - 1.0);
                    break;
                case 1:
                    // Weights like in a trained network: small, mostly around 0.
                    a[i] = (float)(0.1 * (rnd.NextDouble() + rnd.NextDouble() + rnd.NextDouble() - 1.5));
                    break;
                case 2:
                    // Large cancellation: big values of both signs.
                    a[i] = (float)((rnd.NextDouble() * 2.0 - 1.0) * (rnd.Next(2) == 0 ? 1000.0 : 0.001));
                    break;
                default:
                    a[i] = rnd.Next(2) == 0 ? 1.0f : -1.0f;
                    break;
            }
        }
    }

    private static (double Exact, double Abs) Exact(float[] u, float[] v)
    {
        double sum = 0.0;
        double abs = 0.0;
        for (int i = 0; i < u.Length; ++i)
        {
            double p = (double)u[i] * v[i];
            sum += p;
            abs += Math.Abs(p);
        }
        return (sum, abs);
    }

    // The kernels without the aliases (avx and avx2 are the same function).
    private static IEnumerable<FloatSimdKernels.Kernel> DistinctKernels()
    {
        var seen = new HashSet<string>();
        foreach (FloatSimdKernels.Kernel k in FloatSimdKernels.AvailableKernels)
        {
            if (seen.Add(k.Function.Method.Name))
            {
                yield return k;
            }
        }
    }

    private static IEnumerable<int> Sizes()
    {
        for (int n = 0; n <= 300; ++n)
        {
            yield return n;
        }
        yield return 431;
        yield return 432;
        yield return 513;
        yield return 1000;
        yield return 1031;
        yield return 4099;
    }

    [Fact]
    public void KernelsAreWithinTheToleranceOfTheExactSum()
    {
        var rnd = new Random(20261205);
        double worst = 0.0;
        int checks = 0;
        foreach (FloatSimdKernels.Kernel kernel in FloatSimdKernels.AvailableKernels)
        {
            foreach (int n in Sizes())
            {
                for (int mode = 0; mode < 4; ++mode)
                {
                    float[] u = new float[n];
                    float[] v = new float[n];
                    Fill(rnd, u, mode);
                    Fill(rnd, v, mode == 2 ? 0 : mode);
                    (double exact, double abs) = Exact(u, v);
                    double bound = Bound(n) * abs;
                    float simd = kernel.Function(u, v);
                    float generic = DotProduct.DotProductGeneric(u, v);
                    string where = kernel.Name + " n=" + n + " mode=" + mode;
                    Assert.True(Math.Abs(simd - exact) <= bound, where + ": simd " + simd + " exact " + exact + " bound " + bound);
                    Assert.True(Math.Abs(simd - generic) <= 2.0 * bound, where + ": simd " + simd + " generic " + generic);
                    if (abs > 0.0)
                    {
                        worst = Math.Max(worst, Math.Abs(simd - generic) / abs / Bound(n));
                    }
                    ++checks;
                }
            }
        }
        output.WriteLine(checks + " sums checked. Largest |simd - generic| as a part of the bound: " + worst.ToString("g3"));
    }

    [Fact]
    public void KernelsDoNotDependOnAlignmentAndAreRepeatable()
    {
        var rnd = new Random(7);
        float[] big = new float[1200];
        float[] big2 = new float[1200];
        Fill(rnd, big, 0);
        Fill(rnd, big2, 1);
        foreach (FloatSimdKernels.Kernel kernel in FloatSimdKernels.AvailableKernels)
        {
            foreach (int n in new[] { 1, 7, 8, 9, 31, 33, 100, 433, 1000 })
            {
                float[] u = big.AsSpan(0, n).ToArray();
                float[] v = big2.AsSpan(0, n).ToArray();
                float reference = kernel.Function(u, v);
                for (int offset = 1; offset < 4; ++offset)
                {
                    float shifted = kernel.Function(big.AsSpan(0, n), big2.AsSpan(0, n));
                    Assert.Equal(BitConverter.SingleToInt32Bits(reference), BitConverter.SingleToInt32Bits(shifted));
                    // The same values at another offset of a larger buffer.
                    float[] pu = new float[n + offset];
                    float[] pv = new float[n + offset];
                    Array.Copy(u, 0, pu, offset, n);
                    Array.Copy(v, 0, pv, offset, n);
                    float moved = kernel.Function(pu.AsSpan(offset, n), pv.AsSpan(offset, n));
                    Assert.Equal(BitConverter.SingleToInt32Bits(reference), BitConverter.SingleToInt32Bits(moved));
                }
            }
        }
    }

    [Fact]
    public void KernelsOfWholeVectorsOfOnesAreExact()
    {
        foreach (FloatSimdKernels.Kernel kernel in FloatSimdKernels.AvailableKernels)
        {
            foreach (int n in Sizes())
            {
                float[] u = Enumerable.Repeat(1.0f, n).ToArray();
                float[] v = Enumerable.Repeat(2.0f, n).ToArray();
                Assert.Equal(2.0f * n, kernel.Function(u, v));
            }
        }
    }

    [Fact]
    public void GenericParameterForcesTheGenericSum()
    {
        var rnd = new Random(11);
        float[] u = new float[433];
        float[] v = new float[433];
        Fill(rnd, u, 0);
        Fill(rnd, v, 1);
        foreach (string name in new[] { "generic", "native", "std::inner_product" })
        {
            Select(name);
            Assert.Equal(name, SimdDetect.dotproduct);
            Assert.Equal(BitConverter.SingleToInt32Bits(DotProduct.DotProductGeneric(u, v)),
                         BitConverter.SingleToInt32Bits(SimdDetect.DotProduct(u, v)));
        }
        Select("generic");
        Assert.Null(IntSimdMatrix.intSimdMatrix);
        // The rows of a matrix go through the same function.
        float[] w = new float[3 * 433];
        Fill(rnd, w, 1);
        float[] result = new float[3];
        SimdDetect.RowDotProducts(w, 433, 3, u, result);
        for (int i = 0; i < 3; ++i)
        {
            Assert.Equal(DotProduct.DotProductGeneric(w.AsSpan(i * 433, 433), u), result[i]);
        }
    }

    [Fact]
    public void NamedKernelsAreSelectedAndUnknownNamesFallBackToGeneric()
    {
        float[] u = new float[100];
        float[] v = new float[100];
        Fill(new Random(3), u, 0);
        Fill(new Random(4), v, 0);
        foreach (FloatSimdKernels.Kernel kernel in FloatSimdKernels.AvailableKernels)
        {
            Select(kernel.Name);
            Assert.Equal(kernel.Name, SimdDetect.dotproduct);
            Assert.Equal(BitConverter.SingleToInt32Bits(kernel.Function(u, v)),
                         BitConverter.SingleToInt32Bits(SimdDetect.DotProduct(u, v)));
        }
        Select("no_such_kernel");
        Assert.Equal("generic", SimdDetect.dotproduct);
        Assert.Equal(DotProduct.DotProductGeneric(u, v), SimdDetect.DotProduct(u, v));
    }

    [Fact]
    public void AutoSelectsTheBestKernelUnlessTheEnvironmentOverrides()
    {
        string? saved = Environment.GetEnvironmentVariable(FloatSimdKernels.OverrideVariable);
        try
        {
            Environment.SetEnvironmentVariable(FloatSimdKernels.OverrideVariable, null);
            Select("auto");
            FloatSimdKernels.Kernel? best = FloatSimdKernels.SelectBest();
            Assert.NotNull(best);
            Assert.Equal(best!.Name, SimdDetect.dotproduct);
            output.WriteLine("auto selects " + best.Name + "; available: " +
                             string.Join(", ", FloatSimdKernels.AvailableKernels.Select(k => k.Name)));
            Environment.SetEnvironmentVariable(FloatSimdKernels.OverrideVariable, "generic");
            Select("auto");
            Assert.Equal("generic", SimdDetect.dotproduct);
        }
        finally
        {
            Environment.SetEnvironmentVariable(FloatSimdKernels.OverrideVariable, saved);
        }
    }

    // ---- end to end with the tessdata_best models of the corpus ----------------------------------------

    private static string? Corpus()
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

    // (language, image) pairs: single lines and blocks of the corpus in the language of the model.
    private static readonly (string Lang, string Image)[] Cases =
    {
        ("eng", "blocks/HelloGoogle.tif"),
        ("eng", "blocks/trainingtimes.tif"),
        ("eng", "blocks/trainingital.tif"),
        ("eng", "blocks/deslant.tif"),
        ("eng", "blocks/viet.tif"),
        ("ara", "blocks/arabic.tif"),
        ("hin", "blocks/raaj.tif"),
        ("hin", "blocks/devatest.png"),
        ("deu", "pages/eurotext.tif"),
    };

    private static LSTMRecognizer LoadRecognizer(string corpus, string quality, string lang)
    {
        string modelPath = Path.Combine(corpus, "models", "tessdata_" + quality, lang + ".traineddata");
        Assert.True(File.Exists(modelPath), "Missing corpus model " + modelPath);
        var manager = new TessdataManager();
        Assert.True(manager.Init(modelPath), "Could not initialize " + modelPath);
        var recognizer = new LSTMRecognizer();
        Assert.True(recognizer.Load(null, string.Empty, manager), "Could not load " + modelPath);
        return recognizer;
    }

    private static float[] Flatten(NetworkIO io)
    {
        int width = io.Width();
        int features = io.NumFeatures();
        float[] values = new float[width * features];
        for (int t = 0; t < width; ++t)
        {
            if (io.int_mode)
            {
                for (int j = 0; j < features; ++j)
                {
                    values[t * features + j] = io.int_array[t][j];
                }
                continue;
            }
            ReadOnlySpan<float> row = io.f(t);
            for (int j = 0; j < features; ++j)
            {
                values[t * features + j] = row[j];
            }
        }
        return values;
    }

    // The walk of every node, like the forward pass of the trace tests: Series feed their
    // children one after the other, the other containers feed all children with the same input.
    private static NetworkIO Walk(Network net, NetworkIO input, string path, List<(string Path, float[] Values)> layers, TRand rand)
    {
        var actual = new NetworkIO();
        // The Convolve layers draw the padding from the randomizer: the same seed for every node.
        rand.set_seed(0x10000001UL);
        rand.IntRand();
        net.Forward(false, input, null, new NetworkScratch(), actual);
        layers.Add((path, Flatten(actual)));
        if (net is Plumbing plumbing)
        {
            NetworkIO childInput = input;
            if (net.Type == NetworkType.NT_XREVERSED || net.Type == NetworkType.NT_YREVERSED ||
                net.Type == NetworkType.NT_XYTRANSPOSE)
            {
                childInput = new NetworkIO();
                if (net.Type == NetworkType.NT_XREVERSED)
                {
                    childInput.CopyWithXReversal(input);
                }
                else if (net.Type == NetworkType.NT_YREVERSED)
                {
                    childInput.CopyWithYReversal(input);
                }
                else
                {
                    childInput.CopyWithXYTranspose(input);
                }
            }
            for (int i = 0; i < plumbing.Stack.Count; ++i)
            {
                NetworkIO childOutput = Walk(plumbing.Stack[i], childInput, path + "/" + i, layers, rand);
                if (net.Type == NetworkType.NT_SERIES)
                {
                    childInput = childOutput;
                }
            }
        }
        return actual;
    }

    private static NetworkIO Copy(NetworkIO source)
    {
        var copy = new NetworkIO();
        copy.ResizeToMap(source.int_mode, source.stride_map, source.NumFeatures());
        copy.CopyAll(source);
        return copy;
    }

    private static string TextOf(LSTMRecognizer recognizer, NetworkIO outputs)
    {
        var labels = new List<int>();
        var xcoords = new List<int>();
        recognizer.LabelsFromOutputs(outputs, labels, xcoords);
        return Encoding.UTF8.GetString(recognizer.DecodeLabels(labels));
    }

    // Pages that are cut into text lines for the line tests: language of the model and image.
    private static readonly (string Lang, string Image)[] Pages =
    {
        ("eng", "pages/phototest.tif"),
        ("deu", "pages/eurotext.tif"),
    };

    private const int LinesPerPage = 4;

    // Cuts a page into lines at the gaps of the horizontal projection (dark text on a light
    // background). Good enough to get real text lines for the tests, it is not a layout analysis.
    private static List<Pix> CutLines(Pix page)
    {
        Pix grey = page.ConvertTo8(false);
        int width = grey.Width;
        int height = grey.Height;
        var dark = new int[height];
        for (int y = 0; y < height; ++y)
        {
            int count = 0;
            for (int x = 0; x < width; x += 2)
            {
                grey.GetPixel(x, y, out uint v);
                if (v < 128)
                {
                    ++count;
                }
            }
            dark[y] = count;
        }
        var lines = new List<Pix>();
        int start = -1;
        int gap = 0;
        for (int y = 0; y <= height; ++y)
        {
            bool ink = y < height && dark[y] > 0;
            if (ink)
            {
                if (start < 0)
                {
                    start = y;
                }
                gap = 0;
            }
            else if (start >= 0)
            {
                ++gap;
                if (gap >= 3 || y == height)
                {
                    int end = y - gap;
                    if (end - start >= 8)
                    {
                        int top = Math.Max(0, start - 3);
                        int bottom = Math.Min(height, end + 4);
                        Pix? crop = grey.ClipRectangle(Box.Create(0, top, width, bottom - top), out _);
                        if (crop != null)
                        {
                            lines.Add(crop);
                        }
                    }
                    start = -1;
                    gap = 0;
                }
            }
        }
        return lines;
    }

    // The images of the end to end test: the single lines and blocks of the corpus and lines cut from pages.
    private static IEnumerable<(string Lang, string Image, Pix Pix)> Work(string corpus)
    {
        foreach ((string lang, string image) in Cases)
        {
            string imagePath = Path.Combine(corpus, image);
            Assert.True(File.Exists(imagePath), "Missing image " + imagePath);
            yield return (lang, image, Pix.Read(imagePath));
        }
        foreach ((string lang, string image) in Pages)
        {
            string imagePath = Path.Combine(corpus, image);
            Assert.True(File.Exists(imagePath), "Missing image " + imagePath);
            List<Pix> lines = CutLines(Pix.Read(imagePath));
            // Skip the first lines (page headers) when the page has enough of them.
            int first = Math.Min(2, Math.Max(0, lines.Count - LinesPerPage));
            for (int i = first; i < lines.Count && i < first + LinesPerPage; ++i)
            {
                yield return (lang, image + " line " + i, lines[i]);
            }
        }
    }

    // The tolerance of a layer output, absolute for values up to 1 and relative above. The
    // outputs of the LSTM layers are in [-1, 1] and the softmax outputs are in [0, 1].
    internal const double LayerTolerance = 1e-4;

    [Fact]
    public void BestModelsGiveTheSameTextAndLayerOutputsWithinTheTolerance()
    {
        string? corpus = Corpus();
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped.");
            return;
        }
        var recognizers = new Dictionary<string, LSTMRecognizer>();
        var rand = new TRand();
        double worstOverall = 0.0;
        int layersCompared = 0;
        int totalChars = 0;
        foreach ((string lang, string image, Pix pix) in Work(corpus))
        {
            if (!recognizers.TryGetValue(lang, out LSTMRecognizer? recognizer))
            {
                recognizer = LoadRecognizer(corpus, "best", lang);
                recognizers[lang] = recognizer;
            }
            var data = new ImageData(false, pix);

            // The input tensor of the network does not depend on the dot product.
            Select("generic");
            var inputs = new NetworkIO();
            Assert.True(recognizer.RecognizeLine(data, 0.0f, false, false, false, out _, inputs, new NetworkIO()));
            Network net = recognizer.GetNetworkObject();
            net.SetRandomizer(rand);
            var genericLayers = new List<(string Path, float[] Values)>();
            string genericText = TextOf(recognizer, Walk(net, Copy(inputs), "root", genericLayers, rand));
            if (recognizers.Count == 1 && genericLayers.Count > 0 && layersCompared == 0)
            {
                // The walk itself is repeatable with the generic sum (once is enough).
                var again = new List<(string Path, float[] Values)>();
                Walk(net, Copy(inputs), "root", again, rand);
                for (int i = 0; i < again.Count; ++i)
                {
                    Assert.True(again[i].Values.AsSpan().SequenceEqual(genericLayers[i].Values),
                                lang + " " + image + ": the generic walk differs at " + again[i].Path);
                }
            }

            foreach (FloatSimdKernels.Kernel kernel in DistinctKernels())
            {
                Select(kernel.Name);
                var layers = new List<(string Path, float[] Values)>();
                string text = TextOf(recognizer, Walk(net, Copy(inputs), "root", layers, rand));
                string label = lang + " " + image + " " + kernel.Name;
                Assert.Equal(genericText, text);
                Assert.Equal(genericLayers.Count, layers.Count);
                double worst = 0.0;
                for (int i = 0; i < layers.Count; ++i)
                {
                    float[] a = genericLayers[i].Values;
                    float[] b = layers[i].Values;
                    Assert.Equal(a.Length, b.Length);
                    for (int k = 0; k < a.Length; ++k)
                    {
                        double scale = Math.Max(1.0, Math.Abs((double)a[k]));
                        double diff = Math.Abs((double)a[k] - b[k]) / scale;
                        worst = Math.Max(worst, diff);
                        Assert.True(diff <= LayerTolerance,
                                    label + " layer " + layers[i].Path + " index " + k + ": " + b[k] + " instead of " + a[k]);
                    }
                    ++layersCompared;
                }
                worstOverall = Math.Max(worstOverall, worst);
                totalChars += genericText.Trim().Length;
                output.WriteLine(label + ": text equal (" + genericText.Trim().Length +
                                 " chars), " + layers.Count + " layer outputs, largest layer difference " + worst.ToString("g3"));
            }
        }
        Select("generic");
        output.WriteLine(totalChars + " characters of text compared, equal for every kernel.");
        output.WriteLine(layersCompared + " layer outputs compared; the largest difference is " + worstOverall.ToString("g3") +
                         " (tolerance " + LayerTolerance + ").");
    }

    [Fact]
    public void ApiTextOfBestModelsIsTheSameWithEveryKernel()
    {
        string? corpus = Corpus();
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped.");
            return;
        }
        string datapath = Path.Combine(corpus, "models", "tessdata_best");
        foreach ((string lang, string image) in Cases.Where(c => c.Image.StartsWith("blocks/", StringComparison.Ordinal)))
        {
            string? genericText = null;
            var names = new List<string> { "generic" };
            names.AddRange(FloatSimdKernels.AvailableKernels.Select(k => k.Name));
            names.Add("auto");
            foreach (string name in names)
            {
                using var api = new TessBaseApi();
                var variables = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("dotproduct", name) };
                Assert.Equal(0, api.Init(datapath, lang, OcrEngineMode.OEM_LSTM_ONLY, null, variables));
                api.SetPageSegMode(PageSegMode.PSM_RAW_LINE);
                api.SetImage(Pix.Read(Path.Combine(corpus, image)));
                Assert.Equal(0, api.Recognize());
                string text = api.GetUTF8Text() ?? string.Empty;
                if (genericText == null)
                {
                    genericText = text;
                }
                Assert.Equal(genericText, text);
                api.GetVariableAsString("dotproduct", out string used);
                output.WriteLine(lang + " " + image + " dotproduct=" + name + " (in use: " + used + "): text equal.");
            }
        }
    }

    // ---- the int8 kernels end to end with the tessdata_fast models --------------------------------------
    // The default of the test process is the generic path, so this is the test that runs the shaped weights
    // of the int8 kernels (M6.1) through the whole network. The int8 path must be exact: every layer output
    // and the text are bit-equal to the generic path.

    private sealed class IntRun
    {
        internal readonly List<string> Text = new List<string>();
        internal readonly List<float[]> Inputs = new List<float[]>();
        internal readonly List<float[]> Finals = new List<float[]>();
        internal readonly List<List<(string Path, float[] Values)>> Layers = new List<List<(string Path, float[] Values)>>();
    }

    private static IntRun RunInt(string corpus, List<(string Lang, string Image, Pix Pix)> work, IntSimdMatrix? kernel)
    {
        // Float sums are generic; the int kernel is set before the models are loaded, because the
        // weights are shaped (and the inputs rounded) when they are read.
        Select("generic");
        IntSimdMatrix.intSimdMatrix = kernel;
        var run = new IntRun();
        var recognizers = new Dictionary<string, LSTMRecognizer>();
        var rand = new TRand();
        foreach ((string lang, string image, Pix pix) in work)
        {
            if (!recognizers.TryGetValue(lang, out LSTMRecognizer? recognizer))
            {
                recognizer = LoadRecognizer(corpus, "fast", lang);
                recognizers[lang] = recognizer;
            }
            var data = new ImageData(false, pix);
            var inputs = new NetworkIO();
            var finals = new NetworkIO();
            Assert.True(recognizer.RecognizeLine(data, 0.0f, false, false, false, out _, inputs, finals), image);
            run.Inputs.Add(Flatten(inputs));
            run.Finals.Add(Flatten(finals));
            Network net = recognizer.GetNetworkObject();
            net.SetRandomizer(rand);
            var layers = new List<(string Path, float[] Values)>();
            run.Text.Add(TextOf(recognizer, Walk(net, Copy(inputs), "root", layers, rand)) + "|" + TextOf(recognizer, finals));
            run.Layers.Add(layers);
        }
        return run;
    }

    private static void AssertBitEqual(float[] expected, float[] actual, string label)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (int k = 0; k < expected.Length; ++k)
        {
            Assert.True(BitConverter.SingleToInt32Bits(expected[k]) == BitConverter.SingleToInt32Bits(actual[k]),
                        label + " index " + k + ": " + actual[k] + " instead of " + expected[k]);
        }
    }

    [Fact]
    public void FastModelsWithEveryInt8KernelAreBitEqualToGeneric()
    {
        string? corpus = Corpus();
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped.");
            return;
        }
        var work = Work(corpus).ToList();
        IntSimdMatrix? saved = IntSimdMatrix.intSimdMatrix;
        try
        {
            IntRun generic = RunInt(corpus, work, null);
            var kernels = new List<(string Name, IntSimdMatrix? Kernel)>();
            foreach (IntSimdMatrix k in IntSimdMatrix.AvailableKernels)
            {
                kernels.Add((k.name, k));
            }
            kernels.Add(("auto (" + (IntSimdMatrix.SelectBest()?.name ?? "generic") + ")", IntSimdMatrix.SelectBest()));
            foreach ((string name, IntSimdMatrix? kernel) in kernels)
            {
                IntRun run = RunInt(corpus, work, kernel);
                int layers = 0;
                for (int i = 0; i < work.Count; ++i)
                {
                    string label = "fast " + work[i].Lang + " " + work[i].Image + " int8 kernel " + name;
                    Assert.Equal(generic.Text[i], run.Text[i]);
                    AssertBitEqual(generic.Inputs[i], run.Inputs[i], label + " input");
                    AssertBitEqual(generic.Finals[i], run.Finals[i], label + " RecognizeLine output");
                    Assert.Equal(generic.Layers[i].Count, run.Layers[i].Count);
                    for (int l = 0; l < run.Layers[i].Count; ++l)
                    {
                        AssertBitEqual(generic.Layers[i][l].Values, run.Layers[i][l].Values, label + " layer " + run.Layers[i][l].Path);
                        ++layers;
                    }
                }
                output.WriteLine("int8 kernel " + name + ": " + work.Count + " images, " + layers +
                                 " layer outputs, text and all outputs bit-equal to generic.");
            }
        }
        finally
        {
            IntSimdMatrix.intSimdMatrix = saved;
        }
    }

    // ---- batched input part of the LSTM gates (M6.3) ----------------------------------------------------

    [Fact]
    public void FastModelsBatchedInt8LstmIsBitEqualToStepByStep()
    {
        string? corpus = Corpus();
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped.");
            return;
        }
        var work = Work(corpus).ToList();
        IntSimdMatrix? savedKernel = IntSimdMatrix.intSimdMatrix;
        bool savedBatch = LSTM.BatchInputs;
        try
        {
            foreach (IntSimdMatrix kernel in IntSimdMatrix.AvailableKernels)
            {
                LSTM.BatchInputs = false;
                long before = LSTM.BatchedForwardCount;
                IntRun stepByStep = RunInt(corpus, work, kernel);
                Assert.Equal(before, LSTM.BatchedForwardCount);
                LSTM.BatchInputs = true;
                IntRun batched = RunInt(corpus, work, kernel);
                Assert.True(LSTM.BatchedForwardCount > before, "the batched path did not run");
                int layers = 0;
                for (int i = 0; i < work.Count; ++i)
                {
                    string label = "fast " + work[i].Lang + " " + work[i].Image + " int8 kernel " + kernel.name;
                    Assert.Equal(stepByStep.Text[i], batched.Text[i]);
                    AssertBitEqual(stepByStep.Inputs[i], batched.Inputs[i], label + " input");
                    AssertBitEqual(stepByStep.Finals[i], batched.Finals[i], label + " RecognizeLine output");
                    Assert.Equal(stepByStep.Layers[i].Count, batched.Layers[i].Count);
                    for (int l = 0; l < batched.Layers[i].Count; ++l)
                    {
                        AssertBitEqual(stepByStep.Layers[i][l].Values, batched.Layers[i][l].Values, label + " layer " + batched.Layers[i][l].Path);
                        ++layers;
                    }
                }
                output.WriteLine("int8 kernel " + kernel.name + ": " + work.Count + " images, " + layers +
                                 " layer outputs, batched LSTM bit-equal to step by step.");
            }
        }
        finally
        {
            LSTM.BatchInputs = savedBatch;
            IntSimdMatrix.intSimdMatrix = savedKernel;
        }
    }

    [Fact]
    public void BestModelsBatchedFloatLstmIsWithinTheToleranceAndTextEqual()
    {
        string? corpus = Corpus();
        if (corpus == null)
        {
            output.WriteLine("TESS_CORPUS_DIR is not set; skipped.");
            return;
        }
        bool savedBatch = LSTM.BatchInputs;
        try
        {
            var recognizers = new Dictionary<string, LSTMRecognizer>();
            var rand = new TRand();
            double worstOverall = 0.0;
            int layersCompared = 0;
            foreach ((string lang, string image, Pix pix) in Work(corpus))
            {
                if (!recognizers.TryGetValue(lang, out LSTMRecognizer? recognizer))
                {
                    recognizer = LoadRecognizer(corpus, "best", lang);
                    recognizers[lang] = recognizer;
                }
                var data = new ImageData(false, pix);
                LSTM.BatchInputs = true;
                // The generic sum never uses the batched path.
                Select("generic");
                long before = LSTM.BatchedForwardCount;
                var inputs = new NetworkIO();
                Assert.True(recognizer.RecognizeLine(data, 0.0f, false, false, false, out _, inputs, new NetworkIO()));
                Assert.Equal(before, LSTM.BatchedForwardCount);
                Network net = recognizer.GetNetworkObject();
                net.SetRandomizer(rand);
                var genericLayers = new List<(string Path, float[] Values)>();
                string genericText = TextOf(recognizer, Walk(net, Copy(inputs), "root", genericLayers, rand));
                foreach (FloatSimdKernels.Kernel kernel in DistinctKernels())
                {
                    Select(kernel.Name);
                    before = LSTM.BatchedForwardCount;
                    var layers = new List<(string Path, float[] Values)>();
                    string text = TextOf(recognizer, Walk(net, Copy(inputs), "root", layers, rand));
                    Assert.True(LSTM.BatchedForwardCount > before, "the batched path did not run");
                    string label = lang + " " + image + " " + kernel.Name;
                    Assert.Equal(genericText, text);
                    Assert.Equal(genericLayers.Count, layers.Count);
                    for (int i = 0; i < layers.Count; ++i)
                    {
                        float[] a = genericLayers[i].Values;
                        float[] b = layers[i].Values;
                        Assert.Equal(a.Length, b.Length);
                        for (int k = 0; k < a.Length; ++k)
                        {
                            double scale = Math.Max(1.0, Math.Abs((double)a[k]));
                            double diff = Math.Abs((double)a[k] - b[k]) / scale;
                            worstOverall = Math.Max(worstOverall, diff);
                            Assert.True(diff <= LayerTolerance,
                                        label + " layer " + layers[i].Path + " index " + k + ": " + b[k] + " instead of " + a[k]);
                        }
                        ++layersCompared;
                    }
                }
            }
            output.WriteLine(layersCompared + " layer outputs of the batched float path compared, largest difference " +
                             worstOverall.ToString("g3") + " (tolerance " + LayerTolerance + "), text equal.");
        }
        finally
        {
            LSTM.BatchInputs = savedBatch;
            Select("generic");
        }
    }

    // The time of the LSTM layers and of RecognizeLine, step by step against batched (informational,
    // run with TESS_LSTM_BENCH=1). The kernels are the ones of "auto".
    [Fact]
    public void LstmBatchSpeed()
    {
        if (Environment.GetEnvironmentVariable("TESS_LSTM_BENCH") != "1")
        {
            return;
        }
        string? corpus = Corpus();
        if (corpus == null)
        {
            return;
        }
        bool savedBatch = LSTM.BatchInputs;
        IntSimdMatrix? savedKernel = IntSimdMatrix.intSimdMatrix;
        try
        {
            foreach (string quality in new[] { "fast", "best" })
            {
                foreach ((string lang, string image) in new[] { ("eng", "blocks/trainingtimes.tif"), ("eng", "blocks/deslant.tif"), ("ara", "blocks/arabic.tif"), ("hin", "blocks/devatest.png"), ("deu", "pages/eurotext.tif") })
                {
                    Select("auto");
                    LSTMRecognizer recognizer = LoadRecognizer(corpus, quality, lang);
                    Select("auto");
                    Pix pix = Pix.Read(Path.Combine(corpus, image));
                    if (image.StartsWith("pages/", StringComparison.Ordinal))
                    {
                        pix = CutLines(pix)[3];
                    }
                    var data = new ImageData(false, pix);
                    var line = new StringBuilder(quality + " " + lang + " " + image + " (" + SimdDetect.dotproduct + ", int8 " + (IntSimdMatrix.intSimdMatrix?.name ?? "generic") + "):");
                    foreach (bool batch in new[] { false, true })
                    {
                        LSTM.BatchInputs = batch;
                        for (int i = 0; i < 5; ++i)
                        {
                            recognizer.RecognizeLine(data, 0.0f, false, false, false, out _, new NetworkIO(), new NetworkIO());
                        }
                        double bestLine = double.MaxValue;
                        double bestLstm = double.MaxValue;
                        for (int round = 0; round < 7; ++round)
                        {
                            LSTM.ForwardTicks = 0;
                            var sw = Stopwatch.StartNew();
                            for (int i = 0; i < 5; ++i)
                            {
                                recognizer.RecognizeLine(data, 0.0f, false, false, false, out _, new NetworkIO(), new NetworkIO());
                            }
                            sw.Stop();
                            bestLine = Math.Min(bestLine, sw.Elapsed.TotalMilliseconds / 5);
                            bestLstm = Math.Min(bestLstm, LSTM.ForwardTicks * 1000.0 / Stopwatch.Frequency / 5);
                        }
                        line.Append("  " + (batch ? "batched" : "step") + " LSTM " + bestLstm.ToString("F2") + " ms, RecognizeLine " + bestLine.ToString("F2") + " ms;");
                    }
                    output.WriteLine(line.ToString());
                }
            }
        }
        finally
        {
            LSTM.BatchInputs = savedBatch;
            IntSimdMatrix.intSimdMatrix = savedKernel;
            Select("generic");
        }
    }

    // ---- speed (informational, run with TESS_SIMD_BENCH=1) ---------------------------------------------

    [Fact]
    public void Speed()
    {
        if (Environment.GetEnvironmentVariable("TESS_SIMD_BENCH") != "1")
        {
            return;
        }
        var rnd = new Random(1);
        foreach (int n in new[] { 48, 64, 96, 128, 256, 385, 432, 512, 1024 })
        {
            float[] u = new float[n];
            float[] v = new float[n];
            Fill(rnd, u, 0);
            Fill(rnd, v, 1);
            int reps = 20_000_000 / n;
            var line = new StringBuilder("n=" + n.ToString().PadLeft(5));
            var all = new List<(string Name, SimdDetect.DotProductFunction F)> { ("generic", DotProduct.DotProductGeneric) };
            all.AddRange(FloatSimdKernels.AvailableKernels.Select(k => (k.Name, k.Function)));
            foreach ((string name, SimdDetect.DotProductFunction f) in all)
            {
                float sink = 0;
                for (int i = 0; i < reps / 10; ++i)
                {
                    sink += f(u, v);
                }
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < reps; ++i)
                {
                    sink += f(u, v);
                }
                sw.Stop();
                GC.KeepAlive(sink);
                line.Append("  " + name + " " + (sw.Elapsed.TotalMilliseconds * 1e6 / reps).ToString("F1") + " ns");
            }
            output.WriteLine(line.ToString());
        }
        string? corpus = Corpus();
        if (corpus == null)
        {
            return;
        }
        foreach ((string lang, string image) in new[] { ("eng", "blocks/trainingtimes.tif"), ("eng", "blocks/deslant.tif"), ("hin", "blocks/devatest.png") })
        {
            LSTMRecognizer recognizer = LoadRecognizer(corpus, "best", lang);
            var data = new ImageData(false, Pix.Read(Path.Combine(corpus, image)));
            var line = new StringBuilder(lang + " " + image + " best, RecognizeLine:");
            var names = new List<string> { "generic" };
            names.AddRange(FloatSimdKernels.AvailableKernels.Select(k => k.Name));
            foreach (string name in names)
            {
                Select(name);
                for (int i = 0; i < 2; ++i)
                {
                    recognizer.RecognizeLine(data, 0.0f, false, false, false, out _, new NetworkIO(), new NetworkIO());
                }
                int reps = 10;
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < reps; ++i)
                {
                    recognizer.RecognizeLine(data, 0.0f, false, false, false, out _, new NetworkIO(), new NetworkIO());
                }
                sw.Stop();
                line.Append("  " + name + " " + (sw.Elapsed.TotalMilliseconds / reps).ToString("F1") + " ms");
            }
            output.WriteLine(line.ToString());
        }
        Select("generic");
    }
}
