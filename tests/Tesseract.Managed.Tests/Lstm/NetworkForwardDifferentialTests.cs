// Differential test of the M1.6 and M1.7 forward passes against the real upstream 5.5.5 classes.
// tests/native/network/forward.cpp builds networks with the upstream constructors (every
// layer type and activation, every LSTM type in 1-D and 2-D, Series, Parallel in all its
// forms, the three Reversed kinds, int8 and float weights), writes them with the upstream
// Serialize and runs the real Forward on random inputs. This test loads the same bytes with
// Network.CreateFromFile, runs the same walk (see the header of forward.cpp) and compares
// every tensor bit for bit: the header (mode, width, features, stride map extents) and
// every float by its bit pattern or every int8 value.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Tesseract.CCUtil;
using Tesseract.Lstm;
using static Tesseract.Lstm.FlexDimensions;
using Xunit.Abstractions;

namespace Tesseract.Tests.Lstm;

public sealed class NetworkForwardDifferentialTests
{
    private readonly ITestOutputHelper output;

    public NetworkForwardDifferentialTests(ITestOutputHelper output) => this.output = output;

    // One T line of the reference file.
    internal sealed class RecordedTensor
    {
        internal string Path = string.Empty;
        internal bool IsInt;
        internal int Width;
        internal int Features;
        internal int Batch;
        internal int Height;
        internal int StrideWidth;
        // Little endian values: 4 bytes per float, 1 per int8.
        internal byte[] Payload = Array.Empty<byte>();
    }

