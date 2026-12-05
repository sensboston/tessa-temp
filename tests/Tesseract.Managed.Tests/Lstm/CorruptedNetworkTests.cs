// Port of unittest/lstm_nullchar_test.cc (Tesseract 5.5.5) and tests of the other load-time
// checks of the layer classes (convolve.cpp, reconfig.cpp, dropout.cpp, fullyconnected.cpp,
// lstm.cpp, plumbing.cpp, network.cpp DeSerialize): a corrupt model is rejected by
// Network::CreateFromFile or LSTMRecognizer::DeSerialize instead of being used later.
//
// The upstream null-char test patches the "lstm" component of eng.traineddata with
// TessdataManager::OverwriteEntry and SaveFile, then drives TessBaseAPI::Init. The port
// rebuilds the traineddata image with the patched component (NetworkWriter.Traineddata)
// and loads it with TessdataManager.LoadMemBuffer and LSTMRecognizer.Load.
using System;
using System.Collections.Generic;
using System.IO;
using Tesseract.CCUtil;
using Tesseract.Lstm;
using Xunit.Abstractions;

namespace Tesseract.Tests.Lstm;

public sealed class LstmNullCharTests
{
    private readonly ITestOutputHelper output;

    public LstmNullCharTests(ITestOutputHelper output) => this.output = output;

    // lstm_nullchar_test.cc: OpenFixture. The fixture is tessdata_fast/eng.traineddata of
    // the corpus; it stores the unicharset and the recoder in their own components, as the
    // offset computation of MakePatchedTraineddata requires.
    private TessdataManager? OpenFixture()
    {
        string? corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        if (string.IsNullOrWhiteSpace(corpus))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_CORPUS_DIR is required in CI.");
            output.WriteLine("Corpus is not available; checks are skipped locally.");
            return null;
        }
        string path = Path.Combine(corpus, "models", "tessdata_fast", "eng.traineddata");
        var manager = new TessdataManager();
        Assert.True(manager.Init(path), "Could not initialize " + path);
        Assert.True(manager.IsLSTMAvailable());
        Assert.False(manager.Swap, "eng.traineddata is not in the host byte order");
        Assert.True(manager.IsComponentAvailable(TessdataType.TESSDATA_LSTM_RECODER) &&
                    manager.IsComponentAvailable(TessdataType.TESSDATA_LSTM_UNICHARSET),
            "eng.traineddata stores the unicharset inline in the LSTM component");
        return manager;
    }

    private static byte[] ReadComponent(TessdataManager manager, TessdataType type)
    {
        var fp = new TFile();
        Assert.True(manager.GetComponent(type, fp));
        var bytes = new byte[fp.RemainingBytes];
        Assert.Equal(bytes.Length, fp.Read(bytes));
        return bytes;
    }

    // tessdatamanager.cpp: OverwriteEntry + SaveFile, as an in-memory image.
    private static byte[] WithComponent(TessdataManager manager, TessdataType type, byte[] replacement)
    {
        var components = new Dictionary<TessdataType, byte[]>();
        for (int i = 0; i < (int)TessdataType.TESSDATA_NUM_ENTRIES; ++i)
        {
            var t = (TessdataType)i;
            if (t == type)
            {
                components[t] = replacement;
            }
            else if (manager.IsComponentAvailable(t))
            {
                components[t] = ReadComponent(manager, t);
            }
        }
        return NetworkWriter.Traineddata(components);
    }

    // lstm_nullchar_test.cc: MakePatchedTraineddata. Replaces the null_char field of the
    // "lstm" component with the given value.
    private static byte[] MakePatchedTraineddata(TessdataManager manager, int patchedNullChar)
    {
        byte[] comp = ReadComponent(manager, TessdataType.TESSDATA_LSTM);
        // Parse the network to learn the softmax width, then position the reader exactly at
        // the null_char field (right after the network string and the three training
        // iteration scalars).
        var pf = new TFile();
        Assert.True(pf.Open(comp));
        Network? net = Network.CreateFromFile(pf);
        Assert.NotNull(net);
        int no = net!.NumOutputs();
        Assert.True(pf.DeSerialize(out string _) && pf.DeSerialize(out int _) && pf.DeSerialize(out int _) &&
                    pf.DeSerialize(out int _));
        int nullOff = comp.Length - pf.RemainingBytes;
        Assert.True(nullOff + 4 <= comp.Length);
        int currentNullChar = BitConverter.ToInt32(comp, nullOff);
        // Sanity: the untouched model must carry a valid null_char. This confirms the
        // offset computation rather than corrupting an unrelated field.
        Assert.True(currentNullChar >= 0 && currentNullChar < no);
        Assert.NotEqual(currentNullChar, patchedNullChar);
        BitConverter.GetBytes(patchedNullChar).CopyTo(comp, nullOff);
        return WithComponent(manager, TessdataType.TESSDATA_LSTM, comp);
    }

    private static bool Loads(byte[] traineddata)
    {
        var manager = new TessdataManager();
        Assert.True(manager.LoadMemBuffer("eng.traineddata", traineddata));
        var recognizer = new LSTMRecognizer();
        return recognizer.Load(null, string.Empty, manager);
    }

    // An oversized null_char must be rejected at load time.
    [Fact]
    public void RejectsOversizedNullChar()
    {
        TessdataManager? manager = OpenFixture();
        if (manager == null)
        {
            return;
        }
        Assert.False(Loads(MakePatchedTraineddata(manager, 0x40000000)));
    }

    // A negative null_char must be rejected at load time.
    [Fact]
    public void RejectsNegativeNullChar()
    {
        TessdataManager? manager = OpenFixture();
        if (manager == null)
        {
            return;
        }
        Assert.False(Loads(MakePatchedTraineddata(manager, -1)));
    }

    // A model with a valid null_char must still load: the range check in
    // LSTMRecognizer::DeSerialize must not reject legitimate models.
    [Fact]
    public void LoadsModelWithValidNullChar()
    {
        TessdataManager? manager = OpenFixture();
        if (manager == null)
        {
            return;
        }
        // Write the fixture out unchanged.
        byte[] image = WithComponent(manager, TessdataType.TESSDATA_LSTM, ReadComponent(manager, TessdataType.TESSDATA_LSTM));
        Assert.True(Loads(image));
    }
}

