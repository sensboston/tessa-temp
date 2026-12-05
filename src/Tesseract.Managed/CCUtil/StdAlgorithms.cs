// Exact ports of the C++ and C library sorting algorithms that Tesseract calls.
//
// Tesseract uses std::sort, std::nth_element, std::stable_sort and qsort. std::sort,
// std::nth_element and qsort are not stable: the order of equal elements is decided by the
// algorithm of the library. To get the same results as the native oracle, these ports follow
// the exact algorithms of the oracle toolchain (ubuntu-24.04):
//   - libstdc++ of GCC 13 (bits/stl_algo.h, bits/stl_heap.h, bits/stl_algobase.h),
//   - glibc 2.39 (stdlib/qsort.c and the files it uses).
// Every comparison and every swap or move must happen in the same order as in those sources.

using System;
using System.Collections.Generic;
using System.Threading;

namespace Tesseract.CCUtil;

/// <summary>
/// Strict weak ordering used by the std:: algorithms: <c>Less(a, b)</c> returns true if a
/// goes before b (like a C++ comparator or <c>operator&lt;</c>).
/// </summary>
internal interface ILessThan<T>
{
    bool Less(T a, T b);
}

internal static class StdAlgorithms
{
    /// <summary>
    /// Port of <c>std::sort(first, last, comp)</c> from libstdc++ (GCC 13): introsort loop with
    /// threshold 16, median-of-three pivot moved to first, unguarded partition, heap sort when
    /// the depth limit 2 * floor(log2(n)) is reached, then the final insertion sort.
    /// </summary>
    // GCC 13 bits/stl_algo.h: __sort.
    public static void Sort<T, TLess>(Span<T> items, TLess less)
        where TLess : ILessThan<T>
    {
        if (items.Length == 0)
        {
            return;
        }
        IntroSort(items, 0, items.Length, Depth(items.Length), less);
        if (items.Length > 16)
        {
            Insertion(items, 0, 16, less);
            for (int i = 16; i < items.Length; i++)
            {
                LinearInsert(items, i, less);
            }
        }
        else
        {
            Insertion(items, 0, items.Length, less);
        }
    }

    /// <summary><see cref="Sort{T, TLess}(Span{T}, TLess)"/> with a delegate comparator.</summary>
    // GCC 13 bits/stl_algo.h: __sort with a comparator.
    public static void Sort<T>(Span<T> items, Func<T, T, bool> less)
        => Sort(items, new DelegateLess<T>(less));

    /// <summary><c>std::sort(first, last)</c> with <c>operator&lt;</c>.</summary>
    // GCC 13 bits/stl_algo.h: __sort with operator less-than.
    public static void Sort<T>(Span<T> items)
        where T : IComparable<T>
        => Sort(items, new ComparableLess<T>());

