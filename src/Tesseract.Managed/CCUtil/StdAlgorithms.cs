// Independent implementation written from the behavioral specification in docs/STD_ALGORITHMS.md; not derived from library source code.
using System;

namespace Tesseract.CCUtil;

internal interface ILessThan<T>
{
    bool Invoke(T first, T second);
}

internal static class StdAlgorithms
{
    public static void Sort<T, TLess>(Span<T> items, TLess less)
        where TLess : ILessThan<T>
    {
        int length = items.Length;
        if (length == 0)
        {
            return;
        }
        IntroLoop(items, 0, length, 2 * FloorLog2(length), less);
        FinalInsertion(items, 0, length, less);
    }

    public static void Sort<T>(Span<T> items, Func<T, T, bool> less)
    {
        ArgumentNullException.ThrowIfNull(less);
        Sort(items, new DelegateLess<T>(less));
    }

    public static void Sort<T>(Span<T> items)
        where T : IComparable<T>
    {
        Sort(items, new ComparableLess<T>());
    }

    public static void NthElement<T, TLess>(Span<T> items, int nth, TLess less)
        where TLess : ILessThan<T>
    {
        int length = items.Length;
        if (nth < 0 || nth > length)
        {
            throw new ArgumentOutOfRangeException(nameof(nth));
        }
        if (length == 0 || nth == length)
        {
            return;
        }
        IntroSelect(items, 0, nth, length, 2 * FloorLog2(length), less);
    }

    public static void NthElement<T>(Span<T> items, int nth, Func<T, T, bool> less)
    {
        ArgumentNullException.ThrowIfNull(less);
        NthElement(items, nth, new DelegateLess<T>(less));
    }

    public static void NthElement<T>(Span<T> items, int nth)
        where T : IComparable<T>
    {
        NthElement(items, nth, new ComparableLess<T>());
    }

    public static void StableSort<T>(Span<T> items, Func<T, T, bool> less)
    {
        ArgumentNullException.ThrowIfNull(less);
        StableMergeSort(items, new DelegateLess<T>(less));
    }

    public static void QSort<T>(Span<T> items, int elementSize, Comparison<T> compare)
    {
        ArgumentNullException.ThrowIfNull(compare);
        // elementSize is retained for signature compatibility and does not affect ordering.
        _ = elementSize;
        StableQSort(items, compare);
    }

    private static void IntroLoop<T, TLess>(Span<T> items, int first, int last, int depth, TLess less)
        where TLess : ILessThan<T>
    {
        while (last - first > 16)
        {
            if (depth == 0)
            {
                HeapSortRange(items, first, last, less);
                return;
            }
            depth--;
            int cut = PartitionPivot(items, first, last, less);
            IntroLoop(items, cut, last, depth, less);
            last = cut;
        }
    }

    private static int PartitionPivot<T, TLess>(Span<T> items, int first, int last, TLess less)
        where TLess : ILessThan<T>
    {
        int mid = first + (last - first) / 2;
        MedianToFirst(items, first, first + 1, mid, last - 1, less);
        return UnguardedPartition(items, first + 1, last, first, less);
    }

    private static void MedianToFirst<T, TLess>(Span<T> items, int result, int a, int b, int c, TLess less)
        where TLess : ILessThan<T>
    {
        if (less.Invoke(items[a], items[b]))
        {
            if (less.Invoke(items[b], items[c]))
            {
                Swap(items, result, b);
            }
            else if (less.Invoke(items[a], items[c]))
            {
                Swap(items, result, c);
            }
            else
            {
                Swap(items, result, a);
            }
        }
        else
        {
            if (less.Invoke(items[a], items[c]))
            {
                Swap(items, result, a);
            }
            else if (less.Invoke(items[b], items[c]))
            {
                Swap(items, result, c);
            }
            else
            {
                Swap(items, result, b);
            }
        }
    }

