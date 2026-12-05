// Differential tests for lstm/functions and the generic vector functions.
// The reference file is built by tests/native/functions/harness.cpp from
// upstream 5.5.5 with -DFAST_FLOAT. Floats are compared by bits only.
using System;
using System.IO;
using Tesseract.Arch;
using Tesseract.Lstm;
using Xunit.Abstractions;

namespace Tesseract.Tests.Lstm;

public sealed class FunctionsTests
{
    private readonly ITestOutputHelper output;

    public FunctionsTests(ITestOutputHelper output) => this.output = output;

    private static int ParseInt(string value) => int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

    private static float FloatFromBits(int bits) => BitConverter.Int32BitsToSingle(bits);

    private static int BitsFromFloat(float value) => BitConverter.SingleToInt32Bits(value);

    private static void AssertBits(int expectedBits, float actual, string what)
    {
        int actualBits = BitsFromFloat(actual);
        if (expectedBits != actualBits)
        {
            Assert.Fail(what + ": expected bits " + expectedBits + ", got " + actualBits + ".");
        }
    }

    private static float[] FloatsFromBits(string[] fields, int offset, int count)
    {
        var values = new float[count];
        for (int i = 0; i < count; ++i)
        {
            values[i] = FloatFromBits(ParseInt(fields[offset + i]));
        }
        return values;
    }

