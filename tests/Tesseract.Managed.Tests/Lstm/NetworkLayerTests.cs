// Unit tests of the layer classes built with their constructors (no file): the spec
// strings, the shapes and the scale factors of lstm/{input,convolve,maxpool,reconfig,dropout,
// fullyconnected,lstm,series,parallel,reversed}.h. The expected values are the ones the
// upstream classes print for the same networks in tests/native/network/graph.cpp
// (network-synthetic.txt), so these tests hold without the native reference files.
using System;
using Tesseract.CCUtil;
using Tesseract.Lstm;

namespace Tesseract.Tests.Lstm;

public sealed class NetworkLayerTests
{
    private static StaticShape Shape(int batch, int height, int width, int depth)
    {
        var shape = new StaticShape();
        shape.SetShape(batch, height, width, depth);
        return shape;
    }

    private static void AssertShape(StaticShape shape, int batch, int height, int width, int depth, LossType loss = LossType.LT_NONE)
    {
        Assert.Equal((batch, height, width, depth, loss), (shape.batch, shape.height, shape.width, shape.depth, shape.loss_type));
    }

    private static Network Lstm(int ni, int ns, int no, bool twoD, NetworkType type) => new LSTM("L", ni, ns, no, twoD, type);

    private static Network Fc(int ni, int no, NetworkType type) => new FullyConnected("F", ni, no, type);

    private static Plumbing Stack(Plumbing plumbing, params Network[] children)
    {
        foreach (Network child in children)
        {
            plumbing.AddToStack(child);
        }
        return plumbing;
    }

    private static Network Rev(string name, NetworkType type, Network child)
    {
        var reversed = new Reversed(name, type);
        reversed.AddToStack(child);
        return reversed;
    }

    [Fact]
    public void InputKeepsItsShape()
    {
        var input = new Input("I", Shape(1, 36, 0, 1));
        Assert.Equal(NetworkType.NT_INPUT, input.Type);
        Assert.Equal(36, input.NumInputs());
        Assert.Equal(1, input.NumOutputs());
        Assert.Equal("1,36,0,1", input.Spec());
        AssertShape(input.InputShape(), 1, 36, 0, 1);
        AssertShape(input.OutputShape(Shape(5, 5, 5, 5)), 1, 36, 0, 1);
        Assert.Equal(1, input.XScaleFactor());
        input.CacheXScaleFactor(3);
        Assert.Equal(3, input.CachedXScale);
        // A one-pixel-high input is a vector of depth values.
        var flat = new Input("I", Shape(1, 1, 0, 3));
        Assert.Equal(3, flat.NumInputs());
        Assert.Equal(3, flat.NumOutputs());
        Assert.Equal("1,1,0,3", flat.Spec());
        // Network::Network state after construction.
        Assert.True(input.IsTraining());
        Assert.True(input.NeedsToBackprop);
        Assert.Equal(0, input.NumWeights);
        Assert.Equal(0, input.Flags);
        Assert.Equal("I", input.Name);
        Assert.False(input.IsPlumbingType());
    }

    [Fact]
    public void ConvolveMaxpoolAndReconfigScaleTheShape()
    {
        var convolve = new Convolve("C", 3, 1, 1);
        Assert.Equal(27, convolve.NumOutputs());
        Assert.Equal("C3,3", convolve.Spec());
        AssertShape(convolve.OutputShape(Shape(1, 48, 0, 3)), 1, 48, 0, 27);
        Assert.Equal(1, convolve.XScaleFactor());
        var wide = new Convolve("C", 2, 2, 0);
        Assert.Equal(10, wide.NumOutputs());
        Assert.Equal("C1,5", wide.Spec());

        var maxpool = new Maxpool("M", 16, 3, 2);
        Assert.Equal(NetworkType.NT_MAXPOOL, maxpool.Type);
        Assert.Equal(16, maxpool.NumOutputs());
        Assert.Equal("Mp2,3", maxpool.Spec());
        AssertShape(maxpool.OutputShape(Shape(1, 48, 100, 16)), 1, 24, 33, 16);
        Assert.Equal(3, maxpool.XScaleFactor());

        var reconfig = new Reconfig("S", 4, 3, 2);
        Assert.Equal(24, reconfig.NumOutputs());
        Assert.Equal("S2,3", reconfig.Spec());
        AssertShape(reconfig.OutputShape(Shape(1, 48, 100, 4)), 1, 24, 33, 24);
        Assert.Equal(3, reconfig.XScaleFactor());
    }

