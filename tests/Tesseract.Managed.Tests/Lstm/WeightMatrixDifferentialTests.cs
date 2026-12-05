// Differential tests for lstm/weightmatrix on random matrices (M1.3 (a)).
// The reference file is built by tests/native/weightmatrix/harness.cpp from the
// real upstream 5.5.5 weightmatrix.cpp, intsimdmatrix.cpp, dotproduct.cpp and
// simddetect.cpp (generic selection, -DFAST_FLOAT, -ffp-contract=off). Matrices are
// made and serialized by the real code, then deserialized by both sides. Loaded
// state is compared by SHA-256, products and MultiplyAccumulate by float bits.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Tesseract.CCUtil;
using Tesseract.Lstm;
using Xunit.Abstractions;
using static Tesseract.Tests.Lstm.WeightMatrixTestHelper;

namespace Tesseract.Tests.Lstm;

public sealed class WeightMatrixDifferentialTests
{
    private readonly ITestOutputHelper output;

    public WeightMatrixDifferentialTests(ITestOutputHelper output) => this.output = output;

    private static int ParseInt(string value) => int.Parse(value, CultureInfo.InvariantCulture);

    // Returns the path of the expected file, or null when the test is skipped locally.
    private string? ReferenceFile()
    {
        string? dir = Environment.GetEnvironmentVariable("TESS_WEIGHTMATRIX_REFERENCE");
        if (string.IsNullOrEmpty(dir))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_WEIGHTMATRIX_REFERENCE is required in CI.");
            output.WriteLine("Native reference is not available.");
            return null;
        }
        string path = Path.Combine(dir, "weightmatrix-expected.txt");
        Assert.True(File.Exists(path), "Missing " + path);
        return path;
    }

    // Loads a blob; the harness records the state after the call, also after a failed one.
    private static (WeightMatrix Matrix, bool Ok, int Remaining) Load(byte[] blob, bool training)
    {
        var fp = new TFile();
        fp.Open(blob);
        var m = new WeightMatrix();
        bool ok = m.DeSerialize(training, fp);
        return (m, ok, fp.RemainingBytes);
    }

    [Fact]
    public void RandomMatricesMatchNative()
    {
        string? path = ReferenceFile();
        if (path == null)
        {
            return;
        }
        byte[] blob = Array.Empty<byte>();
        WeightMatrix? matrix = null;
        int caseIndex = -1;
        int cases = 0;
        int products = 0;
        int accumulates = 0;
        foreach (string line in File.ReadLines(path))
        {
            string[] f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (f[0])
            {
                case "B":
                    caseIndex = ParseInt(f[1]);
                    blob = FromHex(f[5]);
                    matrix = null;
                    break;
                case "L":
                {
                    Assert.Equal(caseIndex, ParseInt(f[1]));
                    var (m, ok, remaining) = Load(blob, false);
                    Assert.Equal(ParseInt(f[2]) != 0, ok);
                    Assert.Equal(ParseInt(f[3]) != 0, m.IsIntMode);
                    Assert.Equal(ParseInt(f[4]), m.Dim1);
                    Assert.Equal(ParseInt(f[5]), m.Dim2);
                    Assert.Equal(ParseInt(f[6]), m.Scales.Length);
                    Assert.Equal(ParseInt(f[7]), remaining);
                    Assert.Equal(f[8], HashWeights(m));
                    Assert.Equal(f[9], HashScales(m));
                    matrix = ok ? m : null;
                    cases++;
                    break;
                }
                case "P8":
                {
                    Assert.NotNull(matrix);
                    int k = ParseInt(f[2]);
                    ulong state = 0xA11CE000UL + (ulong)caseIndex * 16 + (ulong)k;
                    var u = new sbyte[matrix!.Dim2 - 1];
                    for (int i = 0; i < u.Length; ++i)
                    {
                        u[i] = NextInt8(ref state);
                    }
                    var v = new float[matrix.Dim1];
                    matrix.MatrixDotVector(u, v);
                    AssertBits(f, 3, v, "case " + caseIndex + " int8 product " + k);
                    products++;
                    break;
                }
                case "FI":
                {
                    Assert.NotNull(matrix);
                    matrix!.InitFloatFromInt();
                    Assert.Equal(f[2], Sha(System.Runtime.InteropServices.MemoryMarshal.AsBytes(matrix.FloatWeights)));
                    break;
                }
                case "PF":
                {
                    Assert.NotNull(matrix);
                    int k = ParseInt(f[2]);
                    ulong state = 0xF10A7000UL + (ulong)caseIndex * 16 + (ulong)k;
                    var u = new float[matrix!.Dim2 - 1];
                    for (int i = 0; i < u.Length; ++i)
                    {
                        u[i] = NextFloat(ref state, k == 2 ? 20 : 2);
                    }
                    var v = new float[matrix.Dim1];
                    matrix.MatrixDotVector(u, v);
                    AssertBits(f, 3, v, "case " + caseIndex + " float product " + k);
                    products++;
                    break;
                }
                case "PA":
                {
                    Assert.NotNull(matrix);
                    int k = ParseInt(f[2]);
                    ulong state = 0xACC00000UL + (ulong)caseIndex * 16 + (ulong)k;
                    int n = matrix!.Dim2;
                    var v = new float[n];
                    var inout = new float[n];
                    for (int i = 0; i < n; ++i)
                    {
                        v[i] = NextFloat(ref state, 3);
                    }
                    for (int i = 0; i < n; ++i)
                    {
                        inout[i] = NextFloat(ref state, 3);
                    }
                    matrix.MultiplyAccumulate(v, inout);
                    AssertBits(f, 3, inout, "case " + caseIndex + " MultiplyAccumulate " + k);
                    accumulates++;
                    break;
                }
                case "M":
                    break;
                default:
                    Assert.Fail("Unknown record " + f[0]);
                    break;
            }
        }
        output.WriteLine("Random matrices: " + cases + " loaded, " + products + " products, " + accumulates + " MultiplyAccumulate checked against native.");
        Assert.True(cases >= 100);
        Assert.True(products >= 400);
        Assert.True(accumulates >= 4);
    }

    [Fact]
    public void MutatedBlobsMatchNative()
    {
        string? path = ReferenceFile();
        if (path == null)
        {
            return;
        }
        int mutations = 0;
        int accepted = 0;
        foreach (string line in File.ReadLines(path))
        {
            if (!line.StartsWith("M ", StringComparison.Ordinal))
            {
                continue;
            }
            string[] f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            // M <id> <training> <ok> <int> <dim1> <dim2> <nscales> <remaining> <hex blob>
            byte[] blob = f.Length > 9 ? FromHex(f[9]) : Array.Empty<byte>();
            bool training = ParseInt(f[2]) != 0;
            var (m, ok, remaining) = Load(blob, training);
            string what = "mutation " + f[1] + " (training " + training + ")";
            Assert.True(ParseInt(f[3]) != 0 == ok, what + ": accept or reject differs from native (native " + f[3] + ").");
            Assert.True(ParseInt(f[4]) != 0 == m.IsIntMode, what + ": int mode flag.");
            Assert.True(ParseInt(f[5]) == m.Dim1, what + ": dim1 " + m.Dim1 + " vs native " + f[5] + ".");
            Assert.True(ParseInt(f[6]) == m.Dim2, what + ": dim2 " + m.Dim2 + " vs native " + f[6] + ".");
            Assert.True(ParseInt(f[7]) == m.Scales.Length, what + ": scale count " + m.Scales.Length + " vs native " + f[7] + ".");
            Assert.True(ParseInt(f[8]) == remaining, what + ": remaining bytes " + remaining + " vs native " + f[8] + ".");
            mutations++;
            if (ok)
            {
                accepted++;
            }
        }
        output.WriteLine("Mutated blobs: " + mutations + " checked against native, " + accepted + " accepted.");
        Assert.True(mutations >= 600);
        Assert.True(accepted > 50);
    }
}
