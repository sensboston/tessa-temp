// Ports of unittest/heap_test.cc and the PointerVector-relevant genericvector behavior.
using System;
using System.Globalization;
using System.IO;
using System.Collections.Generic;
using Tesseract.CCUtil;
using Xunit.Abstractions;

namespace Tesseract.Tests.CCUtil;

public sealed class ContainerTests
{
    private readonly ITestOutputHelper output;
    public ContainerTests(ITestOutputHelper output) => this.output = output;

    private static readonly int[] TestData = { 8, 1, 2, -4, 7, 9, 65536, 4, 9, 0 };

    // heap_test.cc: HeapTest::PushTestData.
    private static void PushTestData(GenericHeap<KDPairInc<int, int>> heap)
    {
        for (int i = 0; i < TestData.Length; ++i)
        {
            heap.Push(new KDPairInc<int, int>(TestData[i], i));
        }
    }

    // heap_test.cc: HeapTest.SortTest and VerifyHeapVectorMatch.
    [Fact]
    public void HeapPushPopAndMixedOperations()
    {
        var heap = new GenericHeap<KDPairInc<int, int>>();
        Assert.True(heap.empty());
        Assert.Equal(0, heap.size());
        PushTestData(heap);
        VerifyHeapVectorMatch(heap, TestPairs());

        PushTestData(heap);
        List<KDPairInc<int, int>> values = TestPairs();
        values.Sort();
        for (int i = 0; i < 5; ++i)
        {
            Assert.True(heap.Pop());
            values.RemoveAt(0);
        }
        PushTestData(heap);
        values.AddRange(TestPairs());
        VerifyHeapVectorMatch(heap, values);
    }

    // heap_test.cc: HeapTest::VerifyHeapVectorMatch.
    private static void VerifyHeapVectorMatch(GenericHeap<KDPairInc<int, int>> heap, List<KDPairInc<int, int>> values)
    {
        Assert.False(heap.empty());
        Assert.Equal(values.Count, heap.size());
        values.Sort();
        Assert.True(values[0].Key < values[^1].Key);
        for (int i = 0; i < values.Count; ++i)
        {
            Assert.Equal(values[i].Key, heap.PeekTop().Key);
            bool hasDuplicate = i + 1 < values.Count && values[i + 1].Key == values[i].Key;
            if (hasDuplicate)
            {
                do
                {
                    Assert.True(heap.Pop());
                    ++i;
                    Assert.False(heap.empty());
                    Assert.Equal(values[i].Key, heap.PeekTop().Key);
                }
                while (i + 1 < values.Count && values[i + 1].Key == values[i].Key);
            }
            else
            {
                Assert.Equal(values[i].Data, heap.PeekTop().Data);
                Assert.True(heap.Pop());
            }
        }
        Assert.True(heap.empty());
    }

    // heap_test.cc: HeapTest::PushTestData.
    private static List<KDPairInc<int, int>> TestPairs()
    {
        var values = new List<KDPairInc<int, int>>(TestData.Length);
        for (int i = 0; i < TestData.Length; ++i) values.Add(new KDPairInc<int, int>(TestData[i], i));
        return values;
    }

    // heap_test.cc: HeapTest.PopWorstTest.
    [Fact]
    public void HeapPopWorstKeepsValidMinHeap()
    {
        var heap = new GenericHeap<KDPairInc<int, int>>();
        PushTestData(heap);
        Assert.True(heap.PopWorst(out KDPairInc<int, int> worst));
        Assert.Equal(65536, worst.Key);
        Assert.Equal(6, worst.Data);
        int previous = int.MinValue;
        while (heap.Pop(out KDPairInc<int, int> next))
        {
            Assert.True(previous <= next.Key);
            previous = next.Key;
        }
    }