    [Fact]
    public void DropoutSpecUsesPrintfG()
    {
        Assert.Equal("Do0.5", new Dropout("D", 8, 0.5f).Spec());
        Assert.Equal("Do0.1,1", new Dropout("D", 8, 0.1f, 1).Spec());
        Assert.Equal("Do0.333333,2", new Dropout("D", 8, 1.0f / 3.0f, 2).Spec());
        Assert.Equal("Do0", new Dropout("D", 8, 0.0f).Spec());
        Assert.Equal("Do1e-05", new Dropout("D", 8, 1e-5f).Spec());
        Assert.Equal("Do0.00012345,2", new Dropout("D", 8, 0.00012345f, 2).Spec());
        Assert.Equal("Do0.999999", new Dropout("D", 8, 0.999999f).Spec());
        var dropout = new Dropout("D", 8, 0.25f);
        Assert.Equal(8, dropout.NumOutputs());
        Assert.Equal(NetworkType.NT_DROPOUT, dropout.Type);
        AssertShape(dropout.OutputShape(Shape(1, 2, 3, 8)), 1, 2, 3, 8);
        // dropout.cpp: the constructor rejects an invalid rate or dimension.
        Assert.Throws<ArgumentException>(() => new Dropout("D", 8, 1.0f));
        Assert.Throws<ArgumentException>(() => new Dropout("D", 8, -0.5f));
        Assert.Throws<ArgumentException>(() => new Dropout("D", 8, float.NaN));
        Assert.Throws<ArgumentException>(() => new Dropout("D", 8, 0.5f, 3));
        Assert.True(Dropout.IsValid(0.0f, 2));
        Assert.False(Dropout.IsValid(1.0f, 0));
    }

    [Fact]
    public void FullyConnectedSpecAndLossFollowTheType()
    {
        foreach ((NetworkType type, string spec, LossType loss) in new[]
                 {
                     (NetworkType.NT_TANH, "Ft5", LossType.LT_NONE),
                     (NetworkType.NT_LOGISTIC, "Fs5", LossType.LT_LOGISTIC),
                     (NetworkType.NT_RELU, "Fr5", LossType.LT_NONE),
                     (NetworkType.NT_LINEAR, "Fl5", LossType.LT_NONE),
                     (NetworkType.NT_POSCLIP, "Fp5", LossType.LT_NONE),
                     (NetworkType.NT_SYMCLIP, "Fn5", LossType.LT_NONE),
                     (NetworkType.NT_SOFTMAX, "Fc5", LossType.LT_CTC),
                     (NetworkType.NT_SOFTMAX_NO_CTC, "Fm5", LossType.LT_SOFTMAX),
                 })
        {
            Network fc = Fc(4, 5, type);
            Assert.Equal(spec, fc.Spec());
            AssertShape(fc.OutputShape(Shape(1, 2, 3, 4)), 1, 2, 3, 5, loss);
            Assert.Equal(4, fc.NumInputs());
            Assert.Equal(5, fc.NumOutputs());
        }
        // fullyconnected.h: ChangeType commutes a softmax to another type.
        var changed = new FullyConnected("F", 4, 5, NetworkType.NT_SOFTMAX);
        changed.ChangeType(NetworkType.NT_TANH);
        Assert.Equal(NetworkType.NT_TANH, changed.Type);
        Assert.Equal("Ft5", changed.Spec());
    }

