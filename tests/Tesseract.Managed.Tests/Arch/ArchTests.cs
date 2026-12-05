// Differential tests for arch/dotproduct, arch/intsimdmatrix and the
// generic selection in arch/simddetect. The reference file is built by
// tests/native/functions/harness.cpp from upstream 5.5.5 with -DFAST_FLOAT.
// Floats are compared by bits only.
using System;
using System.IO;
using Tesseract.Arch;
using Xunit.Abstractions;

namespace Tesseract.Tests.Arch;

public sealed class ArchTests
{
    private readonly ITestOutputHelper output;

    public ArchTests(ITestOutputHelper output) => this.output = output;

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

    // harness.cpp: Next. The same LCG as in M0.5.
    private static uint Next(ref ulong state)
    {
        state = unchecked(state * 6364136223846793005UL + 1442695040888963407UL);
        return (uint)(state >> 33);
    }

    // harness.cpp: NextFloatDot. Float in [-4, 4].
    private static float NextFloatDot(ref ulong state)
    {
        uint r = Next(ref state);
        int v = (int)(r % 8000001u) - 4000000;
        return (float)v / 1000000f;
    }

    // harness.cpp: NextInt8.
    private static sbyte NextInt8(ref ulong state)
    {
        uint r = Next(ref state);
        return (sbyte)((int)(r % 255u) - 127);
    }

    // harness.cpp: NextScale.
    private static float NextScale(ref ulong state)
    {
        uint r = Next(ref state);
        int v = (int)(r % 2000u) + 1;
        return (float)v / 100000f;
    }

