// TEMPORARY - REMOVE WITH M1.5.
// A minimal reader of the network graph of a "lstm" component, used only to locate the weight
// matrices for the M1.3 model tests before the real graph port (M1.5: Network::CreateFromFile
// and the layer classes) exists. It follows Network::CreateFromFile (lstm/network.cpp) and the
// DeSerialize functions of the layers, skips everything that is not a weight matrix, and lists
// the matrices in the same order as tests/native/weightmatrix/models.cpp: Plumbing children in
// stack order; LSTM gates CI, GI, GF1, GO, then GFS if the layer is 2-D, then the softmax
// network; FullyConnected weights. It performs none of the dimension checks of the layer classes.
// When M1.5 lands, the M1.3 model test must use the real graph and this file must be deleted.
using System.Collections.Generic;
using Tesseract.CCUtil;
using Tesseract.Lstm;

namespace Tesseract.Tests.Lstm;

internal sealed class TempMatrixEntry
{
    internal TempMatrixEntry(int type, string name, string role, WeightMatrix matrix)
    {
        Type = type;
        Name = name;
        Role = role;
        Matrix = matrix;
    }

    // network.h: NetworkType of the layer that owns the matrix.
    internal int Type { get; }

    // Network::name().
    internal string Name { get; }

    // "W" for a FullyConnected layer, CI, GI, GF1, GO or GFS for an LSTM gate.
    internal string Role { get; }

    internal WeightMatrix Matrix { get; }
}

internal static class TempNetworkReader
{
    // network.h: NetworkType values that the reader needs.
    private const int NtNone = 0;
    private const int NtInput = 1;
    private const int NtConvolve = 2;
    private const int NtMaxpool = 3;
    private const int NtParallel = 4;
    private const int NtReplicated = 5;
    private const int NtParRlLstm = 6;
    private const int NtParUdLstm = 7;
    private const int NtPar2dLstm = 8;
    private const int NtSeries = 9;
    private const int NtReconfig = 10;
    private const int NtXReversed = 11;
    private const int NtYReversed = 12;
    private const int NtXyTranspose = 13;
    private const int NtLstm = 14;
    private const int NtLstmSummary = 15;
    private const int NtLogistic = 16;
    private const int NtPosclip = 17;
    private const int NtSymclip = 18;
    private const int NtTanh = 19;
    private const int NtRelu = 20;
    private const int NtLinear = 21;
    private const int NtSoftmax = 22;
    private const int NtSoftmaxNoCtc = 23;
    private const int NtLstmSoftmax = 24;
    private const int NtLstmSoftmaxEncoded = 25;
    private const int NtDropout = 27;
    private const int NtCount = 28;
    private const int NfLayerSpecificLr = 64;

    // network.cpp: kTypeNames.
    private static readonly string[] TypeNames =
    {
        "Invalid", "Input", "Convolve", "Maxpool", "Parallel", "Replicated", "ParBidiLSTM", "DepParUDLSTM",
        "Par2dLSTM", "Series", "Reconfig", "RTLReversed", "TTBReversed", "XYTranspose", "LSTM", "SummLSTM",
        "Logistic", "LinLogistic", "LinTanh", "Tanh", "Relu", "Linear", "Softmax", "SoftmaxNoCTC",
        "LSTMSoftmax", "LSTMBinarySoftmax", "TensorFlow", "Dropout",
    };

    private static readonly string[] GateRoles = { "CI", "GI", "GF1", "GO", "GFS" };

    // Reads the network of a "lstm" component and appends its weight matrices to entries.
    internal static bool Read(TFile fp, List<TempMatrixEntry> entries)
    {
        return ReadNetwork(fp, entries);
    }

    // lstm.cpp: ceil_log2.
    private static int CeilLog2(uint n)
    {
        int l2 = 31 - System.Numerics.BitOperations.LeadingZeroCount(n);
        return n == (1u << l2) ? l2 : l2 + 1;
    }

    // network.cpp: getNetworkType.
    private static int ReadType(TFile fp)
    {
        if (!fp.DeSerialize(out sbyte data))
        {
            return NtNone;
        }
        if (data == NtNone)
        {
            if (!fp.DeSerialize(out string typeName))
            {
                return NtNone;
            }
            int index = 0;
            while (index < NtCount && typeName != TypeNames[index])
            {
                index++;
            }
            return index == NtCount ? NtNone : index;
        }
        return data;
    }

