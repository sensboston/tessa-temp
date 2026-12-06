// M1.6 and M1.7: the forward passes of the network against the native generic-dotproduct traces
// of the corpus models (tools/reference/180-lstm-forward-reference.sh, docs/DUMPS.md section 8).
//
// M1.7 gate (EveryLayerEndToEndMatchesNativeTraces): the whole managed network is run from the
// recorded network input tensor, and the output of every node (LSTM layers, containers, leaves
// and the final output) is compared with the recorded one. No recorded tensor is used as the
// input of a node below the root: the input of a child is the managed output of the previous
// child of a Series, the managed input of the container for a Parallel, and the reversed managed
// input for a Reversed.
//
// M1.6 (NonLstmLayersMatchNativeTraces, below):
// For every model-line pair of the archive the model is loaded, and every node of the network
// graph that has no LSTM layer below it (the leaves Input, Convolve, Maxpool, Reconfig,
// Dropout, FullyConnected, and the Series, Parallel and Reversed containers made of them) is
// run by the managed Forward on the input that the native pass gave it: the recorded output
// of the layer that fed it, found by graph path (the input of the first child of a Series is
// the input of the Series, the next children get the output of the previous child, the
// children of a Parallel get the input of the Parallel, the child of a Reversed gets the
// reversed input). The output is compared with the recorded one bit for bit, with the header
// (mode, width, features and the stride map extents).
//
// The convolution padding is random. The recognizer seeds its generator with
// sample_iteration * 0x10000001 before every forward pass (LSTMRecognizer::SetRandomSeed) and
// no layer before the first Convolve draws numbers, so a generator seeded this way gives the
// Convolve the state it had natively. A model with two Convolve layers would need the state
// of the first one, so the test refuses such a model.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Formats.Tar;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Tesseract.CCUtil;
using Tesseract.Lstm;
using Xunit.Abstractions;
using RecordedTensor = Tesseract.Tests.Lstm.NetworkForwardDifferentialTests.RecordedTensor;

namespace Tesseract.Tests.Lstm;

public sealed class LstmForwardTraceTests
{
    private readonly ITestOutputHelper output;

    public LstmForwardTraceTests(ITestOutputHelper output) => this.output = output;

    // The recognizer of one model of the corpus.
    private sealed class Model
    {
        internal Network Root = null!;
        internal int SampleIteration;
        internal readonly TRand Randomizer = new TRand();
        internal int ConvolveCount;
    }

    private sealed class Totals
    {
        internal int Pairs;
        internal int Passes;
        internal int Layers;
        internal int Containers;
        internal long Values;
        internal readonly Dictionary<string, int> ByType = new Dictionary<string, int>();
        internal readonly List<string> Failures = new List<string>();
    }

    private static bool HasLstm(Network net)
    {
        if (net is LSTM)
        {
            return true;
        }
        return net is Plumbing plumbing && plumbing.Stack.Any(HasLstm);
    }

    private static int CountConvolve(Network net)
    {
        int count = net.Type == NetworkType.NT_CONVOLVE ? 1 : 0;
        if (net is Plumbing plumbing)
        {
            foreach (Network child in plumbing.Stack)
            {
                count += CountConvolve(child);
            }
        }
        return count;
    }

    private static Model LoadModel(string corpus, string quality, string lang)
    {
        string modelPath = Path.Combine(corpus, "models", "tessdata_" + quality, lang + ".traineddata");
        Assert.True(File.Exists(modelPath), "Missing corpus model " + modelPath);
        var manager = new TessdataManager();
        Assert.True(manager.Init(modelPath), "Could not initialize " + modelPath);
        var recognizer = new LSTMRecognizer();
        Assert.True(recognizer.Load(null, string.Empty, manager), "Could not load " + modelPath);
        var model = new Model { Root = recognizer.GetNetworkObject(), SampleIteration = recognizer.SampleIteration };
        model.ConvolveCount = CountConvolve(model.Root);
        return model;
    }

