using System;
using System.IO;
using Tesseract.CCUtil;
using Xunit.Abstractions;

namespace Tesseract.Tests.CCUtil;

public sealed class StdAlgorithmsTests
{
    private readonly ITestOutputHelper output;
    public StdAlgorithmsTests(ITestOutputHelper output) => this.output = output;

    private readonly record struct Item(int Key, int Id);
    private static bool Less(Item a, Item b) => a.Key < b.Key;
    private static int Compare(Item a, Item b) => a.Key.CompareTo(b.Key);

    private static uint Next(ref ulong state)
    {
        state = unchecked(state * 6364136223846793005UL + 1442695040888963407UL);
        return (uint)(state >> 33);
    }

    private static Item[] Input(int n, int range, int shape, int seed)
    {
        var values = new Item[n];
        ulong state = (ulong)seed;
        for (int i = 0; i < n; i++)
        {
            int key;
            switch (shape)
            {
                case 0: key = (int)(Next(ref state) % (uint)range); break;
                case 1: key = (int)((long)i * range / n); break;
                case 2: key = (int)((long)(n - 1 - i) * range / n); break;
                case 3: key = i % range; break;
                case 4: key = Math.Min(i, n - 1 - i) % range; break;
                default: throw new InvalidDataException("Unknown input shape.");
            }
            values[i] = new Item(key, i);
        }
        return values;
    }

    private static int Number(string[] fields, int i) => int.Parse(fields[i], System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void NativePermutationsAndBranches()
    {
        string? path = Environment.GetEnvironmentVariable("TESS_STDALGO_EXPECTED");
        if (string.IsNullOrEmpty(path))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_STDALGO_EXPECTED is required in CI.");
            output.WriteLine("Native reference is not available.");
            return;
        }
        using var reader = new StreamReader(path);
        string? version = reader.ReadLine();
        string docs = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "STD_ALGORITHMS.md"));
        Assert.NotNull(version);
        string[] versions = version!.Split(" | ", StringSplitOptions.None);
        Assert.Equal(2, versions.Length);
        Assert.StartsWith("V ", versions[0]);
        Assert.Contains("GCC `" + versions[0].Substring(2) + "`", docs);
        Assert.Contains("glibc `" + versions[1] + "`", docs);

        Item[]? killer = null;
        string? line;
        int cases = 0;
        while ((line = reader.ReadLine()) != null)
        {
            string[] f = line.Split(' ');
            char algorithm = f[0][0];
            int n = Number(f, 1);
            if (algorithm == 'K')
            {
                Assert.Null(killer);
                killer = new Item[n];
                for (int i = 0; i < n; i++) killer[i] = new Item(Number(f, i + 4), i);
                continue;
            }
            Item[] values;
            int expectedOffset;
            if (algorithm == 'F')
            {
                values = Input(n, Number(f, 2), Number(f, 3), Number(f, 4));
                try
                {
                    StdAlgorithms.ForceQHeapFallback = true;
                    StdAlgorithms.QSort<Item>(values, Number(f, 5), Compare);
                }
                finally { StdAlgorithms.ForceQHeapFallback = false; }
                expectedOffset = 6;
            }
            else             if (algorithm == 'R')
            {
                Assert.NotNull(killer);
                values = killer!;
                Assert.Equal(n, values.Length);
                int nth = Number(f, 2);
                if (nth < 0) StdAlgorithms.Sort<Item>(values, Less);
                else StdAlgorithms.NthElement<Item>(values, nth, Less);
                killer = null;
                expectedOffset = 4;
            }
            else
            {
                int range = Number(f, 2), shape = Number(f, 3), seed = Number(f, 4);
                int nth = Number(f, 5), size = Number(f, 6);
                values = Input(n, range, shape, seed);
                switch (algorithm)
                {
                    case 'S': StdAlgorithms.Sort<Item>(values, Less); break;
                    case 'N': StdAlgorithms.NthElement<Item>(values, nth, Less); break;
                    case 'T': StdAlgorithms.StableSort<Item>(values, Less); break;
                    case 'Q': StdAlgorithms.QSort<Item>(values, size, Compare); break;
                    default: throw new InvalidDataException("Unknown algorithm: " + algorithm);
                }
                expectedOffset = 7;
            }
            Assert.Equal(expectedOffset + n, f.Length);
            for (int i = 0; i < n; i++)
                if (Number(f, expectedOffset + i) != values[i].Id)
                    Assert.Fail($"Case {cases}, {algorithm}, n={n}, position {i}: expected {f[expectedOffset + i]}, got {values[i].Id}.");
            cases++;
        }
        Assert.Null(killer);
        Assert.True(cases >= 25000);
        Assert.True(StdAlgorithms.SortHeapFallbacks > 0, "Sort heap fallback not reached.");
        Assert.True(StdAlgorithms.NthHeapFallbacks > 0, "NthElement heap fallback not reached.");
        Assert.True(StdAlgorithms.QHeapFallbacks > 0, "QSort heap fallback not reached.");
        Assert.True(StdAlgorithms.QSmall > 0 && StdAlgorithms.QStack > 0 && StdAlgorithms.QAllocated > 0);
        Assert.True(StdAlgorithms.QWord32 > 0 && StdAlgorithms.QWord64 > 0 && StdAlgorithms.QBytes > 0 && StdAlgorithms.QIndirect > 0);
    }

    [Fact]
    public void QSortAllocationFailureUsesHeap()
    {
        var values = new Item[257];
        for (int i = 0; i < values.Length; i++) values[i] = new Item(i % 3, i);
        try
        {
            StdAlgorithms.ForceQHeapFallback = true;
            StdAlgorithms.QSort<Item>(values, 8, Compare);
        }
        finally { StdAlgorithms.ForceQHeapFallback = false; }
        Assert.True(StdAlgorithms.QHeapFallbacks > 0);
        for (int i = 1; i < values.Length; i++) Assert.True(values[i - 1].Key <= values[i].Key);
    }
}
