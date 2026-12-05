// Ports of unittest/plumbing_dimensions_test.cc and unittest/plumbing_test.cc (Tesseract
// 5.5.5). The upstream tests serialize the fixtures with the Serialize functions of the
// layers, which the port does not have; NetworkWriter (NetworkTestHelper.cs) writes the same
// bytes. plumbing_test.cc drives TessBaseAPI::Init with a traineddata file that has only an
// "lstm" component; here the component goes through TessdataManager.LoadMemBuffer and
// LSTMRecognizer.Load, which is what Init does with it.
using System;
using System.Collections.Generic;
using Tesseract.CCUtil;
using Tesseract.Lstm;

namespace Tesseract.Tests.Lstm;

public sealed class PlumbingDimensionsTests
{
    // plumbing_dimensions_test.cc: SerializeChildren. The stack count and two Reconfig
    // children, as Plumbing::Serialize writes them after the network header.
    private static byte[] SerializeChildren((string Name, int Ni, int X, int Y) first, (string Name, int Ni, int X, int Y) second)
    {
        var w = new NetworkWriter();
        w.StackCount(2);
        w.Reconfig(first.Name, first.Ni, first.X, first.Y);
        w.Reconfig(second.Name, second.Ni, second.X, second.Y);
        return w.Data;
    }

    private static TFile Reader(byte[] data)
    {
        var reader = new TFile();
        Assert.True(reader.Open(data));
        return reader;
    }

    [Fact]
    public void RejectsSeriesDimensionMismatch()
    {
        var parent = new Series("series");
        byte[] data = SerializeChildren(("first", 2, 3, 1), ("second", 3, 1, 1));
        Assert.False(parent.DeSerialize(Reader(data)));
    }

    [Fact]
    public void RejectsParallelDimensionMismatch()
    {
        var parent = new Parallel("parallel", NetworkType.NT_PARALLEL);
        byte[] data = SerializeChildren(("first", 2, 1, 1), ("second", 3, 1, 1));
        Assert.False(parent.DeSerialize(Reader(data)));
    }

    [Fact]
    public void RejectsParallelOutputSumOverflow()
    {
        var parent = new Parallel("parallel", NetworkType.NT_PARALLEL);
        byte[] data = SerializeChildren(("first", 1, int.MaxValue, 1), ("second", 1, 1, 1));
        Assert.False(parent.DeSerialize(Reader(data)));
    }

    [Fact]
    public void AcceptsParallelOutputSumAtIntLimit()
    {
        var parent = new Parallel("parallel", NetworkType.NT_PARALLEL);
        byte[] data = SerializeChildren(("first", 1, int.MaxValue - 1, 1), ("second", 1, 1, 1));
        Assert.True(parent.DeSerialize(Reader(data)));
        Assert.Equal(1, parent.NumInputs());
        Assert.Equal(int.MaxValue, parent.NumOutputs());
        Assert.Equal(2, parent.Stack.Count);
    }

    [Fact]
    public void AcceptsMatchingSeriesDimensions()
    {
        var parent = new Series("series");
        byte[] data = SerializeChildren(("first", 2, 3, 1), ("second", 6, 2, 1));
        Assert.True(parent.DeSerialize(Reader(data)));
        Assert.Equal(2, parent.NumInputs());
        Assert.Equal(12, parent.NumOutputs());
        Assert.Equal(2, parent.Stack.Count);
    }

    [Fact]
    public void RoundTripsValidParallelLayers()
    {
        // Parallel("parallel", NT_PARALLEL) with Reconfig("first", 2, 3, 1) and
        // Reconfig("second", 2, 2, 1): ni 2, no 6 + 4.
        var original = new Parallel("parallel", NetworkType.NT_PARALLEL);
        original.AddToStack(new Reconfig("first", 2, 3, 1));
        original.AddToStack(new Reconfig("second", 2, 2, 1));
        var w = new NetworkWriter();
        w.NetworkHeader(NetworkType.NT_PARALLEL, "parallel", original.NumInputs(), original.NumOutputs());
        w.StackCount(2);
        w.Reconfig("first", 2, 3, 1);
        w.Reconfig("second", 2, 2, 1);
        TFile reader = Reader(w.Data);
        Network? restored = Network.CreateFromFile(reader);
        Assert.NotNull(restored);
        Assert.Equal(original.NumInputs(), restored!.NumInputs());
        Assert.Equal(original.NumOutputs(), restored.NumOutputs());
        Assert.Equal(0, reader.RemainingBytes);
        Assert.Equal(original.Spec(), restored.Spec());
    }

    // plumbing.cpp: AddToStack asserts that the dimensions match (ASSERT_HOST), which
    // the port reports as TessErrorException.
    [Fact]
    public void AddToStackRejectsMismatchedDimensions()
    {
        var series = new Series("series");
        series.AddToStack(new Reconfig("first", 2, 3, 1));
        Assert.Throws<TessErrorException>(() => series.AddToStack(new Reconfig("second", 3, 1, 1)));
        var parallel = new Parallel("parallel", NetworkType.NT_PARALLEL);
        parallel.AddToStack(new Reconfig("first", 2, 1, 1));
        Assert.Throws<TessErrorException>(() => parallel.AddToStack(new Reconfig("second", 3, 1, 1)));
    }
}

public sealed class PlumbingTests
{
    // plumbing_test.cc: kMinUnicharset.
    private const string MinUnicharset =
        "3\n" +
        "NULL 0 NULL 0\n" +
        "Joined 7 0,69,188,255,486,1218,0,30,486,1188 Latin 26 0 98 Joined\n" +
        "|Broken|0|1 f 0,69,186,255,892,2138,0,80,892,2058 Common 84 10 84 |Broken|0|1\n";