    // functions_test.cc: table values and scalar functions.
    [Fact]
    public void NativeFunctionsDifferential()
    {
        string? path = Environment.GetEnvironmentVariable("TESS_FUNCTIONS_EXPECTED");
        if (string.IsNullOrEmpty(path))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_FUNCTIONS_EXPECTED is required in CI.");
            output.WriteLine("Native reference is not available.");
            return;
        }
        Assert.Equal(4096, Functions.kTableSize);
        Assert.Equal(256f, Functions.kScaleFactor);
        Assert.Equal(4096, FunctionsTables.TanhTable.Length);
        Assert.Equal(4096, FunctionsTables.LogisticTable.Length);
        using var reader = new StreamReader(path);
        string? line;
        int tables = 0;
        int scalars = 0;
        int vectors = 0;
        while ((line = reader.ReadLine()) != null)
        {
            string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields[0] == "T")
            {
                int index = ParseInt(fields[1]);
                Assert.Equal(tables, index);
                AssertBits(ParseInt(fields[2]), FunctionsTables.TanhTable[index], "TanhTable[" + index + "]");
                AssertBits(ParseInt(fields[3]), FunctionsTables.LogisticTable[index], "LogisticTable[" + index + "]");
                tables++;
            }
            else if (fields[0] == "S")
            {
                float input = FloatFromBits(ParseInt(fields[1]));
                AssertBits(ParseInt(fields[2]), Functions.Tanh(input), "Tanh(" + input + ")");
                AssertBits(ParseInt(fields[3]), Functions.Logistic(input), "Logistic(" + input + ")");
                AssertBits(ParseInt(fields[4]), Functions.FFunc(input), "FFunc(" + input + ")");
                AssertBits(ParseInt(fields[5]), Functions.GFunc(input), "GFunc(" + input + ")");
                AssertBits(ParseInt(fields[6]), Functions.HFunc(input), "HFunc(" + input + ")");
                AssertBits(ParseInt(fields[7]), Functions.ClipFFunc(input), "ClipFFunc(" + input + ")");
                AssertBits(ParseInt(fields[8]), Functions.ClipGFunc(input), "ClipGFunc(" + input + ")");
                AssertBits(ParseInt(fields[9]), Functions.Relu(input), "Relu(" + input + ")");
                scalars++;
            }
            else if (fields[0] == "V")
            {
                ReplayVector(fields);
                vectors++;
            }
        }
        Assert.Equal(4096, tables);
        Assert.Equal(9116, scalars);
        Assert.Equal(509, vectors);
        output.WriteLine("Compared " + tables + " table entries, " + scalars + " scalar inputs and " + vectors + " vector cases bit by bit.");
    }

    // functions.h: vector helpers and simddetect.h: vector functions.
    private static void ReplayVector(string[] fields)
    {
        int helper = ParseInt(fields[1]);
        if (helper >= 0 && helper <= 5)
        {
            ReplayUnary(fields, helper);
        }
        else if (helper == 6 || helper == 7 || helper == 8)
        {
            ReplayFuncMultiply(fields, helper);
        }
        else if (helper == 9)
        {
            ReplaySoftmax(fields);
        }
        else if (helper == 10)
        {
            ReplayCopy(fields);
        }
        else if (helper == 11)
        {
            ReplayMultiplyInPlace(fields);
        }
        else if (helper == 12)
        {
            ReplayMultiplyAccumulate(fields);
        }
        else if (helper == 13)
        {
            ReplayZeroFloat(fields);
        }
        else if (helper == 14)
        {
            ReplayZeroInt8(fields);
        }
        else if (helper == 15)
        {
            ReplayClip(fields);
        }
        else if (helper == 16)
        {
            ReplayCodeInBinary(fields);
        }
        else if (helper >= 17 && helper <= 20)
        {
            ReplayVectorFunction(fields, helper);
        }
        else if (helper == 21)
        {
            ReplayFloatToInt8(fields);
        }
        else if (helper == 22)
        {
            ReplayRowDotProducts(fields);
        }
        else
        {
            throw new InvalidDataException("Unknown vector helper: " + helper);
        }
    }

    // functions.h: FuncInplace with ClipFFunc, ClipGFunc, Relu, FFunc, GFunc, HFunc.
    private static void ReplayUnary(string[] fields, int helper)
    {
        int length = ParseInt(fields[2]);
        float[] input = FloatsFromBits(fields, 3, length);
        float[] expected = FloatsFromBits(fields, 3 + length, length);
        float[] work = (float[])input.Clone();
        if (helper == 0)
        {
            Functions.FuncInplace(work, Functions.ClipFFunc);
        }
        else if (helper == 1)
        {
            Functions.FuncInplace(work, Functions.ClipGFunc);
        }
        else if (helper == 2)
        {
            Functions.FuncInplace(work, Functions.Relu);
        }
        else if (helper == 3)
        {
            Functions.FuncInplaceFFunc(work);
        }
        else if (helper == 4)
        {
            Functions.FuncInplaceGFunc(work);
        }
        else
        {
            Functions.FuncInplaceHFunc(work);
        }
        for (int i = 0; i < length; ++i)
        {
            AssertBits(BitsFromFloat(expected[i]), work[i], "FuncInplace helper " + helper + " index " + i);
        }
    }

    // functions.h: FuncMultiply and FuncMultiply<HFunc>.
    private static void ReplayFuncMultiply(string[] fields, int helper)
    {
        int length = ParseInt(fields[2]);
        float[] u = FloatsFromBits(fields, 3, length);
        float[] v = FloatsFromBits(fields, 3 + length, length);
        float[] expected = FloatsFromBits(fields, 3 + 2 * length, length);
        float[] work = new float[length];
        if (helper == 6)
        {
            Functions.FuncMultiply(u, v, work, Functions.Relu);
        }
        else if (helper == 7)
        {
            Functions.FuncMultiplyHFunc(u, v, work);
        }
        else
        {
            float[] aliased = (float[])v.Clone();
            Functions.FuncMultiplyHFunc(u, aliased, aliased);
            work = aliased;
        }
        for (int i = 0; i < length; ++i)
        {
            AssertBits(BitsFromFloat(expected[i]), work[i], "FuncMultiply helper " + helper + " index " + i);
        }
    }

    // functions.h: SoftmaxInPlace.
    private static void ReplaySoftmax(string[] fields)
    {
        int length = ParseInt(fields[2]);
        float[] input = FloatsFromBits(fields, 3, length);
        float[] expected = FloatsFromBits(fields, 3 + length, length);
        float[] work = (float[])input.Clone();
        Functions.SoftmaxInPlace(work);
        for (int i = 0; i < length; ++i)
        {
            AssertBits(BitsFromFloat(expected[i]), work[i], "SoftmaxInPlace index " + i);
        }
    }

    // functions.h: CopyVector.
    private static void ReplayCopy(string[] fields)
    {
        int length = ParseInt(fields[2]);
        float[] src = FloatsFromBits(fields, 3, length);
        float[] expected = FloatsFromBits(fields, 3 + length, length);
        float[] work = new float[length];
        Functions.CopyVector(src, work);
        for (int i = 0; i < length; ++i)
        {
            AssertBits(BitsFromFloat(expected[i]), work[i], "CopyVector index " + i);
        }
    }

    // functions.h: MultiplyVectorsInPlace.
    private static void ReplayMultiplyInPlace(string[] fields)
    {
        int length = ParseInt(fields[2]);
        float[] src = FloatsFromBits(fields, 3, length);
        float[] work = FloatsFromBits(fields, 3 + length, length);
        float[] expected = FloatsFromBits(fields, 3 + 2 * length, length);
        Functions.MultiplyVectorsInPlace(src, work);
        for (int i = 0; i < length; ++i)
        {
            AssertBits(BitsFromFloat(expected[i]), work[i], "MultiplyVectorsInPlace index " + i);
        }
    }

    // functions.h: MultiplyAccumulate.
    private static void ReplayMultiplyAccumulate(string[] fields)
    {
        int length = ParseInt(fields[2]);
        float[] u = FloatsFromBits(fields, 3, length);
        float[] v = FloatsFromBits(fields, 3 + length, length);
        float[] work = FloatsFromBits(fields, 3 + 2 * length, length);
        float[] expected = FloatsFromBits(fields, 3 + 3 * length, length);
        Functions.MultiplyAccumulate(u, v, work);
        for (int i = 0; i < length; ++i)
        {
            AssertBits(BitsFromFloat(expected[i]), work[i], "MultiplyAccumulate index " + i);
        }
    }

    // functions.h: ZeroVector for float.
    private static void ReplayZeroFloat(string[] fields)
    {
        int length = ParseInt(fields[2]);
        float[] expected = FloatsFromBits(fields, 3, length);
        float[] work = new float[length];
        for (int i = 0; i < length; ++i)
        {
            work[i] = 12345f;
        }
        Functions.ZeroVector(work);
        for (int i = 0; i < length; ++i)
        {
            AssertBits(BitsFromFloat(expected[i]), work[i], "ZeroVector float index " + i);
        }
    }

    // functions.h: ZeroVector for int8_t.
    private static void ReplayZeroInt8(string[] fields)
    {
        int length = ParseInt(fields[2]);
        var work = new sbyte[length];
        for (int i = 0; i < length; ++i)
        {
            work[i] = 99;
        }
        Functions.ZeroVector(work);
        for (int i = 0; i < length; ++i)
        {
            Assert.Equal(ParseInt(fields[3 + i]), (int)work[i]);
        }
    }

    // functions.h: ClipVector.
    private static void ReplayClip(string[] fields)
    {
        int length = ParseInt(fields[2]);
        float lower = FloatFromBits(ParseInt(fields[3]));
        float upper = FloatFromBits(ParseInt(fields[4]));
        float[] work = FloatsFromBits(fields, 5, length);
        float[] expected = FloatsFromBits(fields, 5 + length, length);
        Functions.ClipVector(work, lower, upper);
        for (int i = 0; i < length; ++i)
        {
            AssertBits(BitsFromFloat(expected[i]), work[i], "ClipVector index " + i);
        }
    }

    // functions.h: CodeInBinary.
    private static void ReplayCodeInBinary(string[] fields)
    {
        int length = ParseInt(fields[2]);
        int nf = ParseInt(fields[3]);
        float[] work = FloatsFromBits(fields, 4, length);
        float[] expected = FloatsFromBits(fields, 4 + length, length);
        Functions.CodeInBinary(work, nf);
        for (int i = 0; i < length; ++i)
        {
            AssertBits(BitsFromFloat(expected[i]), work[i], "CodeInBinary index " + i);
        }
    }

    // simddetect.h: TanhVector and LogisticVector, in place and out of place.
    private static void ReplayVectorFunction(string[] fields, int helper)
    {
        int length = ParseInt(fields[2]);
        float[] input = FloatsFromBits(fields, 3, length);
        float[] expected = FloatsFromBits(fields, 3 + length, length);
        float[] work = new float[length];
        if (helper == 17)
        {
            SimdDetect.TanhVector(input, work);
        }
        else if (helper == 18)
        {
            work = (float[])input.Clone();
            SimdDetect.TanhVector(work, work);
        }
        else if (helper == 19)
        {
            SimdDetect.LogisticVector(input, work);
        }
        else
        {
            work = (float[])input.Clone();
            SimdDetect.LogisticVector(work, work);
        }
        for (int i = 0; i < length; ++i)
        {
            AssertBits(BitsFromFloat(expected[i]), work[i], "VectorFunction helper " + helper + " index " + i);
        }
    }

    // simddetect.h: FloatToInt8Vector.
    private static void ReplayFloatToInt8(string[] fields)
    {
        int length = ParseInt(fields[2]);
        float[] input = FloatsFromBits(fields, 3, length);
        var work = new sbyte[length];
        SimdDetect.FloatToInt8Vector(input, work);
        for (int i = 0; i < length; ++i)
        {
            Assert.Equal(ParseInt(fields[3 + length + i]), (int)work[i]);
        }
    }

    // simddetect.h: RowDotProducts.
    private static void ReplayRowDotProducts(string[] fields)
    {
        int numRows = ParseInt(fields[2]);
        int wStride = ParseInt(fields[3]);
        int n = ParseInt(fields[4]);
        int wCount = numRows * wStride;
        float[] w = FloatsFromBits(fields, 5, wCount);
        float[] u = FloatsFromBits(fields, 5 + wCount, n);
        float[] expected = FloatsFromBits(fields, 5 + wCount + n, numRows);
        float[] work = new float[numRows];
        SimdDetect.RowDotProducts(w, wStride, numRows, u, work);
        for (int i = 0; i < numRows; ++i)
        {
            AssertBits(BitsFromFloat(expected[i]), work[i], "RowDotProducts row " + i);
        }
    }
}
