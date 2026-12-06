// M1.6 forward smoke tests for Tesseract 5.5.5 src/lstm layer implementations.
using Tesseract.CCUtil;
using Tesseract.Lstm;
using static Tesseract.Lstm.FlexDimensions;

namespace Tesseract.Tests.Lstm;

public sealed class NetworkForwardTests
{
    // networkio.cpp: Build a deterministic 2-D input with one value per pixel.
    private static NetworkIO MakeInput(int height = 4, int width = 4)
    {
        NetworkIO input = new NetworkIO();
        StrideMap map = new StrideMap();
        map.SetStride(new (int height, int width)[] { (height, width) });
        input.ResizeToMap(false, map, 1);
        for (int y = 0; y < height; ++y)
        {
            for (int x = 0; x < width; ++x)
            {
                input.f(y * width + x)[0] = y * width + x + 1;
            }
        }
        return input;
    }

    // networkio.cpp: Read one scalar activation.
    private static float At(NetworkIO io, int y, int x, int feature = 0)
    {
        return io.f(y * io.stride_map.Size(FD_WIDTH) + x)[feature];
    }

    // input.cpp: Input::Forward and dropout.cpp: Dropout::Forward.
    [Fact]
    public void InputAndDropoutCopyTheTensor()
    {
        NetworkIO input = MakeInput();
        NetworkScratch scratch = new NetworkScratch();
        NetworkIO output = new NetworkIO();
        new Input("input", 1, 1).Forward(false, input, null, scratch, output);
        Assert.Equal(input.Width(), output.Width());
        Assert.Equal(input.NumFeatures(), output.NumFeatures());
        for (int t = 0; t < input.Width(); ++t)
        {
            Assert.Equal(input.f(t)[0], output.f(t)[0]);
        }
        new Dropout("dropout", 1, 0.5f).Forward(false, input, null, scratch, output);
        for (int t = 0; t < input.Width(); ++t)
        {
            Assert.Equal(input.f(t)[0], output.f(t)[0]);
        }
    }

    // reconfig.cpp: Reconfig::Forward packs x groups, then y groups, then features.
    [Fact]
    public void ReconfigPacksTilesInUpstreamOrder()
    {
        NetworkIO input = MakeInput();
        NetworkIO output = new NetworkIO();
        new Reconfig("reconfig", 1, 2, 2).Forward(false, input, null, new NetworkScratch(), output);
        Assert.Equal(2, output.stride_map.Size(FD_WIDTH));
        Assert.Equal(2, output.stride_map.Size(FD_HEIGHT));
        Assert.Equal(4, output.NumFeatures());
        Assert.Equal(new float[] { 1, 5, 2, 6 }, output.f(0).ToArray());
        Assert.Equal(new float[] { 9, 13, 10, 14 }, output.f(2).ToArray());
    }

    // maxpool.cpp: Maxpool::Forward chooses component-wise maxima in each tile.
    [Fact]
    public void MaxpoolReducesEveryTile()
    {
        NetworkIO input = MakeInput();
        NetworkIO output = new NetworkIO();
        new Maxpool("pool", 1, 2, 2).Forward(false, input, null, new NetworkScratch(), output);
        Assert.Equal(6f, At(output, 0, 0));
        Assert.Equal(8f, At(output, 0, 1));
        Assert.Equal(14f, At(output, 1, 0));
        Assert.Equal(16f, At(output, 1, 1));
    }

    // convolve.cpp: Convolve::Forward keeps the center window at the corresponding input pixel.
    [Fact]
    public void ConvolveCopiesCenterWindowValues()
    {
        NetworkIO input = MakeInput();
        NetworkIO output = new NetworkIO();
        Convolve layer = new Convolve("convolve", 1, 1, 1);
        layer.Forward(false, input, null, new NetworkScratch { Randomizer = new Tesseract.CCUtil.TRand() }, output);
        Assert.Equal(9, output.NumFeatures());
        for (int t = 0; t < input.Width(); ++t)
        {
            Assert.Equal(input.f(t)[0], output.f(t)[4]);
        }
    }

    // fullyconnected.cpp: FullyConnected::Forward and ForwardTimeStep.
    [Theory]
    [InlineData(19)]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(21)]
    [InlineData(17)]
    [InlineData(18)]
    [InlineData(22)]
    [InlineData(23)]
    public void FullyConnectedAppliesActivation(int typeValue)
    {
        NetworkType type = (NetworkType)typeValue;
        NetworkWriter writer = new NetworkWriter();
        writer.FullyConnected("fc", 1, 2, type);
        TFile file = new TFile();
        Assert.True(file.Open(writer.Data));
        Network layer = Network.CreateFromFile(file)!;
        NetworkIO input = MakeInput();
        NetworkIO output = new NetworkIO();
        layer.Forward(false, input, null, new NetworkScratch { Randomizer = new Tesseract.CCUtil.TRand() }, output);
        if (type == NetworkType.NT_SOFTMAX || type == NetworkType.NT_SOFTMAX_NO_CTC ||
            type == NetworkType.NT_LOGISTIC)
        {
            Assert.Equal(0.5f, output.f(0)[0]);
            Assert.Equal(0.5f, output.f(0)[1]);
        }
        else
        {
            Assert.Equal(0f, output.f(0)[0]);
            Assert.Equal(0f, output.f(0)[1]);
        }
    }

    // reversed.cpp: Reversed::Forward supports all three spatial orderings.
    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    public void ReversedInputLayerRestoresSpatialOrder(int typeValue)
    {
        NetworkType type = (NetworkType)typeValue;
        NetworkIO input = MakeInput();
        Reversed reversed = new Reversed("reversed", type);
        reversed.SetNetwork(new Input("input", 1, 1));
        NetworkIO output = new NetworkIO();
        reversed.Forward(false, input, null, new NetworkScratch(), output);
        Assert.Equal(input.stride_map.Size(FD_WIDTH), output.stride_map.Size(FD_WIDTH));
        Assert.Equal(input.stride_map.Size(FD_HEIGHT), output.stride_map.Size(FD_HEIGHT));
        for (int t = 0; t < input.Width(); ++t)
        {
            Assert.Equal(input.f(t)[0], output.f(t)[0]);
        }
    }

    // series.cpp and parallel.cpp: plumbing forwards through child layers.
    [Fact]
    public void SeriesAndParallelForwardThroughDropoutChildren()
    {
        NetworkIO input = MakeInput();
        NetworkScratch scratch = new NetworkScratch();
        Series series = new Series("series");
        series.AddToStack(new Dropout("dropout1", 1, 0.1f));
        series.AddToStack(new Dropout("dropout2", 1, 0.2f));
        NetworkIO serialOutput = new NetworkIO();
        series.Forward(false, input, null, scratch, serialOutput);
        Assert.Equal(input.f(5)[0], serialOutput.f(5)[0]);

        Parallel parallel = new Parallel("parallel", NetworkType.NT_PARALLEL);
        parallel.AddToStack(new Dropout("dropout1", 1, 0.1f));
        parallel.AddToStack(new Dropout("dropout2", 1, 0.2f));
        NetworkIO parallelOutput = new NetworkIO();
        parallel.Forward(false, input, null, scratch, parallelOutput);
        Assert.Equal(input.f(5)[0], parallelOutput.f(5)[0]);
        Assert.Equal(input.f(5)[0], parallelOutput.f(5)[1]);
    }
}
