// Helpers of the M1.5 network graph tests.
//
// NetworkWriter stands in for the upstream Serialize functions (network.cpp
// Network::Serialize, plumbing.cpp Plumbing::Serialize, reconfig.cpp, convolve.cpp,
// input.cpp, dropout.cpp, fullyconnected.cpp, lstm.cpp and weightmatrix.cpp), which the
// port does not have: the tests that upstream writes with Serialize (plumbing_test.cc,
// plumbing_dimensions_test.cc, lstm_nullchar_test.cc) build the same bytes here.
//
// NetworkWalker mirrors Walk in tests/native/network/graph.cpp: it writes the LAYER and
// SHAPE lines of a loaded graph in the reference format, so that a managed walk can be
// compared line by line with the native one. Keep the two in sync.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Tesseract.CCUtil;
using Tesseract.Lstm;

namespace Tesseract.Tests.Lstm;

internal sealed class NetworkWriter
{
    private readonly List<byte> data = new List<byte>();

    internal int Length => data.Count;

    internal void PutU8(byte v) => data.Add(v);

    internal void PutI32(int v)
    {
        for (int i = 0; i < 4; ++i)
        {
            data.Add((byte)((v >> (8 * i)) & 0xFF));
        }
    }

    internal void PutU32(uint v) => PutI32(unchecked((int)v));

    internal void PutF32(float v) => PutI32(BitConverter.SingleToInt32Bits(v));

    internal void PutI64(long v)
    {
        for (int i = 0; i < 8; ++i)
        {
            data.Add((byte)((v >> (8 * i)) & 0xFF));
        }
    }

    internal void PutF64(double v) => PutI64(BitConverter.DoubleToInt64Bits(v));