    // heap_test.cc: HeapTest.RevalueTest.
    [Fact]
    public void HeapReshuffleAfterKeyChange()
    {
        var heap = new GenericHeap<KDPairInc<int, int>>();
        PushTestData(heap);
        int index = FindData(heap, 6);
        KDPairInc<int, int> changed = heap.get(index);
        changed.Key = -1;
        heap.Reshuffle(index, changed);
        Assert.Equal(-4, heap.PeekTop().Key);
        index = FindData(heap, 1);
        changed = heap.get(index);
        changed.Key = 32767;
        heap.Reshuffle(index, changed);
        int previous = int.MinValue;
        while (heap.Pop(out KDPairInc<int, int> item))
        {
            Assert.True(previous <= item.Key);
            previous = item.Key;
        }
    }

    // genericheap.h: test-only search of the packed heap array.
    private static int FindData(GenericHeap<KDPairInc<int, int>> heap, int data)
    {
        for (int i = 0; i < heap.size(); ++i)
        {
            if (heap.get(i).Data == data) return i;
        }
        throw new InvalidOperationException("Heap data was not found.");
    }

    // genericvector.h: PointerVector::remove, truncate, clear and indexed access.
    [Fact]
    public void PointerVectorMaintainsOrderWhenRemovingAndTruncating()
    {
        var vector = new PointerVector<Box>();
        Assert.True(vector.empty());
        vector.push_back(new Box(0));
        vector.push_back(new Box(1));
        vector.push_back(new Box(2));
        vector.insert(new Box(8), 1);
        Assert.Equal(new[] { 0, 8, 1, 2 }, Ids(vector));
        Assert.Equal(2, vector.back()!.Id);
        Assert.Equal(2, vector.get_index(vector[2]));
        vector.remove(1);
        Assert.Equal(new[] { 0, 1, 2 }, Ids(vector));
        vector.truncate(2);
        Assert.Equal(new[] { 0, 1 }, Ids(vector));
        vector.push_back(new Box(3));
        vector.clear();
        Assert.True(vector.empty());
    }

    // genericvector.h: PointerVector behavior in Tesseract's LSTM call sites.
    private sealed class Box
    {
        public Box(int id) => Id = id;
        public int Id { get; }
    }

    // genericvector.h: PointerVector::operator[].
    private static int[] Ids(PointerVector<Box> vector)
    {
        var ids = new int[vector.size()];
        for (int i = 0; i < ids.Length; ++i) ids[i] = vector[i]!.Id;
        return ids;
    }

    // Native differential test for heap_test.cc behavior and the M0.7 extended harness.
    [Fact]
    public void NativeContainersDifferential()
    {
        string? path = Environment.GetEnvironmentVariable("TESS_CONTAINERS_EXPECTED");
        if (string.IsNullOrEmpty(path))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_CONTAINERS_EXPECTED is required in CI.");
            output.WriteLine("Native reference is not available.");
            return;
        }

