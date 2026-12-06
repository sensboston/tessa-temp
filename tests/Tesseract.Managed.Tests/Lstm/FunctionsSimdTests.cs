// Tests of the vector helpers of Lstm/FunctionsSimd.cs: every result must be bit-equal to the
// scalar code (Functions.Tanh, Functions.Logistic, the scalar loops, FloatToInt8VectorGeneric)
// for edge inputs: negative zero, the table boundaries and their neighbours, values far outside
// the table, tiny and denormal values, ties of the rounding, and lengths that exercise the
// vector bodies and the scalar tails.
using System;
using System.Collections.Generic;
using System.Linq;
using Tesseract.Arch;
using Tesseract.Lstm;

namespace Tesseract.Tests.Lstm;

public sealed class FunctionsSimdTests
{
    private static List<float> EdgeValues()
    {
        var values = new List<float>
        {
            0f, -0f, float.Epsilon, -float.Epsilon, 1e-30f, -1e-30f, 1e-8f, -1e-8f, 1f, -1f, 0.5f, -0.5f,
            1e10f, -1e10f, 1e30f, -1e30f, float.MaxValue, -float.MaxValue, float.PositiveInfinity, float.NegativeInfinity,
        };
        float limit = (Functions.kTableSize - 1) / Functions.kScaleFactor;
        for (int k = 0; k <= Functions.kTableSize + 1; ++k)
        {
            float x = k / Functions.kScaleFactor;
            foreach (float v in new[] { x, MathF.BitIncrement(x), MathF.BitDecrement(x) })
            {
                values.Add(v);
                values.Add(-v);
            }
        }
        values.Add(limit);
        values.Add(MathF.BitDecrement(limit));
        values.Add(MathF.BitIncrement(limit));
        values.Add(-limit);
        values.Add(-MathF.BitDecrement(limit));
        var rnd = new Random(7);
        for (int i = 0; i < 20000; ++i)
        {
            values.Add((float)((rnd.NextDouble() * 2.0 - 1.0) * Math.Pow(10.0, rnd.Next(-6, 3))));
        }
        return values;
    }

