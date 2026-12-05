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
        if (items.Length == 0) return;
        IntroSort(items, 0, items.Length, Depth(items.Length), less);
        if (items.Length > 16)
        {
            Insertion(items, 0, 16, less);
            for (int i = 16; i < items.Length; i++) LinearInsert(items, i, less);
        }
        else Insertion(items, 0, items.Length, less);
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
        if (nth < 0 || nth > items.Length) throw new ArgumentOutOfRangeException(nameof(nth));
        if (nth == items.Length) return;
        int first = 0, last = items.Length, depth = Depth(items.Length);
        while (last - first > 3)
        {
            if (depth-- == 0)
            {
                Interlocked.Increment(ref NthHeapFallbacks);
                HeapSelect(items, first, nth + 1, last, less);
                Swap(items, first, nth);
                return;
            }
            int cut = Partition(items, first, last, less);
            if (cut <= nth) first = cut; else last = cut;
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
        if (less is null) throw new ArgumentNullException(nameof(less));
        if (items.Length <= 1) return;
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
        if (elementSize <= 0) throw new ArgumentOutOfRangeException(nameof(elementSize));
        if (compare is null) throw new ArgumentNullException(nameof(compare));
        int n = items.Length;
        if (n <= 1) { Interlocked.Increment(ref QSmall); return; }
        bool indirect = elementSize > 32;
        long bytes = indirect ? 2L * n * 8 + elementSize : (long)n * elementSize;
        if (bytes <= 1024) Interlocked.Increment(ref QStack);
        else Interlocked.Increment(ref QAllocated);
        if (indirect) Interlocked.Increment(ref QIndirect);
        else if (elementSize == 4) Interlocked.Increment(ref QWord32);
        else if (elementSize == 8) Interlocked.Increment(ref QWord64);
        else Interlocked.Increment(ref QBytes);
        T[]? buffer = null;
        int[]? indices = null, temp = null;
        try
        {
            if (bytes > 1024 && ForceQHeapFallback) throw new OutOfMemoryException();
            if (indirect) { indices = new int[n]; temp = new int[n]; }
            else buffer = new T[n];
        }
        catch (OutOfMemoryException) when (bytes > 1024)
        {
            Interlocked.Increment(ref QHeapFallbacks);
            QHeap(items, compare);
            return;
        }
        if (indirect)
        {
            for (int i = 0; i < n; i++) indices![i] = i;
            IndirectMerge(items, indices!, temp!, 0, n, compare);
            for (int i = 0; i < n; i++)
            {
                if (indices![i] == i) continue;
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
        else QMerge(items, buffer!, 0, n, compare);
    }
    // Internal counters and allocation-failure hook for branch tests.
    internal static int SortHeapFallbacks, NthHeapFallbacks;
    internal static int QSmall, QStack, QAllocated, QIndirect, QWord32, QWord64, QBytes, QHeapFallbacks;
    [ThreadStatic] internal static bool ForceQHeapFallback;

    private readonly struct DelegateLess<T> : ILessThan<T>
    {
        private readonly Func<T, T, bool> less;
        public DelegateLess(Func<T, T, bool> less) => this.less = less ?? throw new ArgumentNullException(nameof(less));
        public bool Less(T a, T b) => less(a, b);
    }
    private readonly struct ComparableLess<T> : ILessThan<T> where T : IComparable<T>
    {
        public bool Less(T a, T b) => a.CompareTo(b) < 0;
    }
    private static int Depth(int n) { int d = 0; while (n > 1) { n >>= 1; d++; } return 2 * d; }
    private static void Swap<T>(Span<T> a, int i, int j) { T t = a[i]; a[i] = a[j]; a[j] = t; }

    // GCC 13 bits/stl_algo.h: __move_median_to_first and __unguarded_partition_pivot.
    private static int Partition<T, L>(Span<T> a, int first, int last, L c) where L : ILessThan<T>
    {
        int x = first + 1, y = first + (last - first) / 2, z = last - 1, median;
        if (c.Less(a[x], a[y]))
            median = c.Less(a[y], a[z]) ? y : c.Less(a[x], a[z]) ? z : x;
        else
            median = c.Less(a[x], a[z]) ? x : c.Less(a[y], a[z]) ? z : y;
        Swap(a, first, median);
        int left = first + 1, right = last;
        while (true)
        {
            while (c.Less(a[left], a[first])) left++;
            --right;
            while (c.Less(a[first], a[right])) right--;
            if (left >= right) return left;
            Swap(a, left++, right);
        }
    }

    // GCC 13 bits/stl_algo.h: __introsort_loop and __partial_sort.
    private static void IntroSort<T, L>(Span<T> a, int first, int last, int depth, L c) where L : ILessThan<T>
    {
        while (last - first > 16)
        {
            if (depth == 0)
            {
                Interlocked.Increment(ref SortHeapFallbacks);
                HeapSelect(a, first, last, last, c);
                for (int end = last; end - first > 1;) { --end; PopHeap(a, first, end, end, c); }
                return;
            }
            --depth;
            int cut = Partition(a, first, last, c);
            IntroSort(a, cut, last, depth, c);
            last = cut;
        }
    }

    // GCC 13 bits/stl_algo.h: __insertion_sort and __unguarded_linear_insert.
    private static void Insertion<T, L>(Span<T> a, int first, int last, L c) where L : ILessThan<T>
    {
        for (int i = first + 1; i < last; i++)
        {
            if (c.Less(a[i], a[first]))
            {
                T value = a[i];
                for (int j = i; j > first; j--) a[j] = a[j - 1];
                a[first] = value;
            }
            else LinearInsert(a, i, c);
        }
    }
    private static void LinearInsert<T, L>(Span<T> a, int i, L c) where L : ILessThan<T>
    {
        T value = a[i]; int next = i - 1;
        while (c.Less(value, a[next])) { a[i] = a[next]; i = next--; }
        a[i] = value;
    }

    // GCC 13 bits/stl_algo.h: __heap_select; bits/stl_heap.h: __make_heap, __pop_heap and __adjust_heap.
    private static void HeapSelect<T, L>(Span<T> a, int first, int middle, int last, L c) where L : ILessThan<T>
    {
        int len = middle - first;
        if (len >= 2)
            for (int parent = (len - 2) / 2; parent >= 0; parent--)
                AdjustHeap(a, first, parent, len, a[first + parent], c);
        for (int i = middle; i < last; i++)
            if (c.Less(a[i], a[first])) PopHeap(a, first, middle, i, c);
    }
    private static void PopHeap<T, L>(Span<T> a, int first, int last, int result, L c) where L : ILessThan<T>
    {
        T value = a[result]; a[result] = a[first];
        AdjustHeap(a, first, 0, last - first, value, c);
    }
    private static void AdjustHeap<T, L>(Span<T> a, int first, int hole, int len, T value, L c) where L : ILessThan<T>
    {
        int top = hole, child = hole;
        while (child < (len - 1) / 2)
        {
            child = 2 * (child + 1);
            if (c.Less(a[first + child], a[first + child - 1])) child--;
            a[first + hole] = a[first + child]; hole = child;
        }
        if ((len & 1) == 0 && child == (len - 2) / 2)
        {
            child = 2 * (child + 1);
            a[first + hole] = a[first + child - 1]; hole = child - 1;
        }
        int parent = (hole - 1) / 2;
        while (hole > top && c.Less(a[first + parent], value))
        {
            a[first + hole] = a[first + parent]; hole = parent; parent = (hole - 1) / 2;
        }
        a[first + hole] = value;
    }

    // Stable merge sort, allowed in place of GCC 13 bits/stl_algo.h: stable_sort.
    private static void StableMerge<T>(Span<T> a, T[] temp, int start, int count, Func<T, T, bool> less)
    {
        if (count <= 1) return;
        int left = count / 2, right = count - left;
        StableMerge(a, temp, start, left, less); StableMerge(a, temp, start + left, right, less);
        int i = start, j = start + left, end = start + count, k = 0;
        while (i < start + left && j < end) temp[k++] = less(a[j], a[i]) ? a[j++] : a[i++];
        while (i < start + left) temp[k++] = a[i++];
        for (int x = 0; x < k; x++) a[start + x] = temp[x];
    }

    // glibc 2.39 stdlib/qsort.c: msort_with_tmp.
    private static void QMerge<T>(Span<T> a, T[] temp, int start, int count, Comparison<T> cmp)
    {
        if (count <= 1) return;
        int left = count / 2, right = count - left;
        QMerge(a, temp, start, left, cmp); QMerge(a, temp, start + left, right, cmp);
        int i = start, j = start + left, end = start + count, k = 0;
        while (i < start + left && j < end) temp[k++] = cmp(a[i], a[j]) <= 0 ? a[i++] : a[j++];
        while (i < start + left) temp[k++] = a[i++];
        for (int x = 0; x < k; x++) a[start + x] = temp[x];
    }
    // glibc 2.39 stdlib/qsort.c: indirect_msort_with_tmp and msort_with_tmp.
    private static void IndirectMerge<T>(Span<T> a, int[] indices, int[] temp, int start, int count, Comparison<T> cmp)
    {
        if (count <= 1) return;
        int left = count / 2, right = count - left;
        IndirectMerge(a, indices, temp, start, left, cmp); IndirectMerge(a, indices, temp, start + left, right, cmp);
        int i = start, j = start + left, end = start + count, k = 0;
        while (i < start + left && j < end) temp[k++] = cmp(a[indices[i]], a[indices[j]]) <= 0 ? indices[i++] : indices[j++];
        while (i < start + left) temp[k++] = indices[i++];
        for (int x = 0; x < k; x++) indices[start + x] = temp[x];
    }
    // glibc 2.39 stdlib/qsort.c: heapsort_r, heapify and siftdown.
    private static void QHeap<T>(Span<T> a, Comparison<T> cmp)
    {
        int n = a.Length - 1;
        if (n == 0) return;
        for (int k = n / 2; k >= 0; k--) QSift(a, k, n, cmp);
        while (true)
        {
            Swap(a, 0, n--);
            if (n == 0) break;
            QSift(a, 0, n, cmp);
        }
    }
    private static void QSift<T>(Span<T> a, int k, int n, Comparison<T> cmp)
    {
        while (2L * k + 1 <= n)
        {
            int j = 2 * k + 1;
            if (j < n && cmp(a[j], a[j + 1]) < 0) j++;
            if (cmp(a[k], a[j]) >= 0) break;
            Swap(a, k, j); k = j;
        }
    }
}
