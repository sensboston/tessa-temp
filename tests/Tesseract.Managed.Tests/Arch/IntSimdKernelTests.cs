// Tests of the SIMD int8 kernels of Arch/IntSimdKernels.cs against the generic
// IntSimdMatrix.MatrixDotVector (port of intsimdmatrix.cpp). The floats are
// compared by bits. Every kernel that runs on this machine is tested.
using System;
using System.Diagnostics;
using Tesseract.Arch;
using Xunit.Abstractions;

namespace Tesseract.Tests.Arch;

public sealed class IntSimdKernelTests
{
    private readonly ITestOutputHelper output;

    public IntSimdKernelTests(ITestOutputHelper output) => this.output = output;

    // Kernels that apply the sign of the weight to the input (and AVX2 / AVX-512BW, with a 16 bit
    // intermediate) need the inputs in [-127, 127]: negating -128 wraps.
    private static bool NeedsSymmetricInputs(IntSimdMatrix k)
    {
        return k.name == "avx2" || k.name == "avx512bw" || k.name == "avxvnni";
    }

    private static void Fill(Random rnd, sbyte[] a, int mode, bool allowMinValue)
    {
        for (int i = 0; i < a.Length; ++i)
        {
            switch (mode)
            {
                case 0:
                    a[i] = (sbyte)rnd.Next(-127, 128);
                    break;
                case 1:
                    a[i] = 127;
                    break;
                case 2:
                    a[i] = -127;
                    break;
                case 3:
                    a[i] = 0;
                    break;
                case 4:
                    a[i] = (rnd.Next(2) == 0) ? (sbyte)127 : (sbyte)-127;
                    break;
                default:
                    a[i] = (sbyte)rnd.Next(allowMinValue ? -128 : -127, 128);
                    break;
            }
        }
    }

    private static void Compare(IntSimdMatrix k, int numOut, int numIn, int wMode, int uMode, Random rnd)
    {
        int dim2 = numIn + 1;
        sbyte[] w = new sbyte[numOut * dim2];
        // Weights may use the whole int8 range, the inputs only for the exact kernels.
        Fill(rnd, w, wMode, true);
        sbyte[] u = new sbyte[numIn];
        Fill(rnd, u, uMode, !NeedsSymmetricInputs(k));
        float[] scales = new float[numOut];
        for (int i = 0; i < numOut; ++i)
        {
            scales[i] = (float)((rnd.NextDouble() * 2.0 - 0.2) * 0.001);
        }
        float[] expected = new float[numOut];
        IntSimdMatrix.MatrixDotVector(w, scales, u, expected);
        sbyte[] shaped = k.Init(w, numOut, dim2);
        float[] actual = new float[numOut];
        k.matrixDotVectorFunction!(numOut, dim2, shaped, scales, u, actual);
        for (int i = 0; i < numOut; ++i)
        {
            if (BitConverter.SingleToInt32Bits(expected[i]) != BitConverter.SingleToInt32Bits(actual[i]))
            {
                Assert.Fail(k.name + ": numOut=" + numOut + " numIn=" + numIn + " wMode=" + wMode + " uMode=" + uMode + " row " + i + ": expected " + expected[i] + ", got " + actual[i]);
            }
        }
    }

    [Fact]
    public void EveryKernelEqualsGenericOnAllSmallDims()
    {
        foreach (IntSimdMatrix k in IntSimdMatrix.AvailableKernels)
        {
            output.WriteLine("kernel " + k.name);
            Random rnd = new Random(12345);
            for (int numOut = 1; numOut <= 100; ++numOut)
            {
                for (int numIn = 0; numIn <= 100; ++numIn)
                {
                    Compare(k, numOut, numIn, 0, 0, rnd);
                }
            }
        }
    }