public sealed class CorruptedNetworkTests
{
    private static Network? Load(NetworkWriter w)
    {
        var fp = new TFile();
        Assert.True(fp.Open(w.Data));
        return Network.CreateFromFile(fp);
    }

    private static Network? LoadExactly(NetworkWriter w)
    {
        var fp = new TFile();
        Assert.True(fp.Open(w.Data));
        Network? network = Network.CreateFromFile(fp);
        Assert.Equal(0, fp.RemainingBytes);
        return network;
    }

    // network.cpp: CreateFromFile, getNetworkType.
    [Fact]
    public void RejectsUnknownAndUnsupportedTypes()
    {
        var unknown = new NetworkWriter();
        unknown.PutU8(0);
        unknown.PutString("Bogus");
        unknown.PutU8(0);
        unknown.PutU8(0);
        unknown.PutI32(0);
        unknown.PutI32(1);
        unknown.PutI32(1);
        unknown.PutI32(0);
        unknown.PutString("x");
        Assert.Null(Load(unknown));

        var tensorflow = new NetworkWriter();
        tensorflow.NetworkHeader(NetworkType.NT_TENSORFLOW, "tf", 1, 1);
        Assert.Null(Load(tensorflow));

        var empty = new NetworkWriter();
        Assert.Null(Load(empty));

        // The raw type byte of a pre-4.0 file is accepted for a known type.
        var raw = new NetworkWriter();
        raw.RawNetworkHeader(NetworkType.NT_INPUT, 3);
        raw.PutI32(1);
        raw.PutI32(1);
        raw.PutI32(1);
        raw.PutI32(3);
        raw.PutI32(0);
        Network? input = LoadExactly(raw);
        Assert.NotNull(input);
        Assert.Equal(NetworkType.NT_INPUT, input!.Type);
    }

    // network.cpp: CreateFromFile rejects negative dimensions.
    [Fact]
    public void RejectsNegativeLayerParameters()
    {
        foreach ((int ni, int no, int weights) in new[] { (-1, 1, 0), (1, -1, 0), (1, 1, -1) })
        {
            var w = new NetworkWriter();
            w.NetworkHeader(NetworkType.NT_CONVOLVE, "c", ni, no, weights);
            w.PutI32(1);
            w.PutI32(1);
            Assert.Null(Load(w));
        }
    }

    // convolve.cpp: DeSerialize rejects negative half sizes, ni <= 0 and an output count
    // that overflows int.
    [Fact]
    public void RejectsInvalidConvolveParameters()
    {
        foreach ((int ni, int hx, int hy) in new[] { (3, -1, 0), (3, 0, -1), (0, 1, 1), (3, 1 << 30, 1), (3, 1 << 15, 1 << 15), (1 << 20, 1 << 10, 1) })
        {
            var w = new NetworkWriter();
            w.NetworkHeader(NetworkType.NT_CONVOLVE, "c", ni, 0);
            w.PutI32(hx);
            w.PutI32(hy);
            Assert.Null(Load(w));
        }
        var ok = new NetworkWriter();
        ok.Convolve("c", 3, 1, 2);
        Network? convolve = LoadExactly(ok);
        Assert.NotNull(convolve);
        Assert.Equal(3 * 3 * 5, convolve!.NumOutputs());
        Assert.Equal("C5,3", convolve.Spec());
    }

