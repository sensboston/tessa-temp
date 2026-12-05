// Differential tests for the M1.5 network graph: Network::CreateFromFile and the layer
// classes against the real upstream 5.5.5 classes. The reference files are written by
// tests/native/network/graph.cpp (see its header for the format): network-models.txt is the
// recognizer header and the layer walk of the 12 corpus models, network-synthetic.txt and
// synthetic/*.bin are 53 networks built with the upstream constructors and written with the
// upstream Serialize. The managed walk (NetworkWalker, NetworkTestHelper.cs) must produce the
// same LAYER and SHAPE lines, byte for byte.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Tesseract.CCUtil;
using Tesseract.Lstm;
using Xunit.Abstractions;

namespace Tesseract.Tests.Lstm;

public sealed class NetworkGraphTests
{
    private readonly ITestOutputHelper output;

    public NetworkGraphTests(ITestOutputHelper output) => this.output = output;

    private static int ParseInt(string value) => int.Parse(value, CultureInfo.InvariantCulture);

    // One MODEL or NET block of a reference file.
    private sealed class Block
    {
        internal string Label = string.Empty;
        internal string[] Header = Array.Empty<string>();
        internal readonly List<string> Walk = new List<string>();
        internal int LayerCount;
    }

    private static List<Block> ReadReference(string path, string start)
    {
        var blocks = new List<Block>();
        Block? current = null;
        foreach (string line in File.ReadLines(path))
        {
            string[] f = line.Split(' ', 2);
            if (f[0] == start)
            {
                current = new Block();
                string[] fields = line.Split(' ');
                current.Label = start == "MODEL" ? fields[2] : fields[1];
                if (start == "NET")
                {
                    current.Header = fields;
                }
                blocks.Add(current);
            }
            else if (f[0] == "HEADER")
            {
                current!.Header = line.Split(' ');
            }
            else if (f[0] == "LAYER" || f[0] == "SHAPE")
            {
                current!.Walk.Add(line);
            }
            else if (f[0] == "END")
            {
                string[] fields = line.Split(' ');
                current!.LayerCount = ParseInt(fields[2]);
            }
            else
            {
                Assert.Fail("Unknown record " + f[0]);
            }
        }
        return blocks;
    }

    private static string Hex(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return "-";
        }
        var sb = new StringBuilder(bytes.Length * 2);
        foreach (byte b in bytes)
        {
            sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }

    private void AssertSameWalk(Block block, Network network, string what)
    {
        var lines = new List<string>();
        NetworkWalker.Walk(network, "root", network.InputShape(), lines);
        int count = Math.Min(lines.Count, block.Walk.Count);
        for (int i = 0; i < count; ++i)
        {
            if (lines[i] != block.Walk[i])
            {
                output.WriteLine(what + " line " + i);
                output.WriteLine("  native:  " + block.Walk[i]);
                output.WriteLine("  managed: " + lines[i]);
            }
            Assert.True(lines[i] == block.Walk[i], what + ": walk line " + i + " differs.");
        }
        Assert.True(lines.Count == block.Walk.Count, what + ": the walk has " + lines.Count + " lines, native " + block.Walk.Count + ".");
        // Every layer produces a LAYER and a SHAPE line.
        Assert.True(lines.Count == 2 * block.LayerCount, what + ": layer count.");
    }

    [Fact]
    public void CorpusModelGraphsMatchNative()
    {
        string? corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        string? referenceDir = Environment.GetEnvironmentVariable("TESS_NETWORK_REFERENCE");
        if (string.IsNullOrWhiteSpace(corpus) || string.IsNullOrWhiteSpace(referenceDir))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_CORPUS_DIR and TESS_NETWORK_REFERENCE are required in CI.");
            output.WriteLine("Corpus or network reference is not available; checks are skipped locally.");
            return;
        }
        string referencePath = Path.Combine(referenceDir, "network-models.txt");
        Assert.True(File.Exists(referencePath), "Missing " + referencePath);
        List<Block> blocks = ReadReference(referencePath, "MODEL");
        Assert.Equal(12, blocks.Count);