    // plumbing_test.cc: kSmallUnicharset.
    private const string SmallUnicharset =
        "2\n" +
        "NULL 0 NULL 0\n" +
        "a 1 0,255,0,255,0,0,0,0,0,0 Latin 2 0 2\n";

    // plumbing_test.cc: AppendInputNetwork.
    private static void AppendInputNetwork(NetworkWriter w)
    {
        w.RawNetworkHeader(NetworkType.NT_INPUT, 3);
        w.PutI32(1); // batch
        w.PutI32(1); // height
        w.PutI32(1); // width
        w.PutI32(1); // depth
        w.PutI32(0); // loss type
    }

    // plumbing_test.cc: MakePlumbingNetwork.
    private static byte[] MakePlumbingNetwork(NetworkType type, uint stackSize)
    {
        var w = new NetworkWriter();
        w.RawNetworkHeader(type);
        w.PutU32(stackSize); // Plumbing::DeSerialize reads this as uint32
        for (uint i = 0; i < stackSize; ++i)
        {
            AppendInputNetwork(w);
        }
        return w.Data;
    }

    // plumbing_test.cc: MakeInputNetwork.
    private static byte[] MakeInputNetwork()
    {
        var w = new NetworkWriter();
        AppendInputNetwork(w);
        return w.Data;
    }

    // plumbing_test.cc: MakeLstmComponent.
    internal static byte[] MakeLstmComponent(byte[] network, string unicharset)
    {
        var w = new NetworkWriter();
        w.PutBytes(network);
        w.PutRaw(unicharset); // unicharset (raw text, no recoder/unicharset components)
        w.PutString(""); // network_str_
        w.PutI32(0); // training_flags_
        w.PutI32(0); // training_iteration_
        w.PutI32(0); // sample_iteration_
        w.PutI32(0); // null_char_
        w.PutU32(0); // adam_beta_ (float 0.0)
        w.PutU32(0); // learning_rate_ (float 0.0)
        w.PutU32(0); // momentum_ (float 0.0)
        return w.Data;
    }

    // plumbing_test.cc: WriteCorruptTraineddata + TessBaseAPI::Init: a traineddata with
    // the given "lstm" component only, loaded by the recognizer.
    internal static bool LoadLstmComponent(byte[] lstm)
    {
        var components = new Dictionary<TessdataType, byte[]> { [TessdataType.TESSDATA_LSTM] = lstm };
        var manager = new TessdataManager();
        Assert.True(manager.LoadMemBuffer("eng.traineddata", NetworkWriter.Traineddata(components)));
        Assert.True(manager.IsLSTMAvailable());
        var recognizer = new LSTMRecognizer();
        return recognizer.Load(null, string.Empty, manager);
    }

    [Fact]
    public void RejectsEmptySeriesStack()
    {
        Assert.False(LoadLstmComponent(MakeLstmComponent(MakePlumbingNetwork(NetworkType.NT_SERIES, 0), MinUnicharset)));
    }

    [Fact]
    public void RejectsEmptyParallelStack()
    {
        Assert.False(LoadLstmComponent(MakeLstmComponent(MakePlumbingNetwork(NetworkType.NT_PARALLEL, 0), MinUnicharset)));
    }

    [Fact]
    public void RejectsEmptyReversedStack()
    {
        Assert.False(LoadLstmComponent(MakeLstmComponent(MakePlumbingNetwork(NetworkType.NT_XREVERSED, 0), MinUnicharset)));
    }

    [Fact]
    public void RejectsSingleNetworkSeries()
    {
        Assert.False(LoadLstmComponent(MakeLstmComponent(MakePlumbingNetwork(NetworkType.NT_SERIES, 1), MinUnicharset)));
    }

    [Fact]
    public void ToleratesUnicharsetWithoutSpecialCodes()
    {
        Assert.True(LoadLstmComponent(MakeLstmComponent(MakeInputNetwork(), SmallUnicharset)));
    }

    // The same component through LSTMRecognizer::DeSerialize without a manager: the
    // charsets are inline and the pass-through recoder covers the unicharset plus the
    // null code the small unicharset lacks.
    [Fact]
    public void DeSerializesInlineCharsets()
    {
        var fp = new TFile();
        Assert.True(fp.Open(MakeLstmComponent(MakeInputNetwork(), SmallUnicharset)));
        var recognizer = new LSTMRecognizer();
        Assert.True(recognizer.DeSerialize(null, fp));
        Assert.Equal(0, fp.RemainingBytes);
        Assert.Equal(3, recognizer.NumOutputs());
        Assert.Equal(2, recognizer.GetUnicharset().size());
        Assert.Equal(3, recognizer.GetRecoder().code_range());
        // LoadRecoder sets TF_COMPRESS_UNICHARSET once the pass-through recoder exists.
        Assert.True(recognizer.IsRecoding());
        Assert.Equal((int)TrainingFlags.TF_COMPRESS_UNICHARSET, recognizer.TrainingFlagsValue);
        Assert.False(recognizer.IsIntMode());
        Assert.Equal(0, recognizer.NullChar);
        Assert.Equal(LossType.LT_NONE, recognizer.OutputLossType());
        Assert.Equal(NetworkType.NT_INPUT, recognizer.GetNetworkObject().Type);
        Assert.Equal(1, ((Input)recognizer.GetNetworkObject()).CachedXScale);
    }
}