    private static int UnguardedPartition<T, TLess>(Span<T> items, int lo, int hi, int pivot, TLess less)
        where TLess : ILessThan<T>
    {
        while (true)
        {
            while (less.Invoke(items[lo], items[pivot]))
            {
                lo++;
            }
            hi--;
            while (less.Invoke(items[pivot], items[hi]))
            {
                hi--;
            }
            if (lo >= hi)
            {
                return lo;
            }
            Swap(items, lo, hi);
            lo++;
        }
    }

    private static void FinalInsertion<T, TLess>(Span<T> items, int first, int last, TLess less)
        where TLess : ILessThan<T>
    {
        if (last - first > 16)
        {
            Insertion(items, first, first + 16, less);
            for (int i = first + 16; i < last; i++)
            {
                UnguardedInsert(items, i, less);
            }
        }
        else
        {
            Insertion(items, first, last, less);
        }
    }

    private static void Insertion<T, TLess>(Span<T> items, int first, int last, TLess less)
        where TLess : ILessThan<T>
    {
        for (int i = first + 1; i < last; i++)
        {
            if (less.Invoke(items[i], items[first]))
            {
                T value = items[i];
                for (int j = i; j > first; j--)
                {
                    items[j] = items[j - 1];
                }
                items[first] = value;
            }
            else
            {
                UnguardedInsert(items, i, less);
            }
        }
    }

    private static void UnguardedInsert<T, TLess>(Span<T> items, int index, TLess less)
        where TLess : ILessThan<T>
    {
        T value = items[index];
        int hole = index;
        int previous = index - 1;
        while (less.Invoke(value, items[previous]))
        {
            items[hole] = items[previous];
            hole = previous;
            previous--;
        }
        items[hole] = value;
    }

    private static void HeapSortRange<T, TLess>(Span<T> items, int first, int last, TLess less)
        where TLess : ILessThan<T>
    {
        MakeHeap(items, first, last, less);
        while (last - first > 1)
        {
            last--;
            PopHeap(items, first, last, last, less);
        }
    }

    private static void MakeHeap<T, TLess>(Span<T> items, int first, int last, TLess less)
        where TLess : ILessThan<T>
    {
        int length = last - first;
        if (length < 2)
        {
            return;
        }
        int parent = (length - 2) / 2;
        while (true)
        {
            T value = items[first + parent];
            AdjustHeap(items, first, parent, length, value, less);
            if (parent == 0)
            {
                return;
            }
            parent--;
        }
    }

    private static void AdjustHeap<T, TLess>(Span<T> items, int first, int hole, int length, T value, TLess less)
        where TLess : ILessThan<T>
    {
        int top = hole;
        int child = hole;
        while (child < (length - 1) / 2)
        {
            child = 2 * (child + 1);
            if (less.Invoke(items[first + child], items[first + child - 1]))
            {
                child--;
            }
            items[first + hole] = items[first + child];
            hole = child;
        }
        if (length % 2 == 0 && child == (length - 2) / 2)
        {
            child = 2 * (child + 1);
            items[first + hole] = items[first + child - 1];
            hole = child - 1;
        }
        PushHeap(items, first, hole, top, value, less);
    }

    private static void PushHeap<T, TLess>(Span<T> items, int first, int hole, int top, T value, TLess less)
        where TLess : ILessThan<T>
    {
        int parent = (hole - 1) / 2;
        while (hole > top && less.Invoke(items[first + parent], value))
        {
            items[first + hole] = items[first + parent];
            hole = parent;
            parent = (hole - 1) / 2;
        }
        items[first + hole] = value;
    }

    private static void PopHeap<T, TLess>(Span<T> items, int first, int last, int result, TLess less)
        where TLess : ILessThan<T>
    {
        T value = items[result];
        items[result] = items[first];
        AdjustHeap(items, first, 0, last - first, value, less);
    }