    [Fact]
    public void LstmSizesAndSpecsFollowTheType()
    {
        var lstm = (LSTM)Lstm(6, 4, 4, false, NetworkType.NT_LSTM);
        Assert.Equal("Lfx4", lstm.Spec());
        Assert.Equal((10, 4, 0, false), (lstm.Na, lstm.Ns, lstm.Nf, lstm.Is2D()));
        Assert.Null(lstm.Softmax);
        AssertShape(lstm.OutputShape(Shape(1, 1, 20, 6)), 1, 1, 20, 4);

        var summary = (LSTM)Lstm(6, 4, 4, false, NetworkType.NT_LSTM_SUMMARY);
        Assert.Equal("Lfxs4", summary.Spec());
        AssertShape(summary.OutputShape(Shape(1, 1, 20, 6)), 1, 1, 1, 4);

        var twoD = (LSTM)Lstm(6, 4, 4, true, NetworkType.NT_LSTM);
        Assert.Equal((14, true), (twoD.Na, twoD.Is2D()));

        var softmax = (LSTM)Lstm(6, 4, 7, false, NetworkType.NT_LSTM_SOFTMAX);
        Assert.Equal("LS4Fc7", softmax.Spec());
        Assert.Equal((17, 4, 7), (softmax.Na, softmax.Ns, softmax.Nf));
        Assert.NotNull(softmax.Softmax);
        Assert.Equal("LSTM Softmax", softmax.Softmax!.Name);
        AssertShape(softmax.OutputShape(Shape(1, 1, 20, 6)), 1, 1, 20, 7, LossType.LT_CTC);

        var encoded = (LSTM)Lstm(6, 4, 7, false, NetworkType.NT_LSTM_SOFTMAX_ENCODED);
        Assert.Equal("LE4Fc7", encoded.Spec());
        Assert.Equal((13, 3), (encoded.Na, encoded.Nf));
        var encodedPow2 = (LSTM)Lstm(6, 4, 8, false, NetworkType.NT_LSTM_SOFTMAX_ENCODED);
        Assert.Equal((13, 3), (encodedPow2.Na, encodedPow2.Nf));
        var encodedOne = (LSTM)Lstm(6, 4, 1, false, NetworkType.NT_LSTM_SOFTMAX_ENCODED);
        Assert.Equal(0, encodedOne.Nf);

        // lstm.cpp: ASSERT_HOST(no == ns) for a plain LSTM, and only the four LSTM types.
        Assert.Throws<TessErrorException>(() => Lstm(6, 4, 5, false, NetworkType.NT_LSTM));
        Assert.Throws<TessErrorException>(() => Lstm(6, 4, 4, false, NetworkType.NT_TANH));
    }

    [Fact]
    public void SeriesFoldsItsChildren()
    {
        Plumbing series = Stack(new Series("S"), new Input("I", Shape(1, 36, 0, 1)), new Convolve("C", 1, 1, 1),
                                new Maxpool("M", 9, 3, 3), Lstm(9, 4, 4, false, NetworkType.NT_LSTM), Fc(4, 5, NetworkType.NT_SOFTMAX));
        Assert.Equal(NetworkType.NT_SERIES, series.Type);
        Assert.True(series.IsPlumbingType());
        Assert.Equal(36, series.NumInputs());
        Assert.Equal(5, series.NumOutputs());
        Assert.Equal("[1,36,0,1C3,3Mp3,3Lfx4Fc5]", series.Spec());
        Assert.Equal(3, series.XScaleFactor());
        AssertShape(series.InputShape(), 1, 36, 0, 1);
        AssertShape(series.OutputShape(series.InputShape()), 1, 12, 0, 5, LossType.LT_CTC);
        Assert.Equal(5, series.Stack.Count);
        Assert.Empty(series.LearningRates.ToArray());
        // The x scale reaches the input through the series.
        series.CacheXScaleFactor(series.XScaleFactor());
        Assert.Equal(3, ((Input)series.Stack[0]).CachedXScale);

        Plumbing reconfigs = Stack(new Series("S"), new Reconfig("R", 2, 3, 1), new Reconfig("R", 6, 1, 2), Fc(12, 3, NetworkType.NT_TANH));
        Assert.Equal("[S1,3S2,1Ft3]", reconfigs.Spec());
        Assert.Equal(3, reconfigs.XScaleFactor());
        AssertShape(reconfigs.OutputShape(reconfigs.InputShape()), 0, 0, 0, 3);

        // plumbing.cpp: EnumerateLayers and GetLayer name the leaves ":0", ":1", ...
        var ids = new System.Collections.Generic.List<string>();
        series.EnumerateLayers(null, ids);
        Assert.Equal(new[] { ":0", ":1", ":2", ":3", ":4" }, ids);
        Assert.Same(series.Stack[2], series.GetLayer("2"));
        Assert.Null(series.GetLayer("5"));
        Assert.Null(series.GetLayer("-1"));
    }