    // TFile::Serialize(const std::string&): uint32 length, then the bytes.
    internal void PutString(string s)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(s);
        PutU32((uint)bytes.Length);
        data.AddRange(bytes);
    }

    internal void PutRaw(string s) => data.AddRange(Encoding.UTF8.GetBytes(s));

    internal void PutBytes(byte[] bytes) => data.AddRange(bytes);

    internal byte[] Data => data.ToArray();

    // Overwrites 4 bytes at the given offset (little endian).
    internal void PatchI32(int offset, int v)
    {
        for (int i = 0; i < 4; ++i)
        {
            data[offset + i] = (byte)((v >> (8 * i)) & 0xFF);
        }
    }

    // network.cpp: Network::Serialize. The type is written as NT_NONE followed by its
    // name from kTypeNames, as upstream does since 4.0.
    internal void NetworkHeader(NetworkType type, string name, int ni, int no, int numWeights = 0,
                                int flags = 0, bool training = false, bool backprop = false)
    {
        PutU8(0); // NT_NONE: the type follows as a string.
        PutString(TypeName(type));
        PutU8((byte)(training ? 1 : 0));
        PutU8((byte)(backprop ? 1 : 0));
        PutI32(flags);
        PutI32(ni);
        PutI32(no);
        PutI32(numWeights);
        PutString(name);
    }

    // plumbing_test.cc: AppendNetworkHeader. The pre-4.0 form with the raw type byte.
    internal void RawNetworkHeader(NetworkType type, int no = 0)
    {
        PutU8((byte)type);
        PutU8(0); // training: TS_DISABLED
        PutU8(0); // needs_to_backprop
        PutU32(0); // network_flags
        PutU32(0); // ni
        PutU32((uint)no); // no
        PutU32(0); // num_weights
        PutString(""); // name
    }

    // reconfig.cpp: Reconfig::Serialize of Reconfig(name, ni, x_scale, y_scale).
    internal void Reconfig(string name, int ni, int xScale, int yScale)
    {
        NetworkHeader(NetworkType.NT_RECONFIG, name, ni, ni * xScale * yScale);
        PutI32(xScale);
        PutI32(yScale);
    }

    // maxpool.cpp: Maxpool::Serialize of Maxpool(name, ni, x_scale, y_scale).
    internal void Maxpool(string name, int ni, int xScale, int yScale)
    {
        NetworkHeader(NetworkType.NT_MAXPOOL, name, ni, ni);
        PutI32(xScale);
        PutI32(yScale);
    }

    // convolve.cpp: Convolve::Serialize of Convolve(name, ni, half_x, half_y).
    internal void Convolve(string name, int ni, int halfX, int halfY)
    {
        NetworkHeader(NetworkType.NT_CONVOLVE, name, ni, ni * (2 * halfX + 1) * (2 * halfY + 1));
        PutI32(halfX);
        PutI32(halfY);
    }

    // input.cpp: Input::Serialize of Input(name, shape).
    internal void Input(string name, int batch, int height, int width, int depth)
    {
        NetworkHeader(NetworkType.NT_INPUT, name, height == 1 ? depth : height, depth);
        PutI32(batch);
        PutI32(height);
        PutI32(width);
        PutI32(depth);
        PutI32(0); // loss type
    }

    // dropout.cpp: Dropout::Serialize of Dropout(name, ni, rate, dim).
    internal void Dropout(string name, int ni, float rate, uint dim)
    {
        NetworkHeader(NetworkType.NT_DROPOUT, name, ni, ni);
        PutF32(rate);
        PutU32(dim);
    }

    // weightmatrix.cpp: WeightMatrix::Serialize(false, fp) of a float matrix of
    // dim1 x dim2 weights, all equal to value (FAST_FLOAT writes doubles).
    internal void FloatMatrix(int dim1, int dim2, double value = 0.0)
    {
        PutU8(128); // kDoubleFlag
        PutI32(dim1);
        PutI32(dim2);
        PutF64(0.0); // empty_
        for (int i = 0; i < dim1 * dim2; ++i)
        {
            PutF64(value);
        }
    }

    // fullyconnected.cpp: FullyConnected::Serialize of FullyConnected(name, ni, no, type)
    // with float weights.
    internal void FullyConnected(string name, int ni, int no, NetworkType type, int dim1 = -1, int dim2 = -1)
    {
        NetworkHeader(type, name, ni, no, no * (ni + 1));
        FloatMatrix(dim1 < 0 ? no : dim1, dim2 < 0 ? ni + 1 : dim2);
    }

    // plumbing.cpp: the stack count that Plumbing::Serialize writes after the header.
    internal void StackCount(uint count) => PutU32(count);

    private static string TypeName(NetworkType type)
    {
        // network.cpp: kTypeNames, in NetworkType order.
        string[] names =
        {
            "Invalid", "Input", "Convolve", "Maxpool", "Parallel", "Replicated", "ParBidiLSTM", "DepParUDLSTM",
            "Par2dLSTM", "Series", "Reconfig", "RTLReversed", "TTBReversed", "XYTranspose", "LSTM", "SummLSTM",
            "Logistic", "LinLogistic", "LinTanh", "Tanh", "Relu", "Linear", "Softmax", "SoftmaxNoCTC", "LSTMSoftmax",
            "LSTMBinarySoftmax", "TensorFlow", "Dropout"
        };
        return names[(int)type];
    }

    // tessdatamanager.cpp: the traineddata directory (uint32 count, int64 offsets, then
    // the components), with the given components only.
    internal static byte[] Traineddata(IReadOnlyDictionary<TessdataType, byte[]> components)
    {
        const int count = (int)TessdataType.TESSDATA_NUM_ENTRIES;
        var w = new NetworkWriter();
        w.PutU32(count);
        long offset = 4 + 8L * count;
        for (int i = 0; i < count; ++i)
        {
            if (components.TryGetValue((TessdataType)i, out byte[]? bytes))
            {
                w.PutI64(offset);
                offset += bytes.Length;
            }
            else
            {
                w.PutI64(-1L);
            }
        }
        for (int i = 0; i < count; ++i)
        {
            if (components.TryGetValue((TessdataType)i, out byte[]? bytes))
            {
                w.PutBytes(bytes);
            }
        }
        return w.Data;
    }
}