    /// <summary>
    /// Port of <c>std::nth_element(first, nth, last, comp)</c> from libstdc++ (GCC 13):
    /// introselect with depth limit 2 * floor(log2(n)), heap select fallback, final
    /// insertion sort. The whole resulting order of <paramref name="items"/> must match,
    /// not only the element at <paramref name="nth"/>.
    /// </summary>
    // GCC 13 bits/stl_algo.h: __introselect.
    public static void NthElement<T, TLess>(Span<T> items, int nth, TLess less)
        where TLess : ILessThan<T>
    {
        if (nth < 0 || nth > items.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(nth));
        }
        if (nth == items.Length)
        {
            return;
        }
        int first = 0;
        int last = items.Length;
        int depth = Depth(items.Length);
        while (last - first > 3)
        {
            if (depth == 0)
            {
                Interlocked.Increment(ref NthHeapFallbacks);
                HeapSelect(items, first, nth + 1, last, less);
                Swap(items, first, nth);
                return;
            }
            depth--;
            int cut = Partition(items, first, last, less);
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

    /// <summary><see cref="NthElement{T, TLess}(Span{T}, int, TLess)"/> with a delegate comparator.</summary>
    // GCC 13 bits/stl_algo.h: __introselect with a comparator.
    public static void NthElement<T>(Span<T> items, int nth, Func<T, T, bool> less)
        => NthElement(items, nth, new DelegateLess<T>(less));

    /// <summary><c>std::nth_element(first, nth, last)</c> with <c>operator&lt;</c>.</summary>
    // GCC 13 bits/stl_algo.h: __introselect with operator less-than.
    public static void NthElement<T>(Span<T> items, int nth)
        where T : IComparable<T>
        => NthElement(items, nth, new ComparableLess<T>());

    /// <summary>
    /// <c>std::stable_sort</c>. Any correct stable sort gives the same result, so this does
    /// not need to follow the libstdc++ algorithm; it must not allocate more than one
    /// temporary buffer of the input size.
    /// </summary>
    // GCC 13 bits/stl_algo.h: stable_sort, using a stable merge instead.
    public static void StableSort<T>(Span<T> items, Func<T, T, bool> less)
    {
        if (less is null)
        {
            throw new ArgumentNullException(nameof(less));
        }
        if (items.Length <= 1)
        {
            return;
        }
        var buffer = new T[items.Length];
        StableMerge(items, buffer, 0, items.Length, less);
    }

    /// <summary>
    /// Port of glibc 2.39 <c>qsort(base, n, size, compar)</c>: the same algorithm, comparisons
    /// and element moves as the glibc version of the oracle toolchain, including any switch
    /// between algorithms that depends on the element count or size.
    /// <paramref name="compare"/> returns negative, zero or positive like the C comparator.
    /// <paramref name="elementSize"/> is the <c>size</c> argument the C code passes
    /// (<c>sizeof</c> of the element in the native build); glibc may choose its method by it.
    /// </summary>
    // glibc 2.39 stdlib/qsort.c: __qsort_r and qsort.
    public static void QSort<T>(Span<T> items, int elementSize, Comparison<T> compare)
    {
        if (elementSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(elementSize));
        }
        if (compare is null)
        {
            throw new ArgumentNullException(nameof(compare));
        }
        int n = items.Length;
        if (n <= 1)
        {
            Interlocked.Increment(ref QSmall);
            return;
        }
        bool indirect = elementSize > 32;
        long bytes = indirect ? 2L * n * 8 + elementSize : (long)n * elementSize;
        if (bytes <= 1024)
        {
            Interlocked.Increment(ref QStack);
        }
        else
        {
            Interlocked.Increment(ref QAllocated);
        }
        if (indirect)
        {
            Interlocked.Increment(ref QIndirect);
        }
        else if (elementSize == 4)
        {
            Interlocked.Increment(ref QWord32);
        }
        else if (elementSize == 8)
        {
            Interlocked.Increment(ref QWord64);
        }
        else
        {
            Interlocked.Increment(ref QBytes);
        }
        if (bytes > 1024 && ForceQHeapFallback)
        {
            Interlocked.Increment(ref QHeapFallbacks);
            QHeap(items, compare);
            return;
        }
        if (indirect)
        {
            var indices = new int[n];
            var tmp = new int[n];
            for (int i = 0; i < n; i++)
            {
                indices[i] = i;
            }
            IndirectMerge(items, indices, tmp, 0, n, compare);
            for (int i = 0; i < n; i++)
            {
                if (indices[i] == i)
                {
                    continue;
                }
                T value = items[i];
                int j = i;
                while (indices[j] != i)
                {
                    int k = indices[j];
                    items[j] = items[k];
                    indices[j] = j;
                    j = k;
                }
                items[j] = value;
                indices[j] = j;
            }
        }
        else
        {
            var tmp = new T[n];
            QMerge(items, tmp, 0, n, compare);
        }
    }

    // Internal counters and allocation-failure hook for branch tests.
    internal static int SortHeapFallbacks, NthHeapFallbacks;
    internal static int QSmall, QStack, QAllocated, QIndirect, QWord32, QWord64, QBytes, QHeapFallbacks;
    [ThreadStatic] internal static bool ForceQHeapFallback;

    // GCC 13 bits/predefined_ops.h: comparator adapter.
    private readonly struct DelegateLess<T> : ILessThan<T>
    {
        private readonly Func<T, T, bool> less;

        public DelegateLess(Func<T, T, bool> less)
        {
            this.less = less ?? throw new ArgumentNullException(nameof(less));
        }

        public bool Less(T first, T second) => less(first, second);
    }

    // GCC 13 bits/predefined_ops.h: default less-than adapter.
    private readonly struct ComparableLess<T> : ILessThan<T> where T : IComparable<T>
    {
        public bool Less(T first, T second) => first.CompareTo(second) < 0;
    }

    // GCC 13 bits/stl_algobase.h: __lg, doubled for the depth limit.
    private static int Depth(int n)
    {
        int depth = 0;
        while (n > 1)
        {
            n >>= 1;
            depth++;
        }
        return 2 * depth;
    }

    // GCC 13 bits/stl_algobase.h: iter_swap.
    private static void Swap<T>(Span<T> items, int first, int second)
    {
        T value = items[first];
        items[first] = items[second];
        items[second] = value;
    }

