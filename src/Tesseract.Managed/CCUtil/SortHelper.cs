// Port of Tesseract 5.5.5 src/ccutil/sorthelper.h.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Tesseract.CCUtil;

/// <summary>Counts occurrences of values and exposes the native qsort order.</summary>
internal sealed class SortHelper<T> where T : IEquatable<T>
{
    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct SortPair<TValue>
    {
        // sorthelper.h: SortHelper::SortPair.
        public SortPair(TValue value, int count)
        {
            Value = value;
            Count = count;
        }

        public TValue Value { get; }
        public int Count { get; }
    }

    private readonly List<SortPair<T>> counts;

    // sorthelper.h: SortHelper::SortHelper.
    public SortHelper(int sizeHint) => counts = new List<SortPair<T>>(sizeHint);

    // sorthelper.h: SortHelper::Add.
    public void Add(T value, int count)
    {
        for (int i = 0; i < counts.Count; ++i)
        {
            SortPair<T> item = counts[i];
            if (item.Value.Equals(value))
            {
                counts[i] = new SortPair<T>(item.Value, item.Count + count);
                return;
            }
        }
        counts.Add(new SortPair<T>(value, count));
    }

    // sorthelper.h: SortHelper::MaxCount.
    public int MaxCount(out T? maxValue)
    {
        int bestCount = -int.MaxValue;
        maxValue = default;
        foreach (SortPair<T> item in counts)
        {
            if (item.Count > bestCount)
            {
                bestCount = item.Count;
                maxValue = item.Value;
            }
        }
        return bestCount;
    }

    // sorthelper.h: SortHelper::MaxCount.
    public int MaxCount() => MaxCount(out _);

    // sorthelper.h: SortHelper::SortByCount.
    public IReadOnlyList<SortPair<T>> SortByCount()
    {
        SortPair<T>[] result = counts.ToArray();
        StdAlgorithms.QSort(result.AsSpan(), Marshal.SizeOf<SortPair<T>>(), (left, right) => right.Count.CompareTo(left.Count));
        counts.Clear();
        counts.AddRange(result);
        return counts;
    }

    // sorthelper.h: SortHelper::SortByValue.
    public IReadOnlyList<SortPair<T>> SortByValue()
    {
        SortPair<T>[] result = counts.ToArray();
        StdAlgorithms.QSort(result.AsSpan(), Marshal.SizeOf<SortPair<T>>(), (left, right) => Comparer<T>.Default.Compare(right.Value, left.Value));
        counts.Clear();
        counts.AddRange(result);
        return counts;
    }

    // sorthelper.h: SortHelper::SortByCount; convenience view used by the managed port.
    public IReadOnlyList<SortPair<T>> SortedArray => SortByCount();
}