    // reconfig.cpp: DeSerialize rejects scales <= 0, ni <= 0 and an overflowing output
    // count; maxpool.cpp keeps no == ni.
    [Fact]
    public void RejectsInvalidReconfigParameters()
    {
        foreach ((int ni, int xs, int ys) in new[] { (3, 0, 1), (3, 1, 0), (3, -2, 1), (0, 1, 1), (3, 1 << 30, 2), (1 << 20, 1 << 6, 1 << 6) })
        {
            foreach (NetworkType type in new[] { NetworkType.NT_RECONFIG, NetworkType.NT_MAXPOOL })
            {
                var w = new NetworkWriter();
                w.NetworkHeader(type, "r", ni, 0);
                w.PutI32(xs);
                w.PutI32(ys);
                Assert.Null(Load(w));
            }
        }
        var reconfig = new NetworkWriter();
        reconfig.Reconfig("r", 4, 3, 2);
        Network? r = LoadExactly(reconfig);
        Assert.NotNull(r);
        Assert.Equal(24, r!.NumOutputs());
        Assert.Equal("S2,3", r.Spec());
        Assert.Equal(3, r.XScaleFactor());
        var maxpool = new NetworkWriter();
        maxpool.Maxpool("m", 16, 3, 2);
        Network? m = LoadExactly(maxpool);
        Assert.NotNull(m);
        Assert.Equal(16, m!.NumOutputs());
        Assert.Equal("Mp2,3", m.Spec());
        Assert.Equal(3, m.XScaleFactor());
    }

    // dropout.cpp: DeSerialize rejects a rate outside [0, 1) (NaN included) and a
    // dimension above 2.
    [Fact]
    public void RejectsInvalidDropoutParameters()
    {
        foreach ((float rate, uint dim) in new[] { (1.0f, 0u), (1.5f, 0u), (-0.1f, 0u), (float.NaN, 0u), (0.5f, 3u), (0.5f, uint.MaxValue) })
        {
            var w = new NetworkWriter();
            w.Dropout("d", 8, rate, dim);
            Assert.Null(Load(w));
        }
        var ok = new NetworkWriter();
        ok.Dropout("d", 8, 0.25f, 2);
        Network? d = LoadExactly(ok);
        Assert.NotNull(d);
        Assert.Equal(8, d!.NumOutputs());
        Assert.Equal("Do0.25,2", d.Spec());
    }

    // fullyconnected.cpp: DeSerialize rejects a weight matrix that does not match the
    // declared no x (ni + 1).
    [Fact]
    public void RejectsFullyConnectedDimensionMismatch()
    {
        foreach ((int dim1, int dim2) in new[] { (4, 5), (5, 4), (6, 6), (5, 6) })
        {
            var w = new NetworkWriter();
            w.FullyConnected("f", 4, 5, NetworkType.NT_TANH, dim1, dim2);
            Assert.Null(Load(w));
        }
        var ok = new NetworkWriter();
        ok.FullyConnected("f", 4, 5, NetworkType.NT_TANH);
        Network? f = LoadExactly(ok);
        Assert.NotNull(f);
        Assert.Equal("Ft5", f!.Spec());
        Assert.Equal(5, ((FullyConnected)f).Weights.Dim1);
        Assert.Equal(5, ((FullyConnected)f).Weights.Dim2);
    }

    // lstm.cpp: DeSerialize of LSTM(name, 6, 4, 4, false, NT_LSTM): int32 na, then the
    // gates CI, GI, GF1, GO of [ns, na + 1] (GFS only in 2-D).
    private static NetworkWriter Lstm(int ni, int no, NetworkType type, int na, int gateDim1, int gateDim2, int gates = 4,
                                      bool softmax = false, int softmaxNi = -1, int softmaxNo = -1)
    {
        var w = new NetworkWriter();
        w.NetworkHeader(type, "L", ni, no);
        w.PutI32(na);
        for (int g = 0; g < gates; ++g)
        {
            w.FloatMatrix(gateDim1, gateDim2);
        }
        if (softmax)
        {
            w.FullyConnected("LSTM Softmax", softmaxNi < 0 ? no : softmaxNi, softmaxNo < 0 ? no : softmaxNo, NetworkType.NT_SOFTMAX);
        }
        return w;
    }