    [Fact]
    public void EveryKernelEqualsGenericOnEdgeValues()
    {
        int[] outs = { 1, 3, 4, 7, 8, 15, 16, 17, 31, 32, 33, 63, 64, 65, 100, 129, 257 };
        int[] ins = { 0, 1, 2, 3, 4, 5, 31, 32, 33, 63, 64, 65, 127, 128, 129, 300, 1025 };
        foreach (IntSimdMatrix k in IntSimdMatrix.AvailableKernels)
        {
            Random rnd = new Random(777);
            foreach (int numOut in outs)
            {
                foreach (int numIn in ins)
                {
                    for (int wMode = 0; wMode <= 5; ++wMode)
                    {
                        for (int uMode = 0; uMode <= 5; ++uMode)
                        {
                            Compare(k, numOut, numIn, wMode, uMode, rnd);
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void MinimumWeightTimesMaximumInputDoesNotSaturate()
    {
        // The worst case of the 16 bit pair sums: weights -128 and inputs of the opposite sign.
        foreach (IntSimdMatrix k in IntSimdMatrix.AvailableKernels)
        {
            foreach (int numIn in new[] { 4, 5, 64, 1000 })
            {
                int numOut = 37;
                int dim2 = numIn + 1;
                foreach (sbyte wv in new sbyte[] { -128, 127, -127 })
                {
                    foreach (sbyte uv in new sbyte[] { -127, 127 })
                    {
                        sbyte[] w = new sbyte[numOut * dim2];
                        Array.Fill(w, wv);
                        sbyte[] u = new sbyte[numIn];
                        Array.Fill(u, uv);
                        float[] scales = new float[numOut];
                        Array.Fill(scales, 0.0123f);
                        float[] expected = new float[numOut];
                        float[] actual = new float[numOut];
                        IntSimdMatrix.MatrixDotVector(w, scales, u, expected);
                        k.matrixDotVectorFunction!(numOut, dim2, k.Init(w, numOut, dim2), scales, u, actual);
                        Assert.Equal(expected, actual);
                    }
                }
            }
        }
    }

    [Fact]
    public void ExactKernelsAcceptMinimumInput()
    {
        foreach (IntSimdMatrix k in IntSimdMatrix.AvailableKernels)
        {
            if (NeedsSymmetricInputs(k))
            {
                continue;
            }
            Random rnd = new Random(99);
            for (int numOut = 1; numOut <= 40; ++numOut)
            {
                for (int numIn = 0; numIn <= 40; ++numIn)
                {
                    Compare(k, numOut, numIn, 5, 5, rnd);
                }
            }
        }
    }

    [Fact]
    public void RoundingIsIdentityAndSelectionWorks()
    {
        foreach (IntSimdMatrix k in IntSimdMatrix.AvailableKernels)
        {
            Assert.Equal(13, k.RoundInputs(13));
            Assert.Equal(13, k.RoundOutputs(13));
        }
        Assert.NotNull(IntSimdMatrix.FindKernel("portable"));
        Assert.Null(IntSimdMatrix.FindKernel("generic"));
        Assert.NotNull(IntSimdMatrix.SelectBest());
        output.WriteLine("best kernel: " + IntSimdMatrix.SelectBest()!.name);
    }

    // Micro benchmark, only with TESSERACT_BENCH=1. Typical sizes of the LSTM gates
    // (ns outputs, ni + ns inputs) and of fully connected layers.
    [Fact]
    public void MicroBenchmark()
    {
        if (Environment.GetEnvironmentVariable("TESSERACT_BENCH") != "1")
        {
            return;
        }
        (string, int, int)[] shapes = { ("gate 48 x 112", 48, 111), ("gate 96 x 224", 96, 223), ("gate 128 x 320", 128, 319), ("fc 111 x 129", 111, 128), ("fc 256 x 512", 256, 512) };
        Random rnd = new Random(5);
        foreach ((string label, int numOut, int numIn) in shapes)
        {
            int dim2 = numIn + 1;
            sbyte[] w = new sbyte[numOut * dim2];
            Fill(rnd, w, 0, false);
            sbyte[] u = new sbyte[numIn];
            Fill(rnd, u, 0, false);
            float[] scales = new float[numOut];
            Array.Fill(scales, 0.001f);
            float[] v = new float[numOut];
            int iters = 200000;
            IntSimdMatrix.MatrixDotVector(w, scales, u, v);
            Stopwatch sw = Stopwatch.StartNew();
            for (int i = 0; i < iters; ++i)
            {
                IntSimdMatrix.MatrixDotVector(w, scales, u, v);
            }
            double generic = sw.Elapsed.TotalMilliseconds * 1e6 / iters;
            string line = label + ": generic " + generic.ToString("F0") + " ns";
            foreach (IntSimdMatrix k in IntSimdMatrix.AvailableKernels)
            {
                sbyte[] shaped = k.Init(w, numOut, dim2);
                k.matrixDotVectorFunction!(numOut, dim2, shaped, scales, u, v);
                sw.Restart();
                for (int i = 0; i < iters; ++i)
                {
                    k.matrixDotVectorFunction!(numOut, dim2, shaped, scales, u, v);
                }
                double t = sw.Elapsed.TotalMilliseconds * 1e6 / iters;
                line += ", " + k.name + " " + t.ToString("F0") + " ns (" + (generic / t).ToString("F1") + "x)";
            }
            output.WriteLine(line);
        }
    }

    // End to end timing of recognizing one block image, only with TESSERACT_BENCH=1 and TESS_CORPUS_DIR.
    [Fact]
    public void RecognizeBenchmark()
    {
        string? corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        if (Environment.GetEnvironmentVariable("TESSERACT_BENCH") != "1" || corpus == null)
        {
            return;
        }
        IntSimdMatrix? saved = IntSimdMatrix.intSimdMatrix;
        try
        {
            string tessdata = System.IO.Path.Combine(corpus, "models", "tessdata_fast");
            string image = System.IO.Path.Combine(corpus, "blocks", "deslant.tif");
            string? firstText = null;
            long kernelTicks = 0;
            long kernelCalls = 0;
            IntSimdMatrix.MatrixDotVectorFunction? inner = saved?.matrixDotVectorFunction;
            if (saved != null && inner != null)
            {
                saved.matrixDotVectorFunction = (d1, d2, wi, sc, u, v) =>
                {
                    long t0 = Stopwatch.GetTimestamp();
                    inner(d1, d2, wi, sc, u, v);
                    kernelTicks += Stopwatch.GetTimestamp() - t0;
                    kernelCalls++;
                };
            }
            foreach (IntSimdMatrix? kernel in new IntSimdMatrix?[] { null, saved })
            {
                IntSimdMatrix.intSimdMatrix = kernel;
                using var api = new TessBaseApi();
                Assert.Equal(0, api.Init(tessdata, "eng", OcrEngineMode.OEM_LSTM_ONLY));
                api.SetPageSegMode(PageSegMode.PSM_SINGLE_BLOCK);
                Leptonica.Pix pix = Leptonica.Pix.Read(image);
                double best = double.MaxValue;
                double sum = 0;
                for (int i = 0; i < 40; ++i)
                {
                    api.SetImage(pix);
                    Stopwatch sw = Stopwatch.StartNew();
                    Assert.Equal(0, api.Recognize());
                    best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
                    if (i >= 10)
                    {
                        sum += sw.Elapsed.TotalMilliseconds;
                    }
                    string text = api.GetUTF8Text() ?? string.Empty;
                    firstText ??= text;
                    Assert.Equal(firstText, text);
                }
                output.WriteLine("recognize " + (kernel == null ? "generic" : kernel.name) + ": best of 40 = " + best.ToString("F1") + " ms, mean of last 30 " + (sum / 30).ToString("F1") + " ms, text length " + firstText!.Length + ", kernel calls " + kernelCalls + ", kernel ms " + (kernelTicks * 1000.0 / Stopwatch.Frequency).ToString("F1"));
            }
        }
        finally
        {
            IntSimdMatrix.intSimdMatrix = saved;
        }
    }
}