        int layers = 0;
        int oracles = 0;
        foreach (Block block in blocks)
        {
            string label = block.Label;
            string modelPath = Path.Combine(corpus, "models", label.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(modelPath), "Missing corpus model: " + label);

            // The graph and the recognizer header, as the native harness reads them.
            var manager = new TessdataManager();
            Assert.True(manager.Init(modelPath), "Could not initialize " + label);
            var fp = new TFile();
            Assert.True(manager.GetComponent(TessdataType.TESSDATA_LSTM, fp), "No lstm component in " + label);
            Network? network = Network.CreateFromFile(fp);
            Assert.True(network != null, label + ": Network.CreateFromFile failed.");

            // HEADER 0 <network_str hex> <training_flags> <training_iteration> <sample_iteration>
            //        <null_char> <adam_beta> <learning_rate> <momentum> <rest>
            string[] h = block.Header;
            Assert.True(h.Length == 11 && h[1] == "0", label + ": the native header is not the recoder layout.");
            Assert.True(fp.DeSerialize(out byte[] networkStr), label + ": network_str.");
            Assert.True(h[2] == Hex(networkStr), label + ": network_str.");
            Assert.True(fp.DeSerialize(out int trainingFlags) && ParseInt(h[3]) == trainingFlags, label + ": training_flags.");
            Assert.True(fp.DeSerialize(out int trainingIteration) && ParseInt(h[4]) == trainingIteration, label + ": training_iteration.");
            Assert.True(fp.DeSerialize(out int sampleIteration) && ParseInt(h[5]) == sampleIteration, label + ": sample_iteration.");
            Assert.True(fp.DeSerialize(out int nullChar) && ParseInt(h[6]) == nullChar, label + ": null_char.");
            Assert.True(fp.DeSerialize(out float adamBeta) && ParseInt(h[7]) == BitConverter.SingleToInt32Bits(adamBeta), label + ": adam_beta.");
            Assert.True(fp.DeSerialize(out float learningRate) && ParseInt(h[8]) == BitConverter.SingleToInt32Bits(learningRate), label + ": learning_rate.");
            Assert.True(fp.DeSerialize(out float momentum) && ParseInt(h[9]) == BitConverter.SingleToInt32Bits(momentum), label + ": momentum.");
            Assert.True(ParseInt(h[10]) == fp.RemainingBytes, label + ": bytes after the header.");

            AssertSameWalk(block, network!, label);
            layers += block.LayerCount;

            // The oracle binary's own view of the model: `tessdump network` prints the
            // root spec and the serialized weight count (docs/DUMPS.md section 8).
            string oraclePath = Path.Combine(referenceDir, "oracle", label.Replace(".traineddata", ".network.txt").Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(oraclePath), "Missing " + oraclePath);
            string[] oracle = File.ReadAllLines(oraclePath);
            Assert.True(oracle.Length >= 3 && oracle[0] == "tessdump 1 network", label + ": oracle dump header.");
            Assert.True(oracle[1] == "model_spec\t" + network!.Spec(), label + ": oracle spec " + oracle[1]);
            Assert.True(oracle[2] == "weights\t" + network.NumWeights.ToString(CultureInfo.InvariantCulture), label + ": oracle weights " + oracle[2]);
            oracles++;

            // The same model through LSTMRecognizer::Load (lstmrecognizer.cpp), which reads
            // the header into the recognizer and loads the charsets from their components.
            var recognizer = new LSTMRecognizer();
            Assert.True(recognizer.Load(null, string.Empty, manager), label + ": LSTMRecognizer.Load failed.");
            Network loaded = recognizer.GetNetworkObject();
            Assert.True(loaded.Spec() == network!.Spec(), label + ": the recognizer loaded a different graph.");
            Assert.Equal(network.NumOutputs(), recognizer.NumOutputs());
            Assert.Equal(network.NumInputs(), recognizer.NumInputs());
            Assert.Equal(Encoding.UTF8.GetString(networkStr), recognizer.GetNetwork());
            Assert.Equal(trainingFlags, recognizer.TrainingFlagsValue);
            Assert.Equal(trainingIteration, recognizer.TrainingIteration);
            Assert.Equal(sampleIteration, recognizer.SampleIteration);
            Assert.Equal(nullChar, recognizer.NullChar);
            Assert.Equal(BitConverter.SingleToInt32Bits(adamBeta), BitConverter.SingleToInt32Bits(recognizer.GetAdamBeta()));
            Assert.Equal(BitConverter.SingleToInt32Bits(learningRate), BitConverter.SingleToInt32Bits(recognizer.LearningRate));
            Assert.Equal(BitConverter.SingleToInt32Bits(momentum), BitConverter.SingleToInt32Bits(recognizer.GetMomentum()));
            Assert.Equal((trainingFlags & (int)TrainingFlags.TF_INT_MODE) != 0, recognizer.IsIntMode());
            Assert.True(recognizer.IsRecoding(), label + ": the corpus models carry a recoder.");
            Assert.False(recognizer.IsTensorFlow());
            // The last field of the root SHAPE line is the loss type of the output.
            string[] rootShape = block.Walk[1].Split(' ');
            Assert.Equal((LossType)ParseInt(rootShape[^1]), recognizer.OutputLossType());
            Assert.Equal(recognizer.OutputLossType() == LossType.LT_SOFTMAX, recognizer.SimpleTextOutput());
            // lstmrecognizer.cpp IntInput: the first layer with weights of every corpus
            // model is the fully connected layer of the convolution series, which reads a
            // float input even in an int model.
            Assert.False(recognizer.IntInput());
            Assert.True(recognizer.GetUnicharset().size() > 0, label + ": unicharset.");
            Assert.True(recognizer.GetRecoder().code_range() <= recognizer.NumOutputs(), label + ": recoder code range.");
            Assert.True(recognizer.NullChar < recognizer.NumOutputs(), label + ": null_char range.");
            // EnumerateLayers lists the leaves of the Series; GetLayer finds each of them.
            List<string> ids = recognizer.EnumerateLayers();
            Assert.True(ids.Count > 0, label + ": EnumerateLayers.");
            foreach (string id in ids)
            {
                Network? layer = recognizer.GetLayer(id);
                Assert.True(layer != null && !layer.IsPlumbingType(), label + ": GetLayer(" + id + ").");
                // The corpus models carry layer-specific learning rates (NF_LAYER_SPECIFIC_LR).
                Assert.True(recognizer.GetLayerLearningRate(id) > 0, label + ": learning rate of " + id + ".");
            }
        }
        Assert.Equal(12, oracles);
        output.WriteLine("Models: " + blocks.Count + ", layers: " + layers + ", all walks equal to native; " + oracles +
                         " oracle specs and weight counts equal.");
    }

    [Fact]
    public void SyntheticNetworksMatchNative()
    {
        string? referenceDir = Environment.GetEnvironmentVariable("TESS_NETWORK_REFERENCE");
        if (string.IsNullOrWhiteSpace(referenceDir))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_NETWORK_REFERENCE is required in CI.");
            output.WriteLine("Network reference is not available; checks are skipped locally.");
            return;
        }
        string referencePath = Path.Combine(referenceDir, "network-synthetic.txt");
        Assert.True(File.Exists(referencePath), "Missing " + referencePath);
        List<Block> blocks = ReadReference(referencePath, "NET");
        Assert.Equal(53, blocks.Count);

        var seen = new HashSet<int>();
        int layers = 0;
        foreach (Block block in blocks)
        {
            // NET <name> <file> <byte count>
            string name = block.Label;
            string file = Path.Combine(referenceDir, block.Header[2].Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(file), "Missing " + file);
            byte[] bytes = File.ReadAllBytes(file);
            Assert.True(ParseInt(block.Header[3]) == bytes.Length, name + ": byte count.");

            var fp = new TFile();
            Assert.True(fp.Open(bytes));
            Network? network = Network.CreateFromFile(fp);
            Assert.True(network != null, name + ": Network.CreateFromFile failed.");
            Assert.True(fp.RemainingBytes == 0, name + ": " + fp.RemainingBytes + " bytes were not consumed.");
            AssertSameWalk(block, network!, name);
            seen.Add((int)network!.Type);
            layers += block.LayerCount;

            // A truncated stream is rejected at every length.
            for (int length = 0; length < bytes.Length; length += Math.Max(1, bytes.Length / 50))
            {
                var truncated = new TFile();
                Assert.True(truncated.Open(bytes.AsMemory(0, length)));
                Assert.True(Network.CreateFromFile(truncated) == null, name + ": a stream of " + length + " bytes loaded.");
            }
        }
        // Every serializable layer type is a root at least once.
        foreach (NetworkType type in new[]
                 {
                     NetworkType.NT_INPUT, NetworkType.NT_CONVOLVE, NetworkType.NT_MAXPOOL, NetworkType.NT_PARALLEL,
                     NetworkType.NT_REPLICATED, NetworkType.NT_PAR_RL_LSTM, NetworkType.NT_PAR_UD_LSTM,
                     NetworkType.NT_PAR_2D_LSTM, NetworkType.NT_SERIES, NetworkType.NT_RECONFIG, NetworkType.NT_XREVERSED,
                     NetworkType.NT_YREVERSED, NetworkType.NT_XYTRANSPOSE, NetworkType.NT_LSTM, NetworkType.NT_LSTM_SUMMARY,
                     NetworkType.NT_LOGISTIC, NetworkType.NT_POSCLIP, NetworkType.NT_SYMCLIP, NetworkType.NT_TANH,
                     NetworkType.NT_RELU, NetworkType.NT_LINEAR, NetworkType.NT_SOFTMAX, NetworkType.NT_SOFTMAX_NO_CTC,
                     NetworkType.NT_LSTM_SOFTMAX, NetworkType.NT_LSTM_SOFTMAX_ENCODED, NetworkType.NT_DROPOUT,
                 })
        {
            Assert.True(seen.Contains((int)type), "No synthetic network of type " + type + ".");
        }
        output.WriteLine("Networks: " + blocks.Count + ", layers: " + layers + ", all walks equal to native.");
    }
}