    // GCC 13 bits/stl_algo.h: __move_median_to_first and __unguarded_partition_pivot.
    private static int Partition<T, TLess>(Span<T> items, int first, int last, TLess comp)
        where TLess : ILessThan<T>
    {
        int firstCandidate = first + 1;
        int middle = first + (last - first) / 2;
        int lastCandidate = last - 1;
        int median;
        if (comp.Less(items[firstCandidate], items[middle]))
        {
            median = comp.Less(items[middle], items[lastCandidate])
                ? middle
                : comp.Less(items[firstCandidate], items[lastCandidate]) ? lastCandidate : firstCandidate;
        }
        else
        {
            median = comp.Less(items[firstCandidate], items[lastCandidate])
                ? firstCandidate
                : comp.Less(items[middle], items[lastCandidate]) ? lastCandidate : middle;
        }
        Swap(items, first, median);
        int left = first + 1;
        int right = last;
        while (true)
        {
            while (comp.Less(items[left], items[first]))
            {
                left++;
            }
            --right;
            while (comp.Less(items[first], items[right]))
            {
                right--;
            }
            if (left >= right)
            {
                return left;
            }
            Swap(items, left, right);
            left++;
        }
    }

    // GCC 13 bits/stl_algo.h: __introsort_loop and __partial_sort.
    private static void IntroSort<T, TLess>(Span<T> items, int first, int last, int depth, TLess comp)
        where TLess : ILessThan<T>
    {
        while (last - first > 16)
        {
            if (depth == 0)
            {
                Interlocked.Increment(ref SortHeapFallbacks);
                HeapSelect(items, first, last, last, comp);
                for (int end = last; end - first > 1;)
                {
                    --end;
                    PopHeap(items, first, end, end, comp);
                }
                return;
            }
            --depth;
            int cut = Partition(items, first, last, comp);
            IntroSort(items, cut, last, depth, comp);
            last = cut;
        }
    }