    private static void AssertBits(ReadOnlySpan<float> expected, ReadOnlySpan<float> actual, ReadOnlySpan<float> input, string label)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (int i = 0; i < expected.Length; ++i)
        {
            Assert.True(BitConverter.SingleToInt32Bits(expected[i]) == BitConverter.SingleToInt32Bits(actual[i]),
                        label + " input " + input[i].ToString("R") + " (" + i + "): " + actual[i].ToString("R") + " instead of " + expected[i].ToString("R"));
        }
    }

    // Runs the check over all values, in pieces of every length up to 40 and at a few offsets.
    private static void ForPieces(float[] all, Action<float[]> check)
    {
        for (int length = 0; length <= 40; ++length)
        {
            for (int offset = 0; offset < 3; ++offset)
            {
                for (int start = offset; start + length <= all.Length && start < offset + 4000; start += 997)
                {
                    float[] piece = new float[length];
                    Array.Copy(all, start, piece, 0, length);
                    check(piece);
                }
            }
        }
        // The whole array in one call.
        check(all);
    }

    [Fact]
    public void TanhVectorIsBitEqualToScalar()
    {
        float[] all = EdgeValues().ToArray();
        ForPieces(all, input =>
        {
            float[] expected = new float[input.Length];
            for (int i = 0; i < input.Length; ++i)
            {
                expected[i] = Functions.Tanh(input[i]);
            }
            float[] actual = new float[input.Length];
            FunctionsSimd.TanhVector(input, actual);
            AssertBits(expected, actual, input, "Tanh");
            float[] inPlace = (float[])input.Clone();
            FunctionsSimd.TanhVector(inPlace, inPlace);
            AssertBits(expected, inPlace, input, "Tanh in place");
        });
    }

    [Fact]
    public void LogisticVectorIsBitEqualToScalar()
    {
        float[] all = EdgeValues().ToArray();
        ForPieces(all, input =>
        {
            float[] expected = new float[input.Length];
            for (int i = 0; i < input.Length; ++i)
            {
                expected[i] = Functions.Logistic(input[i]);
            }
            float[] actual = new float[input.Length];
            FunctionsSimd.LogisticVector(input, actual);
            AssertBits(expected, actual, input, "Logistic");
            float[] inPlace = (float[])input.Clone();
            FunctionsSimd.LogisticVector(inPlace, inPlace);
            AssertBits(expected, inPlace, input, "Logistic in place");
        });
    }

    [Fact]
    public void SelectedFunctionsAreTheVectorOnesAndEqualTheGenericOnes()
    {
        float[] input = EdgeValues().ToArray();
        float[] a = new float[input.Length];
        float[] b = new float[input.Length];
        SimdDetect.TanhVector(input, a);
        SimdDetect.TanhVectorGeneric(input, b);
        AssertBits(b, a, input, "TanhVector");
        SimdDetect.LogisticVector(input, a);
        SimdDetect.LogisticVectorGeneric(input, b);
        AssertBits(b, a, input, "LogisticVector");
    }

    [Fact]
    public void FloatToInt8VectorIsEqualToScalar()
    {
        var values = EdgeValues();
        // The ties of the rounding: (k + 0.5) / 127 and its neighbours, the clip edges.
        for (int k = -130; k <= 130; ++k)
        {
            float x = (k + 0.5f) / 127f;
            values.Add(x);
            values.Add(MathF.BitIncrement(x));
            values.Add(MathF.BitDecrement(x));
            values.Add(k / 127f);
            values.Add(MathF.BitIncrement(k / 127f));
            values.Add(MathF.BitDecrement(k / 127f));
        }
        float[] all = values.Where(v => float.IsFinite(v)).ToArray();
        ForPieces(all, input =>
        {
            sbyte[] expected = new sbyte[input.Length];
            SimdDetect.FloatToInt8VectorGeneric(input, expected);
            sbyte[] actual = new sbyte[input.Length];
            FunctionsSimd.FloatToInt8Vector(input, actual);
            for (int i = 0; i < input.Length; ++i)
            {
                Assert.True(expected[i] == actual[i], "FloatToInt8 input " + input[i].ToString("R") + ": " + actual[i] + " instead of " + expected[i]);
            }
        });
    }

    [Fact]
    public void MultiplyAndAccumulateAndClipAreBitEqualToScalar()
    {
        var rnd = new Random(11);
        var edge = new List<float> { 0f, -0f, 1f, -1f, 100f, -100f, 99.99999f, -99.99999f, 100.00001f, -100.00001f, 1e30f, -1e30f, 1e-30f, float.Epsilon };
        for (int length = 0; length <= 40; ++length)
        {
            for (int rep = 0; rep < 50; ++rep)
            {
                float[] u = new float[length];
                float[] v = new float[length];
                float[] o = new float[length];
                for (int i = 0; i < length; ++i)
                {
                    u[i] = rep % 2 == 0 ? edge[rnd.Next(edge.Count)] : (float)(rnd.NextDouble() * 400 - 200);
                    v[i] = rep % 3 == 0 ? edge[rnd.Next(edge.Count)] : (float)(rnd.NextDouble() * 4 - 2);
                    o[i] = rep % 5 == 0 ? edge[rnd.Next(edge.Count)] : (float)(rnd.NextDouble() * 400 - 200);
                }
                float[] e1 = (float[])o.Clone();
                float[] a1 = (float[])o.Clone();
                Functions.MultiplyVectorsInPlaceScalar(u, e1);
                FunctionsSimd.MultiplyVectorsInPlace(u, a1);
                AssertBits(e1, a1, o, "MultiplyVectorsInPlace");
                float[] e2 = (float[])o.Clone();
                float[] a2 = (float[])o.Clone();
                Functions.MultiplyAccumulateScalar(u, v, e2);
                FunctionsSimd.MultiplyAccumulate(u, v, a2);
                AssertBits(e2, a2, o, "MultiplyAccumulate");
                float[] e3 = (float[])u.Clone();
                float[] a3 = (float[])u.Clone();
                Functions.ClipVectorScalar(e3, -100f, 100f);
                FunctionsSimd.ClipVector(a3, -100f, 100f);
                AssertBits(e3, a3, u, "ClipVector");
            }
        }
    }
}