        using var reader = new StreamReader(path);
        string? line;
        int heapRecords = 0;
        int randomRecords = 0;
        int helperRecords = 0;
        int sortRecords = 0;
        var heaps = new Dictionary<(int Scenario, char Kind), object>();
        var nextData = new Dictionary<(int Scenario, char Kind), int>();
        var randoms = new Dictionary<int, TRand>();
        while ((line = reader.ReadLine()) != null)
        {
            string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (fields[0])
            {
                case "H":
                    ReplayHeap(fields, heaps, nextData);
                    heapRecords++;
                    break;
                case "T":
                    ReplayRandom(fields, randoms);
                    randomRecords++;
                    break;
                case "R":
                case "C":
                case "D":
                case "M":
                case "U":
                    ReplayHelper(fields);
                    helperRecords++;
                    break;
                case "S":
                    ReplaySort(fields);
                    sortRecords++;
                    break;
                default:
                    throw new InvalidDataException("Unknown native container record: " + fields[0]);
            }
        }
        Assert.Equal(339656, heapRecords, "Unexpected number of native heap state records.");
        Assert.Equal(20 * 1000, randomRecords);
        Assert.Equal(48, helperRecords);
        Assert.Equal(9, sortRecords);
        output.WriteLine($"Compared {heapRecords:N0} heap states from 4,096 scenarios, {randomRecords:N0} TRand records, {helperRecords} helper edge cases, and {sortRecords} SortHelper arrays.");
    }

    // containers/harness.cpp: HeapScenarios and DumpHeap.
    private static void ReplayHeap(string[] fields, Dictionary<(int Scenario, char Kind), object> heaps,
        Dictionary<(int Scenario, char Kind), int> nextData)
    {
        int scenario = ParseInt(fields[1]);
        char kind = fields[2][0];
        int operation = ParseInt(fields[4]);
        string key = fields[5];
        int data = ParseInt(fields[6]);
        int count = ParseInt(fields[7]);
        var id = (scenario, kind);
        if (kind == 'I')
        {
            if (!heaps.TryGetValue(id, out object? boxed))
            {
                boxed = new GenericHeap<KDPairInc<int, int>>();
                heaps.Add(id, boxed);
                nextData.Add(id, 0);
            }
            var heap = (GenericHeap<KDPairInc<int, int>>)boxed;
            ApplyIntHeap(heap, operation, key, data, id, nextData);
            Assert.Equal(count, heap.size());
            for (int i = 0; i < count; ++i)
            {
                string[] pair = fields[8 + i].Split(':');
                Assert.Equal(ParseInt(pair[0]), heap.get(i).Key);
                Assert.Equal(ParseInt(pair[1]), heap.get(i).Data);
            }
        }
        else
        {
            if (!heaps.TryGetValue(id, out object? boxed))
            {
                boxed = new GenericHeap<KDPairInc<double, int>>();
                heaps.Add(id, boxed);
                nextData.Add(id, 0);
            }
            var heap = (GenericHeap<KDPairInc<double, int>>)boxed;
            ApplyDoubleHeap(heap, operation, key, data, id, nextData);
            Assert.Equal(count, heap.size());
            for (int i = 0; i < count; ++i)
            {
                string[] pair = fields[8 + i].Split(':');
                Assert.Equal(ParseDouble(pair[0]), heap.get(i).Key);
                Assert.Equal(ParseInt(pair[1]), heap.get(i).Data);
            }
        }
    }

    // genericheap.h: GenericHeap::Push, Pop, PopWorst and Reshuffle.
    private static void ApplyIntHeap(GenericHeap<KDPairInc<int, int>> heap, int op, string key, int arg,
        (int Scenario, char Kind) id, Dictionary<(int Scenario, char Kind), int> nextData)
    {
        switch (op)
        {
            case 0: heap.Push(new KDPairInc<int, int>(ParseInt(key), arg)); nextData[id]++; break;
            case 1: Assert.True(heap.Pop()); break;
            case 2: Assert.True(heap.PopWorst()); break;
            case 3: KDPairInc<int, int> item = heap.get(arg); item.Key = ParseInt(key); heap.Reshuffle(arg, item); break;
            default: throw new InvalidDataException("Unknown heap operation.");
        }
    }

    // genericheap.h: GenericHeap::Push, Pop, PopWorst and Reshuffle.
    private static void ApplyDoubleHeap(GenericHeap<KDPairInc<double, int>> heap, int op, string key, int arg,
        (int Scenario, char Kind) id, Dictionary<(int Scenario, char Kind), int> nextData)
    {
        switch (op)
        {
            case 0: heap.Push(new KDPairInc<double, int>(ParseDouble(key), arg)); nextData[id]++; break;
            case 1: Assert.True(heap.Pop()); break;
            case 2: Assert.True(heap.PopWorst()); break;
            case 3: KDPairInc<double, int> item = heap.get(arg); item.Key = ParseDouble(key); heap.Reshuffle(arg, item); break;
            default: throw new InvalidDataException("Unknown heap operation.");
        }
    }

    // containers/harness.cpp: RandomValues.
    private static void ReplayRandom(string[] f, Dictionary<int, TRand> randoms)
    {
        int seed = ParseInt(f[1]);
        int index = ParseInt(f[2]);
        if (!randoms.TryGetValue(seed, out TRand? random))
        {
            random = new TRand();
            random.set_seed((ulong)seed);
            randoms.Add(seed, random);
        }
        Assert.Equal(ParseInt(f[3]), random.IntRand());
        double range = 0.25 + (index % 17) * 0.125;
        Assert.Equal(ParseDouble(f[4]), random.SignedRand(range));
        Assert.Equal(ParseDouble(f[5]), random.UnsignedRand(range));
    }

    // containers/harness.cpp: Helpers.
    private static void ReplayHelper(string[] f)
    {
        switch (f[0])
        {
            case "R":
                if (f[1] == "D") Assert.Equal(ParseInt(f[3]), Helpers.IntCastRounded(ParseDouble(f[2])));
                else Assert.Equal(ParseInt(f[3]), Helpers.IntCastRounded(float.Parse(f[2], CultureInfo.InvariantCulture)));
                break;
            case "C":
                if (f[1] == "I") Assert.Equal(ParseInt(f[5]), Helpers.ClipToRange(ParseInt(f[2]), ParseInt(f[3]), ParseInt(f[4])));
                else Assert.Equal(ParseDouble(f[5]), Helpers.ClipToRange(ParseDouble(f[2]), ParseDouble(f[3]), ParseDouble(f[4])));
                break;
            case "D": Assert.Equal(ParseInt(f[3]), Helpers.DivRounded(ParseInt(f[1]), ParseInt(f[2]))); break;
            case "M": Assert.Equal(ParseInt(f[3]), Helpers.Modulo(ParseInt(f[1]), ParseInt(f[2]))); break;
            case "U":
                int lower = 0;
                int upper = 10;
                Helpers.UpdateRange(-3, ref lower, ref upper);
                Helpers.UpdateRange(14, ref lower, ref upper);
                Helpers.UpdateRange(-5, 20, ref lower, ref upper);
                Assert.Equal(ParseInt(f[1]), lower);
                Assert.Equal(ParseInt(f[2]), upper);
                break;
        }
    }

    // containers/harness.cpp: SortCases and sorthelper.h: SortHelper::SortByCount/SortByValue.
    private static void ReplaySort(string[] f)
    {
        int scenario = ParseInt(f[1]);
        var values = scenario switch
        {
            0 => new[] { 4, 1, 4, 2, 1, 4, 3, 2, 3, 3, 0, 0 },
            1 => new[] { -3, -3, 2, 2, 2, 1, 1, 0, 0, 0, 0, 0 },
            _ => new[] { 7, 7, 7, 6, 6, 5, 5, 5, 5, 4, 4, 3 },
        };
        var helper = new SortHelper<int>(values.Length);
        foreach (int value in values) helper.Add(value, 1);
        if (f[2] == "M")
        {
            Assert.Equal(ParseInt(f[3]), helper.MaxCount(out int maxValue));
            Assert.Equal(ParseInt(f[4]), maxValue);
            return;
        }
        IReadOnlyList<SortHelper<int>.SortPair<int>> sorted = f[2] == "C" ? helper.SortByCount() : helper.SortByValue();
        Assert.Equal(ParseInt(f[3]), sorted.Count);
        for (int i = 0; i < sorted.Count; ++i)
        {
            string[] pair = f[4 + i].Split(':');
            Assert.Equal(ParseInt(pair[0]), sorted[i].Value);
            Assert.Equal(ParseInt(pair[1]), sorted[i].Count);
        }
    }

    // containers/harness.cpp: invariant numeric parsing.
    private static int ParseInt(string value) => int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);

    // containers/harness.cpp: invariant numeric parsing.
    private static double ParseDouble(string value) => double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
}
