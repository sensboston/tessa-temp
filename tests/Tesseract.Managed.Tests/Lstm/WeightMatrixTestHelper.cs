// Port of unittest/weightmatrix_test_helper.h (the blob writers and the
// deserialize helper) plus the helpers that stand in for the training-only
// calls of the upstream tests (InitWeightsFloat + Serialize, ConvertToInt +
// Serialize): the C# port has no training code, so the tests build the
// serialized form of such matrices directly.
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Tesseract.CCUtil;
using Tesseract.Lstm;

namespace Tesseract.Tests.Lstm;

internal sealed class WmWriter
{
    private readonly List<byte> data = new List<byte>();

    internal void PutU8(byte v) => data.Add(v);

    internal void PutI32(int v)
    {
        for (int i = 0; i < 4; ++i)
        {
            data.Add((byte)((v >> (8 * i)) & 0xFF));
        }
    }

    internal void PutU32(uint v) => PutI32(unchecked((int)v));

    internal void PutDoubleBits(ulong bits)
    {
        for (int i = 0; i < 8; ++i)
        {
            data.Add((byte)((bits >> (8 * i)) & 0xFF));
        }
    }

    internal void PutDouble(double v) => PutDoubleBits(unchecked((ulong)BitConverter.DoubleToInt64Bits(v)));

    internal byte[] Data => data.ToArray();
}

internal static class WeightMatrixTestHelper
{
    // weightmatrix_test_helper.h: MakeIntWeightMatrix.
    internal static byte[] MakeIntWeightMatrix(int dim1, int dim2, int numScales)
    {
        var w = new WmWriter();
        w.PutU8(128 + 1); // kDoubleFlag | kInt8Flag
        w.PutI32(dim1);
        w.PutI32(dim2);
        w.PutU8(0); // empty_ (unused cell)
        for (int i = 0; i < dim1 * dim2; ++i)
        {
            w.PutU8(0);
        }
        w.PutU32((uint)numScales);
        for (int i = 0; i < numScales; ++i)
        {
            w.PutDouble(1.0);
        }
        return w.Data;
    }

    // weightmatrix_test_helper.h: MakeLegacyIntWeightMatrix.
    internal static byte[] MakeLegacyIntWeightMatrix(int dim1, int dim2, int numScales)
    {
        var w = new WmWriter();
        w.PutU8(1); // kInt8Flag only, so the old format is selected
        w.PutI32(dim1);
        w.PutI32(dim2);
        w.PutU8(0); // empty_ (unused cell)
        for (int i = 0; i < dim1 * dim2; ++i)
        {
            w.PutU8(0);
        }
        w.PutU32((uint)numScales);
        for (int i = 0; i < numScales; ++i)
        {
            w.PutI32(BitConverter.SingleToInt32Bits(1.0f));
        }
        return w.Data;
    }

    // weightmatrix_test_helper.h: DeserializeWeightMatrix.
    internal static bool DeserializeWeightMatrix(byte[] blob, WeightMatrix m)
    {
        var fp = new TFile();
        fp.Open(blob);
        if (!m.DeSerialize(false, fp))
        {
            return false;
        }
        return fp.RemainingBytes == 0;
    }

    // Stands in for InitWeightsFloat(no, ni, false, range, randomizer) followed by
    // Serialize(false, fp): the serialized form of a float matrix of no x ni
    // weights, drawn like InitWeightsFloat does (row by row, each draw narrowed to
    // float, which Serialize widens to double). A null randomizer gives zeros.
    internal static byte[] MakeFloatWeightMatrix(int no, int ni, float range, TRand? randomizer)
    {
        var w = new WmWriter();
        w.PutU8(128); // kDoubleFlag
        w.PutI32(no);
        w.PutI32(ni);
        w.PutDouble(0.0); // empty_
        for (int i = 0; i < no; ++i)
        {
            for (int j = 0; j < ni; ++j)
            {
                float value = randomizer != null ? (float)randomizer.SignedRand(range) : 0f;
                w.PutDouble(value);
            }
        }
        return w.Data;
    }

