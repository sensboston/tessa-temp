// Differential test for lstm/weightmatrix on the 12 corpus models (M1.3 (b)).
// The reference file is built by tests/native/weightmatrix/models.cpp from the real
// upstream 5.5.5 network classes: every WeightMatrix of every model in network order, with
// mode, dimensions, SHA-256 of the weights and scales as loaded, and MatrixDotVector results
// on fixed pseudo-random inputs (generic selection). The matrices are located in the graph
// that Network.CreateFromFile builds (M1.5), in the emission order of the native harness
// (NetworkWalker.CollectMatrices).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Tesseract.CCUtil;
using Tesseract.Lstm;
using Xunit.Abstractions;
using static Tesseract.Tests.Lstm.WeightMatrixTestHelper;

namespace Tesseract.Tests.Lstm;

public sealed class ModelWeightMatrixTests
{
    private readonly ITestOutputHelper output;

    public ModelWeightMatrixTests(ITestOutputHelper output) => this.output = output;

    private static int ParseInt(string value) => int.Parse(value, CultureInfo.InvariantCulture);

    // The record lines of one matrix of the reference file.
    private sealed class MatrixRecord
    {
        internal string[] Header = Array.Empty<string>();
        internal readonly List<string[]> Lines = new List<string[]>();
    }

    private static Dictionary<string, List<MatrixRecord>> ReadReference(string path)
    {
        var models = new Dictionary<string, List<MatrixRecord>>(StringComparer.Ordinal);
        List<MatrixRecord>? current = null;
        MatrixRecord? record = null;
        foreach (string line in File.ReadLines(path))
        {
            string[] f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (f[0])
            {
                case "MODEL":
                    current = new List<MatrixRecord>();
                    models.Add(f[2], current);
                    break;
                case "MAT":
                    record = new MatrixRecord { Header = f };
                    current!.Add(record);
                    break;
                case "P8":
                case "FI":
                case "PF":
                    record!.Lines.Add(f);
                    break;
                case "END":
                    Assert.Equal(ParseInt(f[2]), current!.Count);
                    break;
                default:
                    Assert.Fail("Unknown record " + f[0]);
                    break;
            }
        }
        return models;
    }

    [Fact]
    public void CorpusModelMatricesMatchNative()
    {
        string? corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        string? referenceDir = Environment.GetEnvironmentVariable("TESS_WEIGHTMATRIX_REFERENCE");
        if (string.IsNullOrWhiteSpace(corpus) || string.IsNullOrWhiteSpace(referenceDir))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_CORPUS_DIR and TESS_WEIGHTMATRIX_REFERENCE are required in CI.");
            output.WriteLine("Corpus or weight matrix reference is not available; checks are skipped locally.");
            return;
        }
        string referencePath = Path.Combine(referenceDir, "weightmatrix-models.txt");
        Assert.True(File.Exists(referencePath), "Missing " + referencePath);
        var reference = ReadReference(referencePath);

        int models = 0;
        int matrices = 0;
        int products = 0;
        int intMatrices = 0;
        foreach (string set in new[] { "tessdata_best", "tessdata_fast" })
        {
            foreach (string lang in new[] { "ara", "chi_sim", "deu", "eng", "hin", "rus" })
            {
                string label = set + "/" + lang + ".traineddata";
                string modelPath = Path.Combine(corpus, "models", set, lang + ".traineddata");
                Assert.True(File.Exists(modelPath), "Missing corpus model: " + label);
                Assert.True(reference.TryGetValue(label, out var expectedMatrices), "No native reference for " + label);

                var manager = new TessdataManager();
                Assert.True(manager.Init(modelPath), "Could not initialize " + label);
                var fp = new TFile();
                Assert.True(manager.GetComponent(TessdataType.TESSDATA_LSTM, fp), "No lstm component in " + label);
                Network? network = Network.CreateFromFile(fp);
                Assert.True(network != null, "Could not read the network of " + label);
                var entries = new List<(int Type, string Name, string Role, WeightMatrix Matrix)>();
                NetworkWalker.CollectMatrices(network!, entries);
                Assert.Equal(expectedMatrices!.Count, entries.Count);

                for (int i = 0; i < entries.Count; ++i)
                {
                    string[] h = expectedMatrices[i].Header;
                    // MAT <index> <type> <name> <role> <int> <dim1> <dim2> <nscales> <sha_w> <sha_s>
                    (int Type, string Name, string Role, WeightMatrix Matrix) entry = entries[i];
                    WeightMatrix m = entry.Matrix;
                    string what = label + " matrix " + i + " (" + entry.Name + " " + entry.Role + ")";
                    int index = ParseInt(h[1]);
                    Assert.True(ParseInt(h[2]) == entry.Type, what + ": layer type.");
                    Assert.True(h[3] == entry.Name.Replace(' ', '_'), what + ": layer name " + h[3] + ".");
                    Assert.True(h[4] == entry.Role, what + ": role.");
                    Assert.True((ParseInt(h[5]) != 0) == m.IsIntMode, what + ": mode.");
                    Assert.True(ParseInt(h[6]) == m.Dim1, what + ": dim1.");
                    Assert.True(ParseInt(h[7]) == m.Dim2, what + ": dim2.");
                    Assert.True(ParseInt(h[8]) == m.Scales.Length, what + ": scale count.");
                    Assert.True(h[9] == HashWeights(m), what + ": weights hash.");
                    Assert.True(h[10] == HashScales(m), what + ": scales hash.");
                    if (m.IsIntMode)
                    {
                        intMatrices++;
                    }
                    foreach (string[] f in expectedMatrices[i].Lines)
                    {
                        switch (f[0])
                        {
                            case "P8":
                            {
                                int k = ParseInt(f[2]);
                                ulong state = 0xB8000000UL + (ulong)index * 16 + (ulong)k;
                                var u = new sbyte[m.Dim2 - 1];
                                for (int j = 0; j < u.Length; ++j)
                                {
                                    u[j] = NextInt8(ref state);
                                }
                                var v = new float[m.Dim1];
                                m.MatrixDotVector(u, v);
                                AssertBits(f, 3, v, what + " int8 product " + k);
                                products++;
                                break;
                            }
                            case "FI":
                                m.InitFloatFromInt();
                                Assert.True(f[2] == Sha(System.Runtime.InteropServices.MemoryMarshal.AsBytes(m.FloatWeights)),
                                    what + ": float copy of the int weights.");
                                break;
                            case "PF":
                            {
                                int k = ParseInt(f[2]);
                                ulong state = 0xBF000000UL + (ulong)index * 16 + (ulong)k;
                                var u = new float[m.Dim2 - 1];
                                for (int j = 0; j < u.Length; ++j)
                                {
                                    u[j] = NextFloat(ref state, k == 2 ? 20 : 2);
                                }
                                var v = new float[m.Dim1];
                                m.MatrixDotVector(u, v);
                                AssertBits(f, 3, v, what + " float product " + k);
                                products++;
                                break;
                            }
                        }
                    }
                    matrices++;
                }
                models++;
            }
        }
        output.WriteLine("Models: " + models + ", matrices: " + matrices + " (" + intMatrices + " int8), products: " + products + ", all equal to native.");
        Assert.Equal(12, models);
        Assert.True(intMatrices > 0 && intMatrices < matrices);
        Assert.True(products > 600);
    }
}