    // network.cpp: Network::CreateFromFile and the DeSerialize of the layer.
    private static bool ReadNetwork(TFile fp, List<TempMatrixEntry> entries)
    {
        int type = ReadType(fp);
        if (!fp.DeSerialize(out sbyte trainingData) || !fp.DeSerialize(out sbyte backprop))
        {
            return false;
        }
        bool training = trainingData == 1; // TS_ENABLED
        if (!fp.DeSerialize(out int flags) || !fp.DeSerialize(out int ni) || !fp.DeSerialize(out int no) ||
            !fp.DeSerialize(out int numWeights) || !fp.DeSerialize(out string name))
        {
            return false;
        }
        if (ni < 0 || no < 0 || numWeights < 0)
        {
            return false;
        }
        switch (type)
        {
            case NtInput:
                // StaticShape::DeSerialize: batch, height, width, depth, loss type.
                return fp.DeSerialize(out int _) && fp.DeSerialize(out int _) && fp.DeSerialize(out int _) &&
                       fp.DeSerialize(out int _) && fp.DeSerialize(out int _);
            case NtConvolve:
            case NtMaxpool:
            case NtReconfig:
                return fp.DeSerialize(out int _) && fp.DeSerialize(out int _);
            case NtDropout:
                return fp.DeSerialize(out float _) && fp.DeSerialize(out uint _);
            case NtParallel:
            case NtReplicated:
            case NtParRlLstm:
            case NtParUdLstm:
            case NtPar2dLstm:
            case NtSeries:
            case NtXReversed:
            case NtYReversed:
            case NtXyTranspose:
                return ReadPlumbing(fp, flags, entries);
            case NtLstm:
            case NtLstmSummary:
            case NtLstmSoftmax:
            case NtLstmSoftmaxEncoded:
                return ReadLstm(fp, type, name, ni, no, training, entries);
            case NtLogistic:
            case NtPosclip:
            case NtSymclip:
            case NtTanh:
            case NtRelu:
            case NtLinear:
            case NtSoftmax:
            case NtSoftmaxNoCtc:
            {
                var matrix = new WeightMatrix();
                if (!matrix.DeSerialize(training, fp))
                {
                    return false;
                }
                entries.Add(new TempMatrixEntry(type, name, "W", matrix));
                return true;
            }
            default:
                return false;
        }
    }

    // plumbing.cpp: Plumbing::DeSerialize.
    private static bool ReadPlumbing(TFile fp, int flags, List<TempMatrixEntry> entries)
    {
        if (!fp.DeSerialize(out uint size) || size > 10000 || size == 0)
        {
            return false;
        }
        for (uint i = 0; i < size; ++i)
        {
            if (!ReadNetwork(fp, entries))
            {
                return false;
            }
        }
        if ((flags & NfLayerSpecificLr) != 0 && !fp.DeSerialize(out float[] _))
        {
            return false;
        }
        return true;
    }

    // lstm.cpp: LSTM::DeSerialize.
    private static bool ReadLstm(TFile fp, int type, string name, int ni, int no, bool training, List<TempMatrixEntry> entries)
    {
        if (!fp.DeSerialize(out int na))
        {
            return false;
        }
        int nf = type == NtLstmSoftmax ? no : type == NtLstmSoftmaxEncoded ? CeilLog2((uint)no) : 0;
        bool is2d = false;
        int ns = 0;
        for (int w = 0; w < GateRoles.Length; ++w)
        {
            if (w == 4 && !is2d)
            {
                continue;
            }
            var matrix = new WeightMatrix();
            if (!matrix.DeSerialize(training, fp))
            {
                return false;
            }
            entries.Add(new TempMatrixEntry(type, name, GateRoles[w], matrix));
            if (w == 0)
            {
                ns = matrix.NumOutputs;
                is2d = na - nf == ni + 2 * ns;
            }
        }
        if (type == NtLstmSoftmax || type == NtLstmSoftmaxEncoded)
        {
            return ReadNetwork(fp, entries);
        }
        return true;
    }
}