    private static RecordedTensor? ReadTensor(Dictionary<string, byte[]> files, string name, string label)
    {
        if (!files.TryGetValue(name, out byte[]? bytes))
        {
            return null;
        }
        Assert.True(bytes.Length >= 32, label + ": truncated tensor " + name);
        Assert.Equal("TSDIO001", Encoding.ASCII.GetString(bytes, 0, 8));
        uint type = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8, 4));
        var tensor = new RecordedTensor
        {
            Path = name,
            IsInt = type == 1,
            Width = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12, 4)),
            Features = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16, 4)),
            Batch = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(20, 4)),
            Height = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(24, 4)),
            StrideWidth = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(28, 4)),
        };
        Assert.True(type == 1 || type == 2, label + ": tensor type " + type);
        long size = (long)tensor.Width * tensor.Features * (tensor.IsInt ? 1 : 4);
        Assert.Equal(32 + size, bytes.Length);
        tensor.Payload = bytes.AsSpan(32).ToArray();
        return tensor;
    }

    // The traced passes of one line: path -> recorded tensor of the layer rows, per pass.
    private sealed class Line
    {
        internal string Directory = string.Empty;
        internal string ModelSpec = string.Empty;
        internal readonly Dictionary<int, RecordedTensor> Inputs = new Dictionary<int, RecordedTensor>();
        internal readonly Dictionary<(int Pass, string Path), RecordedTensor> Layers =
            new Dictionary<(int, string), RecordedTensor>();
        internal readonly Dictionary<(int Pass, string Path), (string Type, string Spec)> Rows =
            new Dictionary<(int, string), (string, string)>();
    }

    private static Line ParseLine(string directory, Dictionary<string, byte[]> files)
    {
        var line = new Line { Directory = directory };
        string index = Encoding.UTF8.GetString(files["index.tsv"]);
        foreach (string row in index.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] f = row.Split('\t');
            if (f[0] == "model_spec")
            {
                line.ModelSpec = f[1];
            }
            if (f[0] is not ("input" or "layer"))
            {
                continue;
            }
            Assert.Equal(9, f.Length);
            int pass = int.Parse(f[1], CultureInfo.InvariantCulture);
            RecordedTensor tensor = ReadTensor(files, f[5], directory)!;
            Assert.NotNull(tensor);
            Assert.Equal(f[6] == "int8", tensor.IsInt);
            Assert.Equal(int.Parse(f[7], CultureInfo.InvariantCulture), tensor.Width);
            Assert.Equal(int.Parse(f[8], CultureInfo.InvariantCulture), tensor.Features);
            tensor.Path = f[2];
            if (f[0] == "input")
            {
                Assert.False(line.Inputs.ContainsKey(pass), directory + ": two inputs of pass " + pass);
                line.Inputs[pass] = tensor;
            }
            else
            {
                Assert.False(line.Layers.ContainsKey((pass, f[2])), directory + ": duplicate layer " + f[2]);
                line.Layers[(pass, f[2])] = tensor;
                line.Rows[(pass, f[2])] = (f[3], f[4]);
            }
        }
        Assert.True(line.Inputs.Count > 0, directory + ": no input row");
        return line;
    }

    private static Network Find(Network root, string path)
    {
        string[] parts = path.Split('/');
        Assert.Equal("root", parts[0]);
        Network net = root;
        for (int i = 1; i < parts.Length; ++i)
        {
            net = ((Plumbing)net).Stack[int.Parse(parts[i], CultureInfo.InvariantCulture)];
        }
        return net;
    }

    private static NetworkIO Build(RecordedTensor tensor, string label)
    {
        Assert.True(tensor.Batch == 1 && (long)tensor.Height * tensor.StrideWidth == tensor.Width,
            label + ": cannot rebuild the stride map of " + tensor.Path + " (" + tensor.Batch + "," + tensor.Height +
            "," + tensor.StrideWidth + " for " + tensor.Width + " timesteps)");
        return NetworkForwardDifferentialTests.BuildIO(tensor, new[] { (tensor.Height, tensor.StrideWidth) });
    }

    // The input the native pass gave to the node at path.
    private static NetworkIO InputOf(Model model, Line line, int pass, string path, string label)
    {
        if (path == "root")
        {
            return Build(line.Inputs[pass], label);
        }
        int slash = path.LastIndexOf('/');
        string parentPath = path.Substring(0, slash);
        int index = int.Parse(path.Substring(slash + 1), CultureInfo.InvariantCulture);
        Network parent = Find(model.Root, parentPath);
        switch (parent.Type)
        {
            case NetworkType.NT_SERIES:
                if (index == 0)
                {
                    return InputOf(model, line, pass, parentPath, label);
                }
                Assert.True(line.Layers.TryGetValue((pass, parentPath + "/" + (index - 1)), out RecordedTensor? previous),
                    label + ": no recorded output of " + parentPath + "/" + (index - 1));
                return Build(previous!, label);
            case NetworkType.NT_XREVERSED:
            case NetworkType.NT_YREVERSED:
            case NetworkType.NT_XYTRANSPOSE:
                var reversed = new NetworkIO();
                NetworkForwardDifferentialTests.ReverseData(parent.Type, InputOf(model, line, pass, parentPath, label),
                    reversed);
                return reversed;
            default:
                return InputOf(model, line, pass, parentPath, label);
        }
    }

    private static void RunNodes(Model model, Line line, Network net, string path, Totals totals, string label)
    {
        if (HasLstm(net))
        {
            if (net is Plumbing container)
            {
                for (int i = 0; i < container.Stack.Count; ++i)
                {
                    RunNodes(model, line, container.Stack[i], path + "/" + i, totals, label);
                }
            }
            return;
        }
        foreach (int pass in line.Inputs.Keys.OrderBy(p => p))
        {
            if (!line.Layers.TryGetValue((pass, path), out RecordedTensor? expected))
            {
                totals.Failures.Add(label + " pass " + pass + " " + path + ": no recorded tensor");
                continue;
            }
            Assert.Equal(line.Rows[(pass, path)].Type, ((int)net.Type).ToString(CultureInfo.InvariantCulture));
            Assert.Equal(line.Rows[(pass, path)].Spec, net.Spec());
            NetworkIO input = InputOf(model, line, pass, path, label);
            model.Randomizer.set_seed(unchecked((ulong)((long)model.SampleIteration * 0x10000001L)));
            model.Randomizer.IntRand();
            var actual = new NetworkIO();
            net.Forward(false, input, null, new NetworkScratch { Randomizer = model.Randomizer }, actual);
            string? difference = NetworkForwardDifferentialTests.Difference(actual, expected!);
            if (difference != null)
            {
                totals.Failures.Add(label + " pass " + pass + " " + path + " (" + net.Spec() + "): " + difference);
            }
            else
            {
                if (net is Plumbing)
                {
                    ++totals.Containers;
                }
                else
                {
                    ++totals.Layers;
                }
                string type = net.Type.ToString();
                totals.ByType[type] = totals.ByType.GetValueOrDefault(type) + 1;
                totals.Values += (long)expected!.Width * expected.Features;
            }
        }
        if (net is Plumbing plumbing)
        {
            for (int i = 0; i < plumbing.Stack.Count; ++i)
            {
                RunNodes(model, line, plumbing.Stack[i], path + "/" + i, totals, label);
            }
        }
    }

    // M1.7: runs the node on its managed input, compares its output with the recorded one, then
    // descends: the children of the node are fed from the managed data only. Returns the output.
    private static NetworkIO WalkEndToEnd(Model model, Line line, int pass, Network net, string path,
                                          NetworkIO input, Totals totals, string label)
    {
        model.Randomizer.set_seed(unchecked((ulong)((long)model.SampleIteration * 0x10000001L)));
        model.Randomizer.IntRand();
        var actual = new NetworkIO();
        net.Forward(false, input, null, new NetworkScratch { Randomizer = model.Randomizer }, actual);
        if (!line.Layers.TryGetValue((pass, path), out RecordedTensor? expected))
        {
            totals.Failures.Add(label + " pass " + pass + " " + path + ": no recorded tensor");
        }
        else
        {
            Assert.Equal(line.Rows[(pass, path)].Type, ((int)net.Type).ToString(CultureInfo.InvariantCulture));
            Assert.Equal(line.Rows[(pass, path)].Spec, net.Spec());
            string? difference = NetworkForwardDifferentialTests.Difference(actual, expected);
            if (difference != null)
            {
                totals.Failures.Add(label + " pass " + pass + " " + path + " (" + net.Spec() + "): " + difference);
            }
            else
            {
                if (net is Plumbing)
                {
                    ++totals.Containers;
                }
                else
                {
                    ++totals.Layers;
                }
                string type = net.Type.ToString();
                totals.ByType[type] = totals.ByType.GetValueOrDefault(type) + 1;
                totals.Values += (long)expected.Width * expected.Features;
            }
        }
        if (net is Plumbing plumbing)
        {
            NetworkIO childInput = input;
            if (net.Type == NetworkType.NT_XREVERSED || net.Type == NetworkType.NT_YREVERSED ||
                net.Type == NetworkType.NT_XYTRANSPOSE)
            {
                childInput = new NetworkIO();
                NetworkForwardDifferentialTests.ReverseData(net.Type, input, childInput);
            }
            for (int i = 0; i < plumbing.Stack.Count; ++i)
            {
                NetworkIO childOutput = WalkEndToEnd(model, line, pass, plumbing.Stack[i], path + "/" + i, childInput,
                                                     totals, label);
                if (net.Type == NetworkType.NT_SERIES)
                {
                    childInput = childOutput;
                }
            }
        }
        return actual;
    }

    private bool endToEnd;

    private void ProcessLine(string corpus, Dictionary<(string, string), Model> models, string directory,
                             Dictionary<string, byte[]> files, Totals totals)
    {
        string[] parts = directory.Split('/');
        string quality = parts[0];
        string lang = parts[1];
        string label = directory;
        if (!models.TryGetValue((quality, lang), out Model? model))
        {
            model = LoadModel(corpus, quality, lang);
            Assert.True(model.ConvolveCount <= 1, "More than one Convolve: the generator state is not known.");
            models[(quality, lang)] = model;
        }
        Line line = ParseLine(directory, files);
        Assert.Equal(model.Root.Spec(), line.ModelSpec);
        ++totals.Pairs;
        totals.Passes += line.Inputs.Count;
        if (endToEnd)
        {
            foreach (int pass in line.Inputs.Keys.OrderBy(p => p))
            {
                WalkEndToEnd(model, line, pass, model.Root, "root", Build(line.Inputs[pass], label), totals, label);
            }
        }
        else
        {
            RunNodes(model, line, model.Root, "root", totals, label);
        }
    }

    [Fact]
    public void NonLstmLayersMatchNativeTraces()
    {
        endToEnd = false;
        RunArchive();
    }

    [Fact]
    public void EveryLayerEndToEndMatchesNativeTraces()
    {
        endToEnd = true;
        RunArchive();
    }

    private void RunArchive()
    {
        string? reference = Environment.GetEnvironmentVariable("TESS_LSTM_FORWARD_REFERENCE");
        string? corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(corpus))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_LSTM_FORWARD_REFERENCE and TESS_CORPUS_DIR are required in CI.");
            output.WriteLine("Trace archive or corpus is not available; checks are skipped locally.");
            return;
        }
        string archivePath = Path.Combine(reference, "lstm-forward-traces.tar.gz");
        Assert.True(File.Exists(archivePath), "Missing " + archivePath);

        var models = new Dictionary<(string, string), Model>();
        var totals = new Totals();
        string? currentDirectory = null;
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using FileStream archive = File.OpenRead(archivePath);
        using GZipStream gzip = new GZipStream(archive, CompressionMode.Decompress);
        using TarReader reader = new TarReader(gzip);
        TarEntry? entry;
        while ((entry = reader.GetNextEntry()) != null)
        {
            if (entry.EntryType != TarEntryType.RegularFile)
            {
                continue;
            }
            string path = entry.Name.Replace('\\', '/');
            int slash = path.LastIndexOf('/');
            string directory = path.Substring(0, slash);
            string name = path.Substring(slash + 1);
            if (name.EndsWith(".pnm", StringComparison.Ordinal))
            {
                continue;
            }
            if (currentDirectory != null && directory != currentDirectory)
            {
                ProcessLine(corpus, models, currentDirectory, files, totals);
                files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            }
            currentDirectory = directory;
            using var content = new MemoryStream();
            entry.DataStream!.CopyTo(content);
            files[name] = content.ToArray();
        }
        if (currentDirectory != null)
        {
            ProcessLine(corpus, models, currentDirectory, files, totals);
        }

        output.WriteLine(totals.Pairs + " model-line pairs, " + totals.Passes + " forward passes, " + totals.Layers +
                         " leaf layer outputs and " + totals.Containers + " container outputs compared bit for bit (" +
                         totals.Values + " values).");
        foreach (KeyValuePair<string, int> item in totals.ByType.OrderBy(i => i.Key, StringComparer.Ordinal))
        {
            output.WriteLine("  " + item.Key + ": " + item.Value);
        }
        foreach (string failure in totals.Failures.GetRange(0, Math.Min(totals.Failures.Count, 30)))
        {
            output.WriteLine(failure);
        }
        Assert.True(totals.Failures.Count == 0, totals.Failures.Count + " differences, the first: " +
                                               (totals.Failures.Count > 0 ? totals.Failures[0] : string.Empty));
        // The CI archive has 48 model-line pairs (180-lstm-forward-reference.sh).
        if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
        {
            Assert.Equal(48, totals.Pairs);
        }
        Assert.True(totals.Pairs > 0 && totals.Layers > 0);
        if (endToEnd)
        {
            Assert.True(totals.ByType.GetValueOrDefault("NT_LSTM") > 0);
        }
    }
}