    [Fact]
    public void ParallelSpecsFollowTheType()
    {
        Plumbing plain = Stack(new Parallel("P", NetworkType.NT_PARALLEL), Fc(4, 3, NetworkType.NT_TANH), Fc(4, 2, NetworkType.NT_RELU));
        Assert.Equal("Ft3Fr2)", plain.Spec());
        Assert.Equal(4, plain.NumInputs());
        Assert.Equal(5, plain.NumOutputs());
        AssertShape(plain.OutputShape(Shape(1, 2, 3, 4)), 1, 2, 3, 5);

        Plumbing replicated = Stack(new Parallel("R", NetworkType.NT_REPLICATED), new Convolve("C", 2, 1, 0), new Convolve("C", 2, 1, 0),
                                    new Convolve("C", 2, 1, 0));
        Assert.Equal("R3(C1,3)", replicated.Spec());
        Assert.Equal(18, replicated.NumOutputs());

        Plumbing rl = Stack(new Parallel("B", NetworkType.NT_PAR_RL_LSTM), Lstm(5, 3, 3, false, NetworkType.NT_LSTM),
                            Rev("Rx", NetworkType.NT_XREVERSED, Lstm(5, 3, 3, false, NetworkType.NT_LSTM)));
        Assert.Equal("Lbx3", rl.Spec());
        Plumbing rlSummary = Stack(new Parallel("B", NetworkType.NT_PAR_RL_LSTM), Lstm(5, 3, 3, false, NetworkType.NT_LSTM_SUMMARY),
                                   Rev("Rx", NetworkType.NT_XREVERSED, Lstm(5, 3, 3, false, NetworkType.NT_LSTM_SUMMARY)));
        Assert.Equal("Lbxs3", rlSummary.Spec());
        AssertShape(rlSummary.OutputShape(Shape(1, 1, 20, 5)), 1, 1, 1, 6);

        Plumbing ud = Stack(new Parallel("U", NetworkType.NT_PAR_UD_LSTM),
                            Rev("Txy", NetworkType.NT_XYTRANSPOSE, Lstm(5, 3, 3, false, NetworkType.NT_LSTM)),
                            Rev("Txy", NetworkType.NT_XYTRANSPOSE, Rev("Rx", NetworkType.NT_XREVERSED, Lstm(5, 3, 3, false, NetworkType.NT_LSTM))));
        Assert.Equal("TxyLfy3TxyRxLrx3)", ud.Spec());

        Plumbing twoD = Stack(new Parallel("2", NetworkType.NT_PAR_2D_LSTM), Lstm(5, 2, 2, true, NetworkType.NT_LSTM),
                              Rev("Rx", NetworkType.NT_XREVERSED, Lstm(5, 2, 2, true, NetworkType.NT_LSTM)),
                              Rev("Ry", NetworkType.NT_YREVERSED, Lstm(5, 2, 2, true, NetworkType.NT_LSTM)),
                              Rev("Ry", NetworkType.NT_YREVERSED, Rev("Rx", NetworkType.NT_XREVERSED, Lstm(5, 2, 2, true, NetworkType.NT_LSTM))));
        Assert.Equal("L2xy2", twoD.Spec());
        Assert.Equal(8, twoD.NumOutputs());
        // A parallel container scales x like its first child.
        Assert.Equal(1, twoD.XScaleFactor());
    }