    // GCC 13 bits/stl_algo.h: __insertion_sort.
    private static void Insertion<T, TLess>(Span<T> items, int first, int last, TLess comp)
        where TLess : ILessThan<T>
    {
        for (int i = first + 1; i < last; i++)
        {
            if (comp.Less(items[i], items[first]))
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
                LinearInsert(items, i, comp);
            }
        }
    }

    // GCC 13 bits/stl_algo.h: __unguarded_linear_insert.
    private static void LinearInsert<T, TLess>(Span<T> items, int last, TLess comp)
        where TLess : ILessThan<T>
    {
        T value = items[last];
        int next = last - 1;
        while (comp.Less(value, items[next]))
        {
            items[last] = items[next];
            last = next;
            next--;
        }
        items[last] = value;
    }

    // GCC 13 bits/stl_algo.h: __heap_select and bits/stl_heap.h: __make_heap.
    private static void HeapSelect<T, TLess>(Span<T> items, int first, int middle, int last, TLess comp)
        where TLess : ILessThan<T>
    {
        int len = middle - first;
        if (len >= 2)
        {
            for (int parent = (len - 2) / 2; parent >= 0; parent--)
            {
                AdjustHeap(items, first, parent, len, items[first + parent], comp);
            }
        }
        for (int i = middle; i < last; i++)
        {
            if (comp.Less(items[i], items[first]))
            {
                PopHeap(items, first, middle, i, comp);
            }
        }
    }

    // GCC 13 bits/stl_heap.h: __pop_heap.
    private static void PopHeap<T, TLess>(Span<T> items, int first, int last, int result, TLess comp)
        where TLess : ILessThan<T>
    {
        T value = items[result];
        items[result] = items[first];
        AdjustHeap(items, first, 0, last - first, value, comp);
    }

    // GCC 13 bits/stl_heap.h: __adjust_heap and __push_heap.
    private static void AdjustHeap<T, TLess>(Span<T> items, int first, int holeIndex, int len, T value, TLess comp)
        where TLess : ILessThan<T>
    {
        int topIndex = holeIndex;
        int secondChild = holeIndex;
        while (secondChild < (len - 1) / 2)
        {
            secondChild = 2 * (secondChild + 1);
            if (comp.Less(items[first + secondChild], items[first + secondChild - 1]))
            {
                secondChild--;
            }
            items[first + holeIndex] = items[first + secondChild];
            holeIndex = secondChild;
        }
        if ((len & 1) == 0 && secondChild == (len - 2) / 2)
        {
            secondChild = 2 * (secondChild + 1);
            items[first + holeIndex] = items[first + secondChild - 1];
            holeIndex = secondChild - 1;
        }
        int parent = (holeIndex - 1) / 2;
        while (holeIndex > topIndex && comp.Less(items[first + parent], value))
        {
            items[first + holeIndex] = items[first + parent];
            holeIndex = parent;
            parent = (holeIndex - 1) / 2;
        }
        items[first + holeIndex] = value;
    }

    // Stable merge sort in place of GCC 13 bits/stl_algo.h: stable_sort.
    private static void StableMerge<T>(Span<T> items, T[] tmp, int first, int n, Func<T, T, bool> comp)
    {
        if (n <= 1)
        {
            return;
        }
        int n1 = n / 2;
        int n2 = n - n1;
        StableMerge(items, tmp, first, n1, comp);
        StableMerge(items, tmp, first + n1, n2, comp);
        int left = first;
        int right = first + n1;
        int last = first + n;
        int offset = 0;
        while (left < first + n1 && right < last)
        {
            if (comp(items[right], items[left]))
            {
                tmp[offset] = items[right];
                right++;
            }
            else
            {
                tmp[offset] = items[left];
                left++;
            }
            offset++;
        }
        while (left < first + n1)
        {
            tmp[offset] = items[left];
            offset++;
            left++;
        }
        for (int i = 0; i < offset; i++)
        {
            items[first + i] = tmp[i];
        }
    }

    // glibc 2.39 stdlib/qsort.c: msort_with_tmp.
    private static void QMerge<T>(Span<T> b, T[] tmp, int first, int n, Comparison<T> comp)
    {
        if (n <= 1)
        {
            return;
        }
        int n1 = n / 2;
        int n2 = n - n1;
        QMerge(b, tmp, first, n1, comp);
        QMerge(b, tmp, first + n1, n2, comp);
        int b1 = first;
        int b2 = first + n1;
        int last = first + n;
        int offset = 0;
        while (b1 < first + n1 && b2 < last)
        {
            if (comp(b[b1], b[b2]) <= 0)
            {
                tmp[offset] = b[b1];
                b1++;
            }
            else
            {
                tmp[offset] = b[b2];
                b2++;
            }
            offset++;
        }
        while (b1 < first + n1)
        {
            tmp[offset] = b[b1];
            offset++;
            b1++;
        }
        for (int i = 0; i < offset; i++)
        {
            b[first + i] = tmp[i];
        }
    }

    // glibc 2.39 stdlib/qsort.c: indirect_msort_with_tmp and msort_with_tmp.
    private static void IndirectMerge<T>(Span<T> b, int[] indices, int[] tmp, int first, int n, Comparison<T> comp)
    {
        if (n <= 1)
        {
            return;
        }
        int n1 = n / 2;
        int n2 = n - n1;
        IndirectMerge(b, indices, tmp, first, n1, comp);
        IndirectMerge(b, indices, tmp, first + n1, n2, comp);
        int b1 = first;
        int b2 = first + n1;
        int last = first + n;
        int offset = 0;
        while (b1 < first + n1 && b2 < last)
        {
            if (comp(b[indices[b1]], b[indices[b2]]) <= 0)
            {
                tmp[offset] = indices[b1];
                b1++;
            }
            else
            {
                tmp[offset] = indices[b2];
                b2++;
            }
            offset++;
        }
        while (b1 < first + n1)
        {
            tmp[offset] = indices[b1];
            offset++;
            b1++;
        }
        for (int i = 0; i < offset; i++)
        {
            indices[first + i] = tmp[i];
        }
    }

    // glibc 2.39 stdlib/qsort.c: heapsort_r and heapify.
    private static void QHeap<T>(Span<T> b, Comparison<T> comp)
    {
        int n = b.Length - 1;
        if (n == 0)
        {
            return;
        }
        for (int k = n / 2; k >= 0; k--)
        {
            QSift(b, k, n, comp);
        }
        while (true)
        {
            Swap(b, 0, n);
            n--;
            if (n == 0)
            {
                break;
            }
            QSift(b, 0, n, comp);
        }
    }

    // glibc 2.39 stdlib/qsort.c: siftdown.
    private static void QSift<T>(Span<T> b, int k, int n, Comparison<T> comp)
    {
        while (2L * k + 1 <= n)
        {
            int j = 2 * k + 1;
            if (j < n && comp(b[j], b[j + 1]) < 0)
            {
                j++;
            }
            if (comp(b[k], b[j]) >= 0)
            {
                break;
            }
            Swap(b, k, j);
            k = j;
        }
    }
}