internal static class NetworkWalker
{
    private static string I(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Bits(float value) => I(BitConverter.SingleToInt32Bits(value));

    private static void WriteShape(StringBuilder sb, StaticShape shape)
    {
        sb.Append(' ').Append(I(shape.batch)).Append(' ').Append(I(shape.height)).Append(' ').Append(I(shape.width))
          .Append(' ').Append(I(shape.depth)).Append(' ').Append(I((int)shape.loss_type));
    }

    // graph.cpp: Walk. Appends the LAYER and SHAPE lines of net and its children.
    internal static void Walk(Network net, string path, StaticShape input, List<string> lines)
    {
        var sb = new StringBuilder();
        sb.Append("LAYER ").Append(path).Append(' ').Append(I((int)net.Type)).Append(' ').Append(net.Name.Replace(' ', '_'))
          .Append(' ').Append(I(net.NumInputs())).Append(' ').Append(I(net.NumOutputs())).Append(' ').Append(I(net.NumWeights))
          .Append(' ').Append(I(net.Flags)).Append(' ').Append(net.IsTraining() ? '1' : '0')
          .Append(' ').Append(net.NeedsToBackprop ? '1' : '0').Append(' ').Append(net.Spec())
          .Append(' ').Append(I(net.XScaleFactor()));
        switch (net)
        {
            case Input inputLayer:
                sb.Append(" input");
                WriteShape(sb, inputLayer.InputShape());
                break;
            case Convolve convolve:
                sb.Append(" convolve ").Append(I(convolve.HalfX)).Append(' ').Append(I(convolve.HalfY));
                break;
            case Reconfig reconfig:
                // Maxpool derives from Reconfig.
                sb.Append(" reconfig ").Append(I(reconfig.XScale)).Append(' ').Append(I(reconfig.YScale));
                break;
            case Dropout dropout:
                sb.Append(" dropout ").Append(Bits(dropout.DropoutRate)).Append(' ')
                  .Append(dropout.DropoutDim.ToString(CultureInfo.InvariantCulture));
                break;
            case FullyConnected fc:
                sb.Append(" fc ").Append(fc.Weights.IsIntMode ? '1' : '0').Append(' ').Append(I(fc.Weights.Dim1)).Append(' ')
                  .Append(I(fc.Weights.Dim2)).Append(' ').Append(I(fc.Weights.Scales.Length));
                break;
            case LSTM lstm:
                sb.Append(" lstm ").Append(I(lstm.Na)).Append(' ').Append(I(lstm.Ns)).Append(' ').Append(I(lstm.Nf)).Append(' ')
                  .Append(lstm.Is2D() ? '1' : '0');
                break;
            case Plumbing plumbing:
                sb.Append(" plumbing ").Append(I(plumbing.Stack.Count)).Append(' ').Append(I(plumbing.LearningRates.Length));
                foreach (float rate in plumbing.LearningRates)
                {
                    sb.Append(' ').Append(Bits(rate));
                }
                break;
            default:
                sb.Append(" other");
                break;
        }
        lines.Add(sb.ToString());
        StaticShape output = net.OutputShape(input);
        sb.Clear();
        sb.Append("SHAPE ").Append(path);
        WriteShape(sb, input);
        WriteShape(sb, output);
        lines.Add(sb.ToString());

        if (net is LSTM lstmLayer)
        {
            if (lstmLayer.Softmax != null)
            {
                // lstm.cpp OutputShape: the softmax sees the LSTM shape before the softmax.
                var before = new StaticShape(input);
                before.depth = lstmLayer.NumOutputs();
                if (lstmLayer.Type == NetworkType.NT_LSTM_SUMMARY)
                {
                    before.width = 1;
                }
                Walk(lstmLayer.Softmax, path + "/softmax", before, lines);
            }
        }
        else if (net is Plumbing container)
        {
            var childInput = new StaticShape(input);
            if (net.Type == NetworkType.NT_XYTRANSPOSE)
            {
                childInput.width = input.height;
                childInput.height = input.width;
            }
            for (int i = 0; i < container.Stack.Count; ++i)
            {
                Network child = container.Stack[i];
                Walk(child, path + "/" + I(i), childInput, lines);
                if (net.Type == NetworkType.NT_SERIES)
                {
                    childInput = child.OutputShape(childInput);
                }
            }
        }
    }

    // tests/native/weightmatrix/models.cpp: Walk. The weight matrices of the graph in
    // the native emission order: Plumbing children in stack order; LSTM gates CI, GI,
    // GF1, GO, then GFS if the layer is 2-D, then the softmax network; FullyConnected
    // weights.
    internal static void CollectMatrices(Network net, List<(int Type, string Name, string Role, WeightMatrix Matrix)> entries)
    {
        if (net is Plumbing plumbing)
        {
            foreach (Network child in plumbing.Stack)
            {
                CollectMatrices(child, entries);
            }
        }
        else if (net is LSTM lstm)
        {
            string[] roles = { "CI", "GI", "GF1", "GO", "GFS" };
            for (int w = 0; w < roles.Length; ++w)
            {
                if (w == (int)LSTM.WeightType.GFS && !lstm.Is2D())
                {
                    continue;
                }
                entries.Add(((int)net.Type, net.Name, roles[w], lstm.GateWeights((LSTM.WeightType)w)));
            }
            if (lstm.Softmax != null)
            {
                CollectMatrices(lstm.Softmax, entries);
            }
        }
        else if (net is FullyConnected fc)
        {
            entries.Add(((int)net.Type, net.Name, "W", fc.Weights));
        }
    }
}