    internal static RecordedTensor ParseTensor(string line)
    {
        string[] f = line.Split(' ');
        Assert.Equal(9, f.Length);
        Assert.Equal("T", f[0]);
        var t = new RecordedTensor
        {
            Path = f[1],
            IsInt = f[2] == "int8",
            Width = int.Parse(f[3], CultureInfo.InvariantCulture),
            Features = int.Parse(f[4], CultureInfo.InvariantCulture),
            Batch = int.Parse(f[5], CultureInfo.InvariantCulture),
            Height = int.Parse(f[6], CultureInfo.InvariantCulture),
            StrideWidth = int.Parse(f[7], CultureInfo.InvariantCulture),
        };
        Assert.True(t.IsInt || f[2] == "float32", "Unknown mode " + f[2]);
        int size = t.IsInt ? 1 : 4;
        string hex = f[8];
        if (hex == "-")
        {
            hex = string.Empty;
        }
        Assert.Equal((long)t.Width * t.Features * size * 2, hex.Length);
        t.Payload = new byte[hex.Length / 2];
        if (t.IsInt)
        {
            for (int i = 0; i < t.Payload.Length; ++i)
            {
                t.Payload[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            }
        }
        else
        {
            // The hex text is the bit pattern, most significant digit first.
            for (int i = 0; i < t.Payload.Length / 4; ++i)
            {
                uint bits = Convert.ToUInt32(hex.Substring(i * 8, 8), 16);
                t.Payload[i * 4] = (byte)bits;
                t.Payload[i * 4 + 1] = (byte)(bits >> 8);
                t.Payload[i * 4 + 2] = (byte)(bits >> 16);
                t.Payload[i * 4 + 3] = (byte)(bits >> 24);
            }
        }
        return t;
    }

    // Builds the network input of a case: a NetworkIO with the given stride map ("map:HxW,HxW")
    // and the recorded values.
    internal static NetworkIO BuildInput(RecordedTensor tensor, string shape)
    {
        Assert.StartsWith("map:", shape);
        var dims = new List<(int height, int width)>();
        foreach (string image in shape.Substring(4).Split(','))
        {
            string[] hw = image.Split('x');
            dims.Add((int.Parse(hw[0], CultureInfo.InvariantCulture), int.Parse(hw[1], CultureInfo.InvariantCulture)));
        }
        return BuildIO(tensor, dims.ToArray());
    }

    internal static NetworkIO BuildIO(RecordedTensor tensor, (int height, int width)[] dims)
    {
        var map = new StrideMap();
        map.SetStride(dims);
        Assert.Equal(tensor.Width, map.Width());
        var io = new NetworkIO();
        io.ResizeToMap(tensor.IsInt, map, tensor.Features);
        for (int t = 0; t < tensor.Width; ++t)
        {
            for (int j = 0; j < tensor.Features; ++j)
            {
                if (tensor.IsInt)
                {
                    io.int_array[t][j] = unchecked((sbyte)tensor.Payload[t * tensor.Features + j]);
                }
                else
                {
                    int at = (t * tensor.Features + j) * 4;
                    io.f(t)[j] = BitConverter.Int32BitsToSingle(BitConverter.ToInt32(tensor.Payload, at));
                }
            }
        }
        return io;
    }

    // Compares a tensor with the recorded one, bit for bit. Returns a description of the first
    // difference, or null.
    internal static string? Difference(NetworkIO actual, RecordedTensor expected)
    {
        if (actual.int_mode != expected.IsInt)
        {
            return "mode " + (actual.int_mode ? "int8" : "float32") + " instead of " + (expected.IsInt ? "int8" : "float32");
        }
        if (actual.Width() != expected.Width || actual.NumFeatures() != expected.Features)
        {
            return "size " + actual.Width() + "x" + actual.NumFeatures() + " instead of " + expected.Width + "x" +
                   expected.Features;
        }
        int batch = actual.stride_map.Size(FD_BATCH);
        int height = actual.stride_map.Size(FD_HEIGHT);
        int width = actual.stride_map.Size(FD_WIDTH);
        if (batch != expected.Batch || height != expected.Height || width != expected.StrideWidth)
        {
            return "stride map " + batch + "," + height + "," + width + " instead of " + expected.Batch + "," +
                   expected.Height + "," + expected.StrideWidth;
        }
        for (int t = 0; t < expected.Width; ++t)
        {
            for (int j = 0; j < expected.Features; ++j)
            {
                if (expected.IsInt)
                {
                    sbyte want = unchecked((sbyte)expected.Payload[t * expected.Features + j]);
                    sbyte got = actual.int_array[t][j];
                    if (got != want)
                    {
                        return "t=" + t + " feature=" + j + " int8 " + got + " instead of " + want;
                    }
                }
                else
                {
                    int want = BitConverter.ToInt32(expected.Payload, (t * expected.Features + j) * 4);
                    float value = actual.f(t)[j];
                    int got = BitConverter.SingleToInt32Bits(value);
                    if (got != want)
                    {
                        return "t=" + t + " feature=" + j + " bits 0x" + got.ToString("x8", CultureInfo.InvariantCulture) +
                               " instead of 0x" + want.ToString("x8", CultureInfo.InvariantCulture) + " (" +
                               value.ToString("R", CultureInfo.InvariantCulture) + ")";
                    }
                }
            }
        }
        return null;
    }

    // reversed.cpp: Reversed::ReverseData, which is private: the input of the child of a Reversed.
    internal static void ReverseData(NetworkType type, NetworkIO src, NetworkIO dest)
    {
        if (type == NetworkType.NT_XREVERSED)
        {
            dest.CopyWithXReversal(src);
        }
        else if (type == NetworkType.NT_YREVERSED)
        {
            dest.CopyWithYReversal(src);
        }
        else
        {
            dest.CopyWithXYTranspose(src);
        }
    }

    private sealed class CaseRun
    {
        internal readonly NetworkScratch Scratch = new NetworkScratch();
        internal readonly Queue<RecordedTensor> Expected = new Queue<RecordedTensor>();
        internal readonly List<string> Failures = new List<string>();
        internal int Compared;
        internal string Label = string.Empty;
    }

    // The walk of Run in forward.cpp.
    private static void Run(CaseRun run, Network net, string path, NetworkIO input, NetworkIO output)
    {
        net.Forward(false, input, null, run.Scratch, output);
        Check(run, path, output);
        if (net is not Plumbing plumbing)
        {
            return;
        }
        if (net.Type == NetworkType.NT_SERIES)
        {
            NetworkIO current = input;
            for (int i = 0; i < plumbing.Stack.Count; ++i)
            {
                var next = new NetworkIO();
                Run(run, plumbing.Stack[i], path + "/" + i, current, next);
                current = next;
            }
        }
        else if (net.Type == NetworkType.NT_XREVERSED || net.Type == NetworkType.NT_YREVERSED ||
                 net.Type == NetworkType.NT_XYTRANSPOSE)
        {
            var reversed = new NetworkIO();
            ReverseData(net.Type, input, reversed);
            Run(run, plumbing.Stack[0], path + "/0", reversed, new NetworkIO());
        }
        else
        {
            for (int i = 0; i < plumbing.Stack.Count; ++i)
            {
                Run(run, plumbing.Stack[i], path + "/" + i, input, new NetworkIO());
            }
        }
    }

    private static void Check(CaseRun run, string path, NetworkIO actual)
    {
        if (run.Expected.Count == 0)
        {
            run.Failures.Add(run.Label + " " + path + ": no recorded tensor left");
            return;
        }
        RecordedTensor expected = run.Expected.Dequeue();
        if (expected.Path != path)
        {
            run.Failures.Add(run.Label + " " + path + ": the reference has " + expected.Path);
            return;
        }
        ++run.Compared;
        string? difference = Difference(actual, expected);
        if (difference != null)
        {
            run.Failures.Add(run.Label + " " + path + ": " + difference);
        }
    }

    // forward.cpp: every layer type and activation, with int8 and float weights, on 2-D, ragged
    // and 1-D inputs, float and int8 inputs.
    [Fact]
    public void SyntheticNetworksMatchNativeForward()
    {
        string? referenceDir = Environment.GetEnvironmentVariable("TESS_NETWORK_FORWARD_REFERENCE");
        if (string.IsNullOrWhiteSpace(referenceDir))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_NETWORK_FORWARD_REFERENCE is required in CI.");
            output.WriteLine("Network forward reference is not available; checks are skipped locally.");
            return;
        }
        string referencePath = Path.Combine(referenceDir, "forward-synthetic.txt");
        Assert.True(File.Exists(referencePath), "Missing " + referencePath);

        var failures = new List<string>();
        int networks = 0;
        int cases = 0;
        int tensors = 0;
        int recorded = 0;
        Network? network = null;
        string netName = string.Empty;
        CaseRun? run = null;
        NetworkIO? input = null;
        TRand randomizer = new TRand();
        ulong seed = 0;
        string caseShape = string.Empty;
        int caseCount = 0;
        int lstmNetworks = 0;
        int lstmTensors = 0;
        foreach (string line in File.ReadLines(referencePath))
        {
            string[] f = line.Split(' ', 3);
            switch (f[0])
            {
                case "NET":
                {
                    string[] fields = line.Split(' ');
                    netName = fields[1];
                    byte[] data = File.ReadAllBytes(Path.Combine(referenceDir, fields[2]));
                    Assert.Equal(int.Parse(fields[3], CultureInfo.InvariantCulture), data.Length);
                    var fp = new TFile();
                    Assert.True(fp.Open(data));
                    network = Network.CreateFromFile(fp);
                    Assert.NotNull(network);
                    Assert.Equal(0, fp.RemainingBytes);
                    caseCount = 0;
                    ++networks;
                    if (netName.Contains("lstm", StringComparison.Ordinal))
                    {
                        ++lstmNetworks;
                    }
                    break;
                }
                case "CASE":
                {
                    string[] fields = line.Split(' ');
                    run = new CaseRun
                    {
                        Label = netName + " case " + fields[1] + " (" + fields[5] + ", int input " + fields[2] +
                                ", scale " + fields[6] + ")",
                    };
                    run.Scratch.int_mode = fields[3] == "1";
                    run.Scratch.Randomizer = randomizer;
                    seed = ulong.Parse(fields[4], CultureInfo.InvariantCulture);
                    input = null;
                    caseShape = fields[5];
                    break;
                }
                case "T":
                {
                    RecordedTensor tensor = ParseTensor(line);
                    if (tensor.Path == "input")
                    {
                        input = BuildInput(tensor, caseShape);
                    }
                    else
                    {
                        run!.Expected.Enqueue(tensor);
                        ++recorded;
                    }
                    break;
                }
                case "ENDCASE":
                {
                    Assert.NotNull(input);
                    randomizer.set_seed(seed);
                    randomizer.IntRand();
                    Run(run!, network!, "root", input!, new NetworkIO());
                    if (run!.Expected.Count != 0)
                    {
                        run.Failures.Add(run.Label + ": " + run.Expected.Count + " recorded tensors were not produced");
                    }
                    tensors += run.Compared;
                    if (netName.Contains("lstm", StringComparison.Ordinal))
                    {
                        lstmTensors += run.Compared;
                    }
                    failures.AddRange(run.Failures);
                    ++cases;
                    ++caseCount;
                    break;
                }
                case "ENDNET":
                {
                    Assert.Equal(int.Parse(f[2], CultureInfo.InvariantCulture), caseCount);
                    break;
                }
                default:
                    Assert.Fail("Unknown record " + f[0]);
                    break;
            }
        }
        output.WriteLine(networks + " networks, " + cases + " cases, " + tensors + " tensors compared bit for bit.");
        foreach (string failure in failures.GetRange(0, Math.Min(failures.Count, 30)))
        {
            output.WriteLine(failure);
        }
        Assert.True(failures.Count == 0, failures.Count + " differences, the first: " + (failures.Count > 0 ? failures[0] : string.Empty));
        Assert.Equal(recorded, tensors);
        Assert.True(networks >= 100 && cases >= 1200 && tensors >= 3400, "The reference is smaller than expected.");
        output.WriteLine(lstmNetworks + " networks with LSTM layers, " + lstmTensors + " of the tensors.");
        Assert.True(lstmNetworks >= 39 && lstmTensors >= 1100, "The LSTM part of the reference is smaller than expected.");
    }
}
