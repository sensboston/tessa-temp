// Differential replay of tests/native/networkio/harness.cpp on real upstream 5.5.5.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Leptonica;
using Tesseract.CCUtil;
using Tesseract.Lstm;
using static Tesseract.Lstm.FlexDimensions;

namespace Tesseract.Tests.Lstm;

public sealed class NetworkIODifferentialTests
{
    // harness.cpp: integer/float bit serialization.
    private static int Int(string field) => int.Parse(field, CultureInfo.InvariantCulture);

    // harness.cpp: Bits.
    private static int Bits(float value) => BitConverter.SingleToInt32Bits(value);

    // harness.cpp: IMAGE setup, synthetic Pix fixtures and Input::PreparePixInput conversion.
    private static Pix Image(int id, string corpus)
    {
        if (id < 3)
        {
            string[] files = { "blocks/HelloGoogle.tif", "blocks/devatest.png", "pages/phototest.tif" };
            return Pix.Read(Path.Combine(corpus, files[id])).ConvertTo8(false);
        }
        int width = id == 3 ? 1 : (id == 4 ? 2 : 3 + id * 3);
        int height = 3 + id;
        bool color = id >= 12;
        Pix pix = Pix.Create(width, height, color ? 32 : 8);
        for (int y = 0; y < height; ++y)
        {
            for (int x = 0; x < width; ++x)
            {
                uint pixel = (uint)((x * 37 + y * 19 + id * 11) % 256);
                if (id == 5)
                {
                    pixel = 73;
                }
                if (color)
                {
                    pixel = (pixel << 24) | ((255 - pixel) << 16) | ((pixel / 2) << 8);
                }
                pix.SetPixel(x, y, pixel);
            }
        }
        return pix;
    }

    // harness.cpp: IndexValues, including independent offset copies.
    private static void IndexValues(StrideMap.Index index, List<int> actual)
    {
        actual.Add(index.t);
        actual.Add(index.IsValid() ? 1 : 0);
        for (int d = 0; d < 3; ++d)
        {
            var dim = (FlexDimensions)d;
            actual.Add(index.index(dim));
            actual.Add(index.MaxIndexOfDim(dim));
            actual.Add(index.IsLast(dim) ? 1 : 0);
            foreach (int delta in new[] { -11, -1, 0, 1, 11 })
            {
                var copy = index;
                actual.Add(copy.AddOffset(delta, dim) ? 1 : 0);
                actual.Add(copy.t);
            }
        }
    }

    // harness.cpp: DumpMap.
    private static void CheckMap(StrideMap map, string[] fields)
    {
        var actual = new List<int> { map.Width(), map.Size(FD_BATCH), map.Size(FD_HEIGHT), map.Size(FD_WIDTH) };
        var index = new StrideMap.Index(map);
        do
        {
            IndexValues(index, actual);
        } while (index.Increment());
        index.InitToLast();
        do
        {
            IndexValues(index, actual);
        } while (index.Decrement());
        Assert.Equal(fields.Length - 1, actual.Count);
        for (int j = 0; j < actual.Count; ++j)
        {
            Assert.Equal(Int(fields[j + 1]), actual[j]);
        }
    }

    // harness.cpp: Dump. No tolerances, including invalid image positions.
    private static void CheckIO(NetworkIO io, string[] fields, int line)
    {
        Assert.Equal(Int(fields[1]) != 0, io.int_mode);
        Assert.Equal(Int(fields[2]), io.Width());
        Assert.Equal(Int(fields[3]), io.NumFeatures());
        Assert.Equal(4 + io.Width() * io.NumFeatures(), fields.Length);
        int pos = 4;
        for (int t = 0; t < io.Width(); ++t)
        {
            for (int f = 0; f < io.NumFeatures(); ++f)
            {
                int expected = Int(fields[pos++]);
                int actual = io.int_mode ? io.i(t)[f] : Bits(io.f(t)[f]);
                if (expected != actual)
                {
                    Assert.Fail($"Reference line {line}, t={t}, f={f}: expected {expected}, actual {actual}.");
                }
            }
        }
    }

