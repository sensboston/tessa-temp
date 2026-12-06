// Tests that one loaded Network can be used by several threads at the same time (M5.5, step 1: the layers hold no
// state of a forward pass, the random numbers of Convolve come from the scratch space of the caller, and the kernels
// are fixed when the weights are loaded).
//
// Each thread does what LSTMRecognizer.RecognizeLine does for one line (the seed from sample_iteration_, the input
// tensor, Forward) with a scratch space and a random number generator of its own, on the Network that all threads
// share. The outputs must be bit-equal to the sequential run, and a deep hash of the network, the unicharset and the
// recoder must not change. Needs the corpus of tests/corpus.md (TESS_CORPUS_DIR); skipped without it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Leptonica;
using Tesseract.Arch;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Lstm;
using Xunit.Abstractions;

namespace Tesseract.Tests.Lstm;

[Collection("FloatSimd")]
public sealed class SharedNetworkTests
{
    private readonly ITestOutputHelper output;

    public SharedNetworkTests(ITestOutputHelper output)
    {
        this.output = output;
    }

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

    private static readonly (string Quality, string Lang, string Image)[] Cases =
    {
        ("fast", "eng", "blocks/HelloGoogle.tif"),
        ("fast", "eng", "blocks/trainingtimes.tif"),
        ("fast", "eng", "blocks/deslant.tif"),
        ("best", "eng", "blocks/HelloGoogle.tif"),
        ("best", "eng", "blocks/trainingtimes.tif"),
        ("fast", "ara", "blocks/arabic.tif"),
        ("fast", "hin", "blocks/devatest.png"),
        ("best", "hin", "blocks/raaj.tif"),
    };

    internal static LSTMRecognizer LoadRecognizer(string corpus, string quality, string lang, KernelSet? kernels = null)
    {
        string modelPath = Path.Combine(corpus, "models", "tessdata_" + quality, lang + ".traineddata");
        Assert.True(File.Exists(modelPath), "Missing corpus model " + modelPath);
        var manager = new TessdataManager();
        Assert.True(manager.Init(modelPath), "Could not initialize " + modelPath);
        var recognizer = new LSTMRecognizer();
        Assert.True(recognizer.Load(null, string.Empty, manager, kernels), "Could not load " + modelPath);
        return recognizer;
    }