    // Stands in for ConvertToInt() followed by Serialize(false, fp) on a float matrix
    // of no x ni weights given as a serialized float blob built by MakeFloatWeightMatrix.
    // The algorithm is ConvertToInt from weightmatrix.cpp (float arithmetic).
    internal static byte[] ConvertFloatBlobToInt(byte[] floatBlob, int no, int ni)
    {
        const int Int8Max = 127;
        var w = new WmWriter();
        w.PutU8(128 + 1); // kDoubleFlag | kInt8Flag
        w.PutI32(no);
        w.PutI32(ni);
        w.PutU8(0); // empty_
        var scales = new List<float>();
        var ints = new sbyte[no * ni];
        for (int t = 0; t < no; ++t)
        {
            var row = new float[ni];
            for (int f = 0; f < ni; ++f)
            {
                row[f] = (float)BitConverter.Int64BitsToDouble(BitConverter.ToInt64(floatBlob, 1 + 4 + 4 + 8 + (t * ni + f) * 8));
            }
            float maxAbs = 0;
            for (int f = 0; f < ni; ++f)
            {
                float absVal = Math.Abs(row[f]);
                if (absVal > maxAbs)
                {
                    maxAbs = absVal;
                }
            }
            float scale = maxAbs / Int8Max;
            scales.Add(scale / Int8Max);
            if (scale == 0.0f)
            {
                scale = 1.0f;
            }
            for (int f = 0; f < ni; ++f)
            {
                ints[t * ni + f] = (sbyte)Helpers.IntCastRounded(row[f] / scale);
            }
        }
        foreach (sbyte v in ints)
        {
            w.PutU8((byte)v);
        }
        w.PutU32((uint)scales.Count);
        foreach (float scale in scales)
        {
            // Serialize removes the factor applied in memory: value = scale * INT8_MAX.
            w.PutDouble(scale * Int8Max);
        }
        return w.Data;
    }

    // SHA-256 as lower-case hex.
    internal static string Sha(ReadOnlySpan<byte> data)
    {
        byte[] hash = SHA256.HashData(data);
        var sb = new StringBuilder(64);
        foreach (byte b in hash)
        {
            sb.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }

    // Hash of the weights as loaded: wi_ bytes in int mode, wf_ as little-endian floats otherwise.
    internal static string HashWeights(WeightMatrix m)
    {
        if (m.IsIntMode)
        {
            return Sha(System.Runtime.InteropServices.MemoryMarshal.AsBytes(m.Int8Weights));
        }
        return Sha(System.Runtime.InteropServices.MemoryMarshal.AsBytes(m.FloatWeights));
    }

    // Hash of scales_ as little-endian floats.
    internal static string HashScales(WeightMatrix m)
    {
        return Sha(System.Runtime.InteropServices.MemoryMarshal.AsBytes(m.Scales));
    }

    // The LCG of the native harnesses.
    internal static uint Next(ref ulong state)
    {
        state = unchecked(state * 6364136223846793005UL + 1442695040888963407UL);
        return (uint)(state >> 33);
    }

    // harness.cpp: NextFloat. Float in [-range, range].
    internal static float NextFloat(ref ulong state, int range)
    {
        uint r = Next(ref state);
        long mod = (long)range * 1000000 * 2 + 1;
        long v = (long)(r % (uint)mod) - (long)range * 1000000;
        return (float)v / 1000000.0f;
    }

    // harness.cpp: NextInt8.
    internal static sbyte NextInt8(ref ulong state)
    {
        uint r = Next(ref state);
        return (sbyte)((int)(r % 255u) - 127);
    }

    internal static byte[] FromHex(string hex)
    {
        var bytes = new byte[hex.Length / 2];
        for (int i = 0; i < bytes.Length; ++i)
        {
            bytes[i] = Convert.ToByte(hex.Substring(2 * i, 2), 16);
        }
        return bytes;
    }

    // Compares float bit patterns (the native files store int32 bit patterns).
    internal static void AssertBits(string[] fields, int offset, ReadOnlySpan<float> actual, string what)
    {
        if (fields.Length - offset != actual.Length)
        {
            Assert.Fail(what + ": expected " + (fields.Length - offset) + " values, got " + actual.Length + ".");
        }
        for (int i = 0; i < actual.Length; ++i)
        {
            int expectedBits = int.Parse(fields[offset + i], System.Globalization.CultureInfo.InvariantCulture);
            int actualBits = BitConverter.SingleToInt32Bits(actual[i]);
            if (expectedBits != actualBits)
            {
                Assert.Fail(what + ": element " + i + " expected bits " + expectedBits + ", got " + actualBits + ".");
            }
        }
    }
}