    // harness.cpp: Scenario/ImageScenario/main.
    [Fact]
    public void NativeOperationsMatchEveryBit()
    {
        string? path = Environment.GetEnvironmentVariable("TESS_NETWORKIO_EXPECTED");
        if (string.IsNullOrEmpty(path))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_NETWORKIO_EXPECTED is required in CI.");
            return;
        }
        Assert.True(File.Exists(path), "Missing native NetworkIO reference.");
        string corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR") ?? "artifacts/corpus";
        var map = new StrideMap();
        var transformed = new StrideMap();
        var a = new NetworkIO();
        var b = new NetworkIO();
        var c = new NetworkIO();
        NetworkIO? dump = null;
        float[] line_values = Array.Empty<float>();
        float[]? vector = null;
        int[]? maxes = null;
        int scenarios = 0;
        int images = 0;
        int operations = 0;
        int logs = 0;
        int row = 0;
        bool ended = false;
        foreach (string text in File.ReadLines(path))
        {
            ++row;
            string[] fields = text.Split(' ');
            string op = fields[0];
            int features = a.NumFeatures();
            switch (op)
            {
                case "M":
                {
                    map = new StrideMap();
                    var sizes = new (int, int)[Int(fields[1])];
                    for (int j = 0; j < sizes.Length; ++j)
                    {
                        sizes[j] = (Int(fields[2 + j * 2]), Int(fields[3 + j * 2]));
                    }
                    map.SetStride(sizes);
                    transformed = new StrideMap(map);
                    ++scenarios;
                    a = new NetworkIO();
                    b = new NetworkIO();
                    c = new NetworkIO();
                    break;
                }
                case "MS":
                    transformed.ScaleXY(Int(fields[1]), Int(fields[2]));
                    break;
                case "MT":
                    transformed.TransposeXY();
                    break;
                case "MR":
                    transformed.ReduceWidthTo1();
                    break;
                case "MA":
                    transformed.SetStride(new (int, int)[] { (Int(fields[2]), Int(fields[3])) });
                    break;
                case "V":
                    CheckMap(transformed, fields);
                    break;
                case "R":
                    a.ResizeToMap(Int(fields[1]) != 0, map, Int(fields[2]));
                    a.Zero();
                    line_values = new float[a.NumFeatures()];
                    dump = a;
                    break;
                case "W":
                    for (int j = 0; j < features; ++j)
                    {
                        line_values[j] = BitConverter.Int32BitsToSingle(Int(fields[j + 2]));
                    }
                    a.WriteTimeStep(Int(fields[1]), line_values);
                    dump = a;
                    break;
                case "ZI":
                    a.ZeroInvalidElements();
                    dump = a;
                    break;
                case "RAND":
                {
                    var randomizer = new TRand();
                    randomizer.set_seed((ulong)Int(fields[1]));
                    a.Randomize(0, 1, features - 1, randomizer);
                    dump = a;
                    break;
                }
                case "PIX":
                    a.SetPixel(0, 0, 17, 2.5f, 91.75f);
                    dump = a;
                    break;
                case "PART":
                    a.WriteTimeStepPart(1, 1, features - 1, line_values);
                    dump = a;
                    break;
                case "COPY":
                    a.CopyTimeStepGeneral(0, 1, features - 1, a, 1, 0);
                    dump = a;
                    break;
                case "READ":
                    a.ReadTimeStep(0, line_values);
                    vector = line_values;
                    break;
                case "ADD":
                    a.AddTimeStep(1, line_values);
                    a.AddTimeStepPart(0, 1, features - 1, line_values);
                    vector = line_values;
                    break;
                case "Y":
                    b.CopyWithYReversal(a);
                    dump = b;
                    break;
                case "X":
                    b.CopyWithXReversal(a);
                    dump = b;
                    break;
                case "T":
                    b.CopyWithXYTranspose(a);
                    dump = b;
                    break;
                case "SCALED":
                    b.ResizeScaled(a, 2, 1, features);
                    b.Zero();
                    dump = b;
                    break;
                case "X1":
                    b.ResizeXTo1(a, features);
                    b.Zero();
                    dump = b;
                    break;
                case "PACK":
                    b.Resize(a, features * 2);
                    b.Zero();
                    Assert.Equal(features, b.CopyPacking(a, 0));
                    Assert.Equal(features * 2, b.CopyPacking(a, features));
                    dump = b;
                    break;
                case "UNPACK":
                    c.CopyUnpacking(b, 1, features);
                    dump = c;
                    break;
                case "POOL":
                    c.CopyTimeStepFrom(0, a, 0);
                    maxes = new int[features];
                    Array.Fill(maxes, -1);
                    c.MaxpoolTimeStep(0, a, 1, maxes);
                    dump = c;
                    break;
                case "I":
                    Assert.NotNull(maxes);
                    Assert.Equal(Int(fields[1]), maxes.Length);
                    for (int j = 0; j < maxes.Length; ++j)
                    {
                        Assert.Equal(Int(fields[j + 2]), maxes[j]);
                    }
                    break;
                case "MAX":
                    vector = new[] { a.Max(), a.MinOfMaxes() };
                    break;
                case "ZERO":
                    c.ZeroTimeStep(0);
                    dump = c;
                    break;
                case "ALL":
                    c.CopyAll(a);
                    dump = c;
                    break;
                case "NORM":
                    c.CopyWithNormalization(a, b);
                    dump = c;
                    break;
                case "SCALE":
                    c.ScaleFloatBy(0.75f);
                    dump = c;
                    break;
                case "SUM":
                    c.AddAllToFloat(a);
                    dump = c;
                    break;
                case "SUB":
                    c.SubtractAllFromFloat(a);
                    dump = c;
                    break;
                case "CLIP":
                    c.ClipVector(0, 0.5f);
                    dump = c;
                    break;
                case "FUNC":
                    c.FuncMultiply(a, 0, line_values, Functions.Tanh);
                    vector = line_values;
                    break;
                case "TRANSPOSE":
                {
                    var ta = new Generic2DArray<float>();
                    a.Transpose(ta);
                    vector = ta.Data.ToArray();
                    break;
                }
                case "ACT":
                    for (int t = 0; t < a.Width(); ++t)
                    {
                        a.SetActivations(t, t % features, 0.75f);
                        a.EnsureBestLabel(t, (t + 1) % features);
                        a.EnsureBestLabel(t, (t + 1) % features);
                    }
                    dump = a;
                    break;
                case "SCORES":
                {
                    var scores = new List<float>();
                    for (int t = 0; t < a.Width(); ++t)
                    {
                        scores.Add(a.BestLabel(t, out float score, 0, features - 1));
                        scores.Add(score);
                    }
                    for (int end = 1; end <= a.Width(); ++end)
                    {
                        a.ScoresOverRange(0, end, 0, features - 1, out float rating, out float certainty);
                        scores.Add(rating);
                        scores.Add(certainty);
                        scores.Add(a.BestChoiceOverRange(0, end, -1, features - 1, out rating, out certainty));
                        scores.Add(rating);
                        scores.Add(certainty);
                    }
                    scores.Add(a.PositionOfBestMatch(new[] { 0, 1 }, 0, a.Width()));
                    scores.Add(a.ScoreOfLabels(new[] { 0, 1 }, 0));
                    vector = scores.ToArray();
                    break;
                }
                case "RFLOAT":
                    b.ResizeFloat(a, features);
                    b.Zero();
                    dump = b;
                    break;
                case "COMBINE":
                {
                    b.Resize(a, features + 1);
                    var randomizer = new TRand();
                    randomizer.set_seed(84);
                    for (int t = 0; t < b.Width(); ++t)
                    {
                        b.Randomize(t, 0, features + 1, randomizer);
                    }
                    c.CombineOutputs(a, b);
                    dump = c;
                    break;
                }
                case "R2":
                    c.Resize2d(a.int_mode, 3, features);
                    c.Zero();
                    dump = c;
                    break;
                case "D":
                    Assert.NotNull(dump);
                    CheckIO(dump, fields, row);
                    ++operations;
                    break;
                case "F":
                    Assert.NotNull(vector);
                    Assert.Equal(Int(fields[1]), vector.Length);
                    for (int j = 0; j < vector.Length; ++j)
                    {
                        Assert.True(Int(fields[j + 2]) == Bits(vector[j]), $"Vector line {row}, element {j}: expected {fields[j + 2]}, actual {Bits(vector[j])}.");
                    }
                    break;
                case "LOG":
                {
                    float input = BitConverter.Int32BitsToSingle(Int(fields[1]));
                    Assert.Equal(Int(fields[2]), Bits(GlibcMath.Logf(input)));
                    ++logs;
                    break;
                }
                case "CERT":
                    Assert.Equal(Int(fields[2]), Bits(NetworkIO.ProbToCertainty(BitConverter.Int32BitsToSingle(Int(fields[1])))));
                    break;
                case "IMAGE":
                {
                    int id = Int(fields[1]);
                    int variant = Int(fields[3]);
                    Pix pix = Image(id, corpus);
                    var shape = new StaticShape();
                    shape.SetShape(1, variant == 2 ? 1 : (variant == 1 ? pix.Height + 2 : 0),
                        variant == 0 ? 0 : pix.Width + 3, variant == 2 ? pix.Height : (pix.Depth == 32 ? 3 : 1));
                    var io = new NetworkIO { int_mode = Int(fields[2]) != 0 };
                    var randomizer = new TRand();
                    randomizer.set_seed(42);
                    io.FromPix(shape, pix, randomizer);
                    dump = io;
                    ++images;
                    break;
                }
                case "BATCH":
                {
                    var io = new NetworkIO { int_mode = Int(fields[1]) != 0 };
                    var shape = new StaticShape();
                    shape.SetShape(2, 0, 0, 1);
                    var randomizer = new TRand();
                    randomizer.set_seed(42);
                    io.FromPixes(shape, new[] { Image(6, corpus), Image(7, corpus) }, randomizer);
                    dump = io;
                    ++images;
                    break;
                }
                case "END":
                    ended = true;
                    break;
                default:
                    Assert.Fail("Unknown reference operation: " + op);
                    break;
            }
        }
        Assert.True(ended, "Truncated native reference.");
        Assert.Equal(128, scenarios);
        Assert.Equal(86, images);
        Assert.Equal(100000, logs);
        Assert.True(operations > 7000, "Missing operation snapshots.");
    }
}