    // What RecognizeLine does for one line, without the inversion pass; returns a hash of the outputs.
    internal static string ForwardLine(LSTMRecognizer recognizer, Network net, Pix source, NetworkScratch scratch, TRand rand)
    {
        var data = new ImageData(false, Pix.Clone(source));
        Pix pix = Input.PrepareLSTMInputs(data, net, net.XScaleFactor(), out _)!;
        var inputs = new NetworkIO { int_mode = recognizer.IntInput() };
        var outputs = new NetworkIO();
        rand.set_seed(unchecked((ulong)((long)recognizer.SampleIteration * 0x10000001L)));
        rand.IntRand();
        Input.PreparePixInput(net.InputShape(), pix, rand, inputs);
        net.Forward(false, inputs, null, scratch, outputs);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int t = 0; t < outputs.Width(); ++t)
        {
            if (outputs.int_mode)
            {
                hash.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(outputs.i(t)));
            }
            else
            {
                hash.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(outputs.f(t)));
            }
        }
        hash.AppendData(BitConverter.GetBytes(outputs.Width()));
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static string ModelHash(LSTMRecognizer recognizer)
    {
        return DeepHash.Of(recognizer.GetNetworkObject(), recognizer.GetUnicharset(), recognizer.GetRecoder());
    }

    [Fact]
    public async Task ConcurrentForwardOnSharedNetworkMatchesSequential()
    {
        string? corpus = Corpus();
        if (corpus == null)
        {
            return;
        }
        const int threads = 8;
        const int repeats = 6;
        foreach (IGrouping<(string Quality, string Lang), (string Quality, string Lang, string Image)> group in
                 Cases.GroupBy(c => (c.Quality, c.Lang)))
        {
            LSTMRecognizer recognizer = LoadRecognizer(corpus, group.Key.Quality, group.Key.Lang);
            Network net = recognizer.GetNetworkObject();
            string[] images = group.Select(c => c.Image).ToArray();
            Pix[] pixes = images.Select(i => Pix.Read(Path.Combine(corpus, i))).ToArray();
            var rand0 = new TRand();
            var scratch0 = new NetworkScratch { Randomizer = rand0 };
            string[] expected = pixes.Select(p => ForwardLine(recognizer, net, p, scratch0, rand0)).ToArray();
            string before = ModelHash(recognizer);

            var failures = new List<string>();
            using var start = new ManualResetEventSlim(false);
            Task[] tasks = Enumerable.Range(0, threads).Select(thread => Task.Factory.StartNew(() =>
            {
                var rand = new TRand();
                var scratch = new NetworkScratch { Randomizer = rand };
                // Every thread reads its own copies of the images.
                Pix[] mine = images.Select(i => Pix.Read(Path.Combine(corpus, i))).ToArray();
                start.Wait();
                for (int r = 0; r < repeats; ++r)
                {
                    for (int k = 0; k < mine.Length; ++k)
                    {
                        // Different threads walk the images in different order, so the same layer runs on different
                        // lines at the same time.
                        int index = (k + thread) % mine.Length;
                        string actual = ForwardLine(recognizer, net, mine[index], scratch, rand);
                        if (actual != expected[index])
                        {
                            lock (failures)
                            {
                                failures.Add(group.Key + " " + images[index] + " thread " + thread + " round " + r);
                            }
                        }
                    }
                }
            }, TaskCreationOptions.LongRunning)).ToArray();
            start.Set();
            await Task.WhenAll(tasks);
            Assert.Empty(failures);
            Assert.Equal(before, ModelHash(recognizer));
            output.WriteLine(group.Key + ": " + threads + " threads x " + repeats + " rounds x " + images.Length + " lines equal");
        }
    }

    // The first use of a freshly loaded network by several threads at once: lazily built parts (the float copy of int8
    // weights) are built while others read them. The reference comes from a second load, so the shared network is
    // untouched until the threads start together.
    [Fact]
    public async Task FirstConcurrentUseOfFreshNetworkMatchesReference()
    {
        string? corpus = Corpus();
        if (corpus == null)
        {
            return;
        }
        const int threads = 8;
        const int loads = 40;
        var failures = new List<string>();
        foreach ((string quality, string lang) in new[] { ("fast", "eng"), ("fast", "ara"), ("fast", "hin") })
        {
            string[] images = Cases.Where(c => c.Quality == quality && c.Lang == lang).Select(c => c.Image).ToArray();
            LSTMRecognizer reference = LoadRecognizer(corpus, quality, lang);
            var refRand = new TRand();
            var refScratch = new NetworkScratch { Randomizer = refRand };
            Pix[] refPix = images.Select(i => Pix.Read(Path.Combine(corpus, i))).ToArray();
            string[] expected = refPix.Select(p => ForwardLine(reference, reference.GetNetworkObject(), p, refScratch, refRand)).ToArray();
            for (int load = 0; load < loads; ++load)
            {
                LSTMRecognizer shared = LoadRecognizer(corpus, quality, lang);
                Network net = shared.GetNetworkObject();
                using var barrier = new Barrier(threads);
                Task[] tasks = Enumerable.Range(0, threads).Select(thread => Task.Factory.StartNew(() =>
                {
                    var rand = new TRand();
                    var scratch = new NetworkScratch { Randomizer = rand };
                    Pix[] mine = images.Select(i => Pix.Read(Path.Combine(corpus, i))).ToArray();
                    int index = thread % mine.Length;
                    barrier.SignalAndWait();
                    string actual = ForwardLine(shared, net, mine[index], scratch, rand);
                    if (actual != expected[index])
                    {
                        lock (failures)
                        {
                            failures.Add(quality + " " + lang + " load " + load + " thread " + thread);
                        }
                    }
                }, TaskCreationOptions.LongRunning)).ToArray();
                await Task.WhenAll(tasks);
            }
        }
        Assert.Empty(failures);
    }

    // The float copy of the int8 weights is built on first use. Many threads that use a fresh matrix at the same time
    // must all get the finished copy (a large matrix makes the build slow enough for the threads to meet).
    [Fact]
    public async Task FloatCopyOfInt8WeightsIsPublishedWhole()
    {
        const int no = 512;
        const int ni = 1024;
        const int threads = 8;
        const int matrices = 40;
        byte[] blob = WeightMatrixTestHelper.ConvertFloatBlobToInt(WeightMatrixTestHelper.MakeFloatWeightMatrix(no, ni + 1, 1.0f, new TRand()), no, ni + 1);
        var reference = new WeightMatrix();
        Assert.True(WeightMatrixTestHelper.DeserializeWeightMatrix(blob, reference));
        reference.InitFloatFromInt();
        var u = new float[ni];
        var rand = new TRand();
        for (int i = 0; i < ni; ++i)
        {
            u[i] = (float)rand.SignedRand(1.0);
        }
        var expected = new float[no];
        reference.MatrixDotVector(u, expected);
        var failures = new List<int>();
        for (int m = 0; m < matrices; ++m)
        {
            var shared = new WeightMatrix();
            Assert.True(WeightMatrixTestHelper.DeserializeWeightMatrix(blob, shared));
            using var barrier = new Barrier(threads);
            Task[] tasks = Enumerable.Range(0, threads).Select(thread => Task.Factory.StartNew(() =>
            {
                var actual = new float[no];
                barrier.SignalAndWait();
                try
                {
                    shared.MatrixDotVector(u, actual);
                    if (!actual.AsSpan().SequenceEqual(expected))
                    {
                        lock (failures)
                        {
                            failures.Add(m);
                        }
                    }
                }
                catch (Exception)
                {
                    lock (failures)
                    {
                        failures.Add(m);
                    }
                }
            }, TaskCreationOptions.LongRunning)).ToArray();
            await Task.WhenAll(tasks);
        }
        Assert.Empty(failures);
    }

    // Many networks that were loaded with different kernels run at the same time: each keeps its own selection.
    [Fact]
    public void NetworksWithDifferentKernelsDoNotInterfere()
    {
        string? corpus = Corpus();
        if (corpus == null)
        {
            return;
        }
        string[] methods = { "generic", "auto", "native" };
        var recognizers = new List<(string Method, LSTMRecognizer Recognizer, string[] Expected)>();
        Pix pix = Pix.Read(Path.Combine(corpus, "blocks/trainingtimes.tif"));
        foreach (string method in methods)
        {
            KernelSet kernels = KernelSet.Select(method);
            LSTMRecognizer recognizer = LoadRecognizer(corpus, "best", "eng", kernels);
            var rand = new TRand();
            string e = ForwardLine(recognizer, recognizer.GetNetworkObject(), pix, new NetworkScratch { Randomizer = rand }, rand);
            recognizers.Add((method, recognizer, new[] { e }));
        }
        var failures = new List<string>();
        System.Threading.Tasks.Parallel.ForEach(Enumerable.Range(0, 12), new ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
        {
            (string method, LSTMRecognizer recognizer, string[] expected) = recognizers[i % recognizers.Count];
            Pix mine = Pix.Read(Path.Combine(corpus, "blocks/trainingtimes.tif"));
            var rand = new TRand();
            var scratch = new NetworkScratch { Randomizer = rand };
            for (int r = 0; r < 4; ++r)
            {
                if (ForwardLine(recognizer, recognizer.GetNetworkObject(), mine, scratch, rand) != expected[0])
                {
                    lock (failures)
                    {
                        failures.Add(method);
                    }
                }
            }
        });
        Assert.Empty(failures);
    }

    // The kernels are fixed at load: changing the static selection afterwards (what SetVariable("dotproduct") plus
    // SimdDetect.Update did before) does not change a loaded network.
    [Fact]
    public void LoadedNetworkIgnoresLaterChangesOfTheStaticSelection()
    {
        string? corpus = Corpus();
        if (corpus == null)
        {
            return;
        }
        string savedMethod = SimdDetect.dotproduct;
        try
        {
            LSTMRecognizer recognizer = LoadRecognizer(corpus, "best", "eng", KernelSet.Select("generic"));
            Pix pix = Pix.Read(Path.Combine(corpus, "blocks/trainingtimes.tif"));
            var rand = new TRand();
            var scratch = new NetworkScratch { Randomizer = rand };
            string first = ForwardLine(recognizer, recognizer.GetNetworkObject(), pix, scratch, rand);
            foreach (string name in FloatSimdKernels.AvailableKernels.Select(k => k.Name).Concat(new[] { "generic" }))
            {
                SimdDetect.dotproduct = name;
                SimdDetect.Update();
                Assert.Equal(first, ForwardLine(recognizer, recognizer.GetNetworkObject(), pix, scratch, rand));
            }
        }
        finally
        {
            SimdDetect.dotproduct = "generic";
            SimdDetect.Update();
            SimdDetect.dotproduct = savedMethod;
            SimdDetect.Update();
        }
    }

    // TessBaseApi.Init chooses the kernels of the network it loads and leaves the process-wide fields alone.
    [Fact]
    public void InitDoesNotWriteTheStaticSelection()
    {
        string? corpus = Corpus();
        if (corpus == null)
        {
            return;
        }
        string savedMethod = SimdDetect.dotproduct;
        try
        {
            SimdDetect.dotproduct = "generic";
            SimdDetect.Update();
            string before = SimdDetect.dotproduct + "|" + SimdDetect.DotProduct.Method.Name + "|" + (IntSimdMatrix.intSimdMatrix?.name ?? "null");
            foreach (string value in new[] { "auto", "native", "generic", "no_such_kernel" })
            {
                using var api = new TessBaseApi();
                var variables = new[] { new KeyValuePair<string, string>("dotproduct", value) };
                Assert.Equal(0, api.Init(Path.Combine(corpus, "models", "tessdata_fast"), "eng", OcrEngineMode.OEM_LSTM_ONLY, null, variables));
                string after = SimdDetect.dotproduct + "|" + SimdDetect.DotProduct.Method.Name + "|" + (IntSimdMatrix.intSimdMatrix?.name ?? "null");
                Assert.Equal(before, after);
                Assert.True(api.GetStringVariable("dotproduct") != null);
                output.WriteLine(value + " -> dotproduct=" + api.GetStringVariable("dotproduct"));
            }
        }
        finally
        {
            SimdDetect.dotproduct = savedMethod;
            SimdDetect.Update();
        }
    }

    // The table of nameless fonts and the paragraph sentinels are static objects that recognition hands out: they must
    // be the same after recognitions (FontInfo is mutable, ParagraphModel has readonly fields only).
    [Fact]
    public void SharedStaticObjectsAreNotWrittenByRecognition()
    {
        string? corpus = Corpus();
        if (corpus == null)
        {
            return;
        }
        Type fontStyle = typeof(TessBaseApi).Assembly.GetType("Tesseract.CCMain.FontStyle")!;
        Type paragraphs = typeof(TessBaseApi).Assembly.GetType("Tesseract.CCMain.Paragraphs")!;
        string before = DeepHash.OfStatics(fontStyle) + DeepHash.OfStatics(paragraphs);
        using var api = new TessBaseApi();
        Assert.Equal(0, api.Init(Path.Combine(corpus, "models", "tessdata_fast"), "eng", OcrEngineMode.OEM_LSTM_ONLY, null,
                                 new[] { new KeyValuePair<string, string>("dotproduct", "generic") }));
        api.SetPageSegMode(PageSegMode.PSM_SINGLE_BLOCK);
        api.SetImage(Pix.Read(Path.Combine(corpus, "blocks/trainingtimes.tif")));
        Assert.Equal(0, api.Recognize());
        Assert.False(string.IsNullOrEmpty(api.GetUTF8Text()));
        Assert.Equal(before, DeepHash.OfStatics(fontStyle) + DeepHash.OfStatics(paragraphs));
    }
}