    [Fact]
    public void RejectsInconsistentLstmDimensions()
    {
        // na must equal ni + nf + ns (1-D) or ni + nf + 2 ns (2-D).
        Assert.Null(Load(Lstm(6, 4, NetworkType.NT_LSTM, 11, 4, 12)));
        // The gates must be [ns, na + 1].
        Assert.Null(Load(Lstm(6, 4, NetworkType.NT_LSTM, 10, 4, 10)));
        Assert.Null(Load(Lstm(6, 4, NetworkType.NT_LSTM, 10, 3, 11)));
        // A plain LSTM must have ns == no.
        Assert.Null(Load(Lstm(6, 5, NetworkType.NT_LSTM, 10, 4, 11)));
        Assert.Null(Load(Lstm(6, 5, NetworkType.NT_LSTM_SUMMARY, 10, 4, 11)));
        // A softmax LSTM needs its softmax layer, of [ns inputs, no outputs].
        Assert.Null(Load(Lstm(6, 7, NetworkType.NT_LSTM_SOFTMAX, 17, 4, 18)));
        Assert.Null(Load(Lstm(6, 7, NetworkType.NT_LSTM_SOFTMAX, 17, 4, 18, softmax: true, softmaxNi: 5)));
        Assert.Null(Load(Lstm(6, 7, NetworkType.NT_LSTM_SOFTMAX, 17, 4, 18, softmax: true, softmaxNo: 6)));

        // The consistent forms load and leave no bytes.
        Network? plain = LoadExactly(Lstm(6, 4, NetworkType.NT_LSTM, 10, 4, 11));
        Assert.NotNull(plain);
        Assert.Equal("Lfx4", plain!.Spec());
        Assert.False(((LSTM)plain).Is2D());
        Network? twoD = LoadExactly(Lstm(6, 4, NetworkType.NT_LSTM, 14, 4, 15, gates: 5));
        Assert.NotNull(twoD);
        Assert.True(((LSTM)twoD!).Is2D());
        Network? softmax = LoadExactly(Lstm(6, 7, NetworkType.NT_LSTM_SOFTMAX, 17, 4, 18, softmax: true, softmaxNi: 4));
        Assert.NotNull(softmax);
        Assert.Equal("LS4Fc7", softmax!.Spec());
        Assert.Equal(7, ((LSTM)softmax).Nf);
        // ceil_log2(7) == 3 feedback states for the encoded softmax.
        Network? encoded = LoadExactly(Lstm(6, 7, NetworkType.NT_LSTM_SOFTMAX_ENCODED, 13, 4, 14, softmax: true, softmaxNi: 4));
        Assert.NotNull(encoded);
        Assert.Equal("LE4Fc7", encoded!.Spec());
        Assert.Equal(3, ((LSTM)encoded).Nf);
        Network? encodedPow2 = LoadExactly(Lstm(6, 8, NetworkType.NT_LSTM_SOFTMAX_ENCODED, 13, 4, 14, softmax: true, softmaxNi: 4));
        Assert.NotNull(encodedPow2);
        Assert.Equal(3, ((LSTM)encodedPow2!).Nf);
    }

    // plumbing.cpp: DeSerialize rejects more than 10000 children and a missing
    // learning-rate vector when NF_LAYER_SPECIFIC_LR is set.
    [Fact]
    public void RejectsInvalidPlumbingStreams()
    {
        var huge = new NetworkWriter();
        huge.NetworkHeader(NetworkType.NT_SERIES, "s", 0, 0);
        huge.StackCount(10001);
        Assert.Null(Load(huge));

        var noRates = new NetworkWriter();
        noRates.NetworkHeader(NetworkType.NT_SERIES, "s", 2, 12, 0, (int)NetworkFlags.NF_LAYER_SPECIFIC_LR);
        noRates.StackCount(2);
        noRates.Reconfig("first", 2, 3, 1);
        noRates.Reconfig("second", 6, 2, 1);
        Assert.Null(Load(noRates));

        var rates = new NetworkWriter();
        rates.NetworkHeader(NetworkType.NT_SERIES, "s", 2, 12, 0, (int)NetworkFlags.NF_LAYER_SPECIFIC_LR);
        rates.StackCount(2);
        rates.Reconfig("first", 2, 3, 1);
        rates.Reconfig("second", 6, 2, 1);
        rates.PutU32(2);
        rates.PutF32(0.001f);
        rates.PutF32(0.0025f);
        Network? series = LoadExactly(rates);
        Assert.NotNull(series);
        var plumbing = (Plumbing)series!;
        Assert.Equal(2, plumbing.LearningRates.Length);
        Assert.Equal(0.001f, plumbing.LayerLearningRate("0"));
        Assert.Equal(0.0025f, plumbing.LayerLearningRate("1"));
        Assert.Equal(6, series.XScaleFactor());
        Assert.Equal("[S1,3S1,2]", series.Spec());
    }
}