    // simddetect.cpp: DotProductGeneric and intsimdmatrix.cpp: MatrixDotVector.
    [Fact]
    public void NativeArchDifferential()
    {
        string? path = Environment.GetEnvironmentVariable("TESS_FUNCTIONS_EXPECTED");
        if (string.IsNullOrEmpty(path))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_FUNCTIONS_EXPECTED is required in CI.");
            output.WriteLine("Native reference is not available.");
            return;
        }
        using var reader = new StreamReader(path);
        string? line;
        int dots = 0;
        int matrices = 0;
        int extremes = 0;
        while ((line = reader.ReadLine()) != null)
        {
            string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields[0] == "D")
            {
                ReplayDotProduct(fields);
                dots++;
            }
            else if (fields[0] == "M")
            {
                ReplayIntMatrix(fields);
                matrices++;
            }
            else if (fields[0] == "X")
            {
                ReplayExtremeMatrix(fields);
                extremes++;
            }
        }
        Assert.Equal(1101, dots);
        Assert.Equal(300, matrices);
        Assert.Equal(100, extremes);
        output.WriteLine("Compared " + dots + " dot products, " + matrices + " int8 matrices and " + extremes + " extreme matrices bit by bit.");
    }

    // simddetect.cpp: DotProductGeneric for lengths 0..1100.
    private static void ReplayDotProduct(string[] fields)
    {
        int n = ParseInt(fields[1]);
        int expectedBits = ParseInt(fields[2]);
        ulong state = 0xC0FFEEUL + (ulong)n;
        var u = new float[n];
        var v = new float[n];
        for (int i = 0; i < n; ++i)
        {
            u[i] = NextFloatDot(ref state);
        }
        for (int i = 0; i < n; ++i)
        {
            v[i] = NextFloatDot(ref state);
        }
        AssertBits(expectedBits, DotProduct.DotProductGeneric(u, v), "DotProductGeneric n=" + n);
        AssertBits(expectedBits, SimdDetect.DotProduct(u, v), "SimdDetect.DotProduct n=" + n);
    }

    // intsimdmatrix.cpp: IntSimdMatrix::MatrixDotVector for random matrices.
    private static void ReplayIntMatrix(string[] fields)
    {
        int caseIndex = ParseInt(fields[1]);
        int numOut = ParseInt(fields[2]);
        int numIn = ParseInt(fields[3]);
        ulong state = 0xBADC0DEUL + (ulong)caseIndex;
        int stride = numIn + 1;
        var w = new sbyte[numOut * stride];
        for (int i = 0; i < numOut; ++i)
        {
            for (int j = 0; j < stride; ++j)
            {
                w[i * stride + j] = NextInt8(ref state);
            }
        }
        var u = new sbyte[numIn];
        for (int i = 0; i < numIn; ++i)
        {
            u[i] = NextInt8(ref state);
        }
        var scales = new float[numOut];
        for (int i = 0; i < numOut; ++i)
        {
            scales[i] = NextScale(ref state);
        }
        var v = new float[numOut];
        IntSimdMatrix.MatrixDotVector(w, scales, u, v);
        for (int i = 0; i < numOut; ++i)
        {
            AssertBits(ParseInt(fields[4 + i]), v[i], "MatrixDotVector case " + caseIndex + " row " + i);
        }
    }

    // intsimdmatrix_test.cc: extreme weights and inputs.
    private static void ReplayExtremeMatrix(string[] fields)
    {
        int weight = ParseInt(fields[1]);
        int input = ParseInt(fields[2]);
        int numOut = ParseInt(fields[3]);
        int numIn = ParseInt(fields[4]);
        int stride = numIn + 1;
        var w = new sbyte[numOut * stride];
        for (int i = 0; i < w.Length; ++i)
        {
            w[i] = (sbyte)weight;
        }
        var u = new sbyte[numIn];
        for (int i = 0; i < numIn; ++i)
        {
            u[i] = (sbyte)input;
        }
        var scales = new float[numOut];
        for (int i = 0; i < numOut; ++i)
        {
            scales[i] = 1f;
        }
        var v = new float[numOut];
        IntSimdMatrix.MatrixDotVector(w, scales, u, v);
        for (int i = 0; i < numOut; ++i)
        {
            AssertBits(ParseInt(fields[5 + i]), v[i], "Extreme MatrixDotVector row " + i);
        }
    }

    // simddetect.cpp: SIMDDetect::Update with the dotproduct option.
    [Fact]
    public void DotProductOptionSelectsGeneric()
    {
        string saved = SimdDetect.dotproduct;
        try
        {
            SimdDetect.dotproduct = "auto";
            SimdDetect.Update();
            Assert.Equal("generic", SimdDetect.dotproduct);
            float[] u = { 1f, 2f, 3f };
            float[] v = { 4f, 5f, 6f };
            Assert.Equal(DotProduct.DotProductGeneric(u, v), SimdDetect.DotProduct(u, v));
            SimdDetect.dotproduct = "generic";
            SimdDetect.Update();
            Assert.Equal("generic", SimdDetect.dotproduct);
            Assert.Equal(DotProduct.DotProductGeneric(u, v), SimdDetect.DotProduct(u, v));
            SimdDetect.dotproduct = "unsupported";
            SimdDetect.Update();
            Assert.Equal("generic", SimdDetect.dotproduct);
            Assert.Equal(DotProduct.DotProductGeneric(u, v), SimdDetect.DotProduct(u, v));
            Assert.Null(IntSimdMatrix.intSimdMatrix);
        }
        finally
        {
            SimdDetect.dotproduct = saved;
            SimdDetect.Update();
        }
    }

    // intsimdmatrix.h: Roundup, RoundInputs and RoundOutputs.
    [Fact]
    public void RoundupMatchesUpstream()
    {
        Assert.Equal(8, IntSimdMatrix.Roundup(5, 4));
        Assert.Equal(4, IntSimdMatrix.Roundup(4, 4));
        Assert.Equal(0, IntSimdMatrix.Roundup(0, 4));
        var matrix = new IntSimdMatrix(null, 1, 1, 1, 1);
        Assert.Equal(7, matrix.RoundInputs(7));
        Assert.Equal(7, matrix.RoundOutputs(7));
        Assert.Equal(0f, DotProduct.DotProductGeneric(Array.Empty<float>(), Array.Empty<float>()));
    }
}