    private static void IntroSelect<T, TLess>(Span<T> items, int first, int nth, int last, int depth, TLess less)
        where TLess : ILessThan<T>
    {
        while (last - first > 3)
        {
            if (depth == 0)
            {
                HeapSelect(items, first, nth + 1, last, less);
                Swap(items, first, nth);
                return;
            }
            depth--;
            int cut = PartitionPivot(items, first, last, less);
            if (cut <= nth)
            {
                first = cut;
            }
            else
            {
                last = cut;
            }
        }
        Insertion(items, first, last, less);
    }

    private static void HeapSelect<T, TLess>(Span<T> items, int first, int middle, int last, TLess less)
        where TLess : ILessThan<T>
    {
        MakeHeap(items, first, middle, less);
        for (int i = middle; i < last; i++)
        {
            if (less.Invoke(items[i], items[first]))
            {
                PopHeap(items, first, middle, i, less);
            }
        }
    }

    private static void StableMergeSort<T, TLess>(Span<T> items, TLess less)
        where TLess : ILessThan<T>
    {
        int length = items.Length;
        if (length < 2)
        {
            return;
        }
        T[] buffer = new T[length];
        int width = 1;
        while (width < length)
        {
            int start = 0;
            while (start < length)
            {
                int middle = start + Math.Min(width, length - start);
                int end = middle + Math.Min(width, length - middle);
                int left = start;
                int right = middle;
                int output = start;
                while (left < middle && right < end)
                {
                    if (less.Invoke(items[right], items[left]))
                    {
                        buffer[output++] = items[right++];
                    }
                    else
                    {
                        buffer[output++] = items[left++];
                    }
                }
                while (left < middle)
                {
                    buffer[output++] = items[left++];
                }
                while (right < end)
                {
                    buffer[output++] = items[right++];
                }
                buffer.AsSpan(start, end - start).CopyTo(items.Slice(start, end - start));
                start = end;
            }
            if (width > length / 2)
            {
                break;
            }
            width *= 2;
        }
    }

    private static void StableQSort<T>(Span<T> items, Comparison<T> compare)
    {
        if (items.Length < 2)
        {
            return;
        }
        T[] scratch = new T[items.Length];
        QSortMergeSort(items, scratch, 0, items.Length, compare);
    }

    private static void QSortMergeSort<T>(Span<T> items, T[] scratch, int first, int last, Comparison<T> compare)
    {
        if (last - first <= 1)
        {
            return;
        }
        int middle = first + (last - first) / 2;
        QSortMergeSort(items, scratch, first, middle, compare);
        QSortMergeSort(items, scratch, middle, last, compare);
        int left = first;
        int right = middle;
        int leftRemaining = middle - first;
        int rightRemaining = last - middle;
        int output = 0;
        while (leftRemaining > 0 && rightRemaining > 0)
        {
            if (compare(items[left], items[right]) <= 0)
            {
                scratch[output++] = items[left++];
                leftRemaining--;
            }
            else
            {
                scratch[output++] = items[right++];
                rightRemaining--;
            }
        }
        while (leftRemaining > 0)
        {
            scratch[output++] = items[left++];
            leftRemaining--;
        }
        int copyCount = last - first - rightRemaining;
        scratch.AsSpan(0, copyCount).CopyTo(items.Slice(first, copyCount));
    }

    private static void Swap<T>(Span<T> items, int first, int second)
    {
        T value = items[first];
        items[first] = items[second];
        items[second] = value;
    }

    private static int FloorLog2(int value)
    {
        int result = 0;
        while (value > 1)
        {
            value >>= 1;
            result++;
        }
        return result;
    }

    private readonly struct DelegateLess<T> : ILessThan<T>
    {
        private readonly Func<T, T, bool> less;

        public DelegateLess(Func<T, T, bool> less)
        {
            this.less = less;
        }

        public bool Invoke(T first, T second)
        {
            return less(first, second);
        }
    }

    private readonly struct ComparableLess<T> : ILessThan<T>
        where T : IComparable<T>
    {
        public bool Invoke(T first, T second)
        {
            return first.CompareTo(second) < 0;
        }
    }
}