    [Fact]
    public void ReversedRewritesTheLstmSpec()
    {
        Assert.Equal("RxLrx3", Rev("Rx", NetworkType.NT_XREVERSED, Lstm(5, 3, 3, false, NetworkType.NT_LSTM)).Spec());
        Assert.Equal("RyLrx3", Rev("Ry", NetworkType.NT_YREVERSED, Lstm(5, 3, 3, false, NetworkType.NT_LSTM)).Spec());
        Assert.Equal("TxyLfy3", Rev("Txy", NetworkType.NT_XYTRANSPOSE, Lstm(5, 3, 3, false, NetworkType.NT_LSTM)).Spec());
        Assert.Equal("TxyRxLrx3", Rev("Txy", NetworkType.NT_XYTRANSPOSE, Rev("Rx", NetworkType.NT_XREVERSED, Lstm(5, 3, 3, false, NetworkType.NT_LSTM))).Spec());
        Assert.Equal("RxLrxs3", Rev("Rx", NetworkType.NT_XREVERSED, Lstm(5, 3, 3, false, NetworkType.NT_LSTM_SUMMARY)).Spec());
        Assert.Equal("RxC3,3", Rev("Rx", NetworkType.NT_XREVERSED, new Convolve("C", 2, 1, 1)).Spec());
        Assert.Equal("Txy[Ft3Fr2]", Rev("Txy", NetworkType.NT_XYTRANSPOSE, Stack(new Series("S"), Fc(2, 3, NetworkType.NT_TANH), Fc(3, 2, NetworkType.NT_RELU))).Spec());

        // reversed.cpp: a transposition swaps width and height around the child.
        Network transposedSummary = Rev("Txy", NetworkType.NT_XYTRANSPOSE, Lstm(16, 6, 6, false, NetworkType.NT_LSTM_SUMMARY));
        AssertShape(transposedSummary.OutputShape(Shape(1, 12, 40, 16)), 1, 1, 40, 6);
        Network reversedSummary = Rev("Rx", NetworkType.NT_XREVERSED, Lstm(5, 3, 3, false, NetworkType.NT_LSTM_SUMMARY));
        AssertShape(reversedSummary.OutputShape(Shape(1, 12, 40, 5)), 1, 12, 1, 3);

        // reversed.cpp: SetNetwork replaces the child.
        var reversed = new Reversed("Rx", NetworkType.NT_XREVERSED);
        reversed.SetNetwork(new Convolve("C", 2, 1, 1));
        reversed.SetNetwork(new Convolve("C", 3, 0, 1));
        Assert.Equal(1, reversed.Stack.Count);
        Assert.Equal(3, reversed.NumInputs());
        Assert.Equal(9, reversed.NumOutputs());
        Assert.Equal("RxC3,1", reversed.Spec());
    }

    [Fact]
    public void VgslLikeNetworkHasTheUpstreamShape()
    {
        // tests/native/network/graph.cpp: vgsl_like.
        Plumbing net = Stack(new Series("S"), new Input("I", Shape(1, 36, 0, 1)), new Convolve("C", 1, 1, 1), Fc(9, 16, NetworkType.NT_TANH),
                             new Maxpool("M", 16, 3, 3),
                             Stack(new Parallel("B", NetworkType.NT_PAR_RL_LSTM), Lstm(16, 8, 8, false, NetworkType.NT_LSTM),
                                   Rev("Rx", NetworkType.NT_XREVERSED, Lstm(16, 8, 8, false, NetworkType.NT_LSTM))),
                             Rev("Txy", NetworkType.NT_XYTRANSPOSE, Lstm(16, 6, 6, false, NetworkType.NT_LSTM_SUMMARY)),
                             Lstm(6, 5, 5, false, NetworkType.NT_LSTM), Fc(5, 11, NetworkType.NT_SOFTMAX));
        Assert.Equal("[1,36,0,1C3,3Ft16Mp3,3Lbx8TxyLfys6Lfx5Fc11]", net.Spec());
        Assert.Equal(36, net.NumInputs());
        Assert.Equal(11, net.NumOutputs());
        Assert.Equal(3, net.XScaleFactor());
        AssertShape(net.OutputShape(net.InputShape()), 1, 1, 0, 11, LossType.LT_CTC);
        var ids = new System.Collections.Generic.List<string>();
        net.EnumerateLayers(null, ids);
        Assert.Equal(new[] { ":0", ":1", ":2", ":3", ":4:0", ":4:1:0", ":5:0", ":6", ":7" }, ids);
        Assert.Equal(NetworkType.NT_LSTM_SUMMARY, net.GetLayer("5:0")!.Type);
        Assert.Equal(NetworkType.NT_LSTM, net.GetLayer("4:1:0")!.Type);
    }

    [Fact]
    public void TrainingStateFollowsTheUpstreamTransitions()
    {
        // network.cpp: SetEnableTraining. TS_RE_ENABLE only from TS_TEMP_DISABLE,
        // TS_TEMP_DISABLE only from TS_ENABLED.
        var input = new Input("I", Shape(1, 1, 0, 3));
        Assert.True(input.IsTraining());
        input.SetEnableTraining(TrainingState.TS_TEMP_DISABLE);
        Assert.False(input.IsTraining());
        input.SetEnableTraining(TrainingState.TS_RE_ENABLE);
        Assert.True(input.IsTraining());
        input.SetEnableTraining(TrainingState.TS_DISABLED);
        Assert.False(input.IsTraining());
        input.SetEnableTraining(TrainingState.TS_RE_ENABLE);
        Assert.False(input.IsTraining());
        input.SetEnableTraining(TrainingState.TS_TEMP_DISABLE);
        Assert.False(input.IsTraining());
        input.SetEnableTraining(TrainingState.TS_ENABLED);
        Assert.True(input.IsTraining());

        // A container forwards the state and the flags to its children.
        Plumbing series = Stack(new Series("S"), Lstm(6, 4, 4, false, NetworkType.NT_LSTM), Fc(4, 5, NetworkType.NT_SOFTMAX));
        series.SetEnableTraining(TrainingState.TS_DISABLED);
        series.SetNetworkFlags((uint)NetworkFlags.NF_ADAM);
        foreach (Network child in series.Stack)
        {
            Assert.False(child.IsTraining());
            Assert.True(child.TestFlag(NetworkFlags.NF_ADAM));
            Assert.False(child.TestFlag(NetworkFlags.NF_LAYER_SPECIFIC_LR));
        }
        Assert.False(series.IsTraining());
        // Converting a recognizer back to a trainer needs the training deltas, which are
        // not ported.
        Assert.Throws<NotSupportedException>(() => series.SetEnableTraining(TrainingState.TS_ENABLED));

        // network.cpp: SetupNeedsBackprop. A layer with weights makes the layers before it
        // produce deltas; a series chains the flag, so a series without weights needs none.
        Plumbing noWeights = Stack(new Series("S"), new Convolve("C", 1, 1, 1), new Maxpool("M", 9, 3, 3));
        Assert.False(noWeights.SetupNeedsBackprop(false));
        Assert.False(noWeights.NeedsToBackprop);
        foreach (Network child in noWeights.Stack)
        {
            Assert.False(child.NeedsToBackprop);
        }
        var convolve = new Convolve("C", 1, 1, 1);
        Assert.True(convolve.SetupNeedsBackprop(true));
        Assert.True(convolve.NeedsToBackprop);
        // plumbing.cpp: a frozen (non-training) container never backprops.
        Plumbing frozen = Stack(new Parallel("P", NetworkType.NT_PARALLEL), Fc(4, 3, NetworkType.NT_TANH), Fc(4, 2, NetworkType.NT_RELU));
        frozen.SetEnableTraining(TrainingState.TS_DISABLED);
        Assert.False(frozen.SetupNeedsBackprop(true));
        Assert.False(frozen.NeedsToBackprop);
    }
}
