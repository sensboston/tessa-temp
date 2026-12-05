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
    public static void Sort<T, TLess>(Span<T> items, TLess less)
        where TLess : ILessThan<T>
        => throw new NotImplementedException();

    /// <summary><see cref="Sort{T, TLess}(Span{T}, TLess)"/> with a delegate comparator.</summary>
    public static void Sort<T>(Span<T> items, Func<T, T, bool> less)
        => throw new NotImplementedException();

    /// <summary><c>std::sort(first, last)</c> with <c>operator&lt;</c>.</summary>
    public static void Sort<T>(Span<T> items)
        where T : IComparable<T>
        => throw new NotImplementedException();

    /// <summary>
    /// Port of <c>std::nth_element(first, nth, last, comp)</c> from libstdc++ (GCC 13):
    /// introselect with depth limit 2 * floor(log2(n)), heap select fallback, final
    /// insertion sort. The whole resulting order of <paramref name="items"/> must match,
    /// not only the element at <paramref name="nth"/>.
    /// </summary>
    public static void NthElement<T, TLess>(Span<T> items, int nth, TLess less)
        where TLess : ILessThan<T>
        => throw new NotImplementedException();

    /// <summary><see cref="NthElement{T, TLess}(Span{T}, int, TLess)"/> with a delegate comparator.</summary>
    public static void NthElement<T>(Span<T> items, int nth, Func<T, T, bool> less)
        => throw new NotImplementedException();

    /// <summary><c>std::nth_element(first, nth, last)</c> with <c>operator&lt;</c>.</summary>
    public static void NthElement<T>(Span<T> items, int nth)
        where T : IComparable<T>
        => throw new NotImplementedException();

    /// <summary>
    /// <c>std::stable_sort</c>. Any correct stable sort gives the same result, so this does
    /// not need to follow the libstdc++ algorithm; it must not allocate more than one
    /// temporary buffer of the input size.
    /// </summary>
    public static void StableSort<T>(Span<T> items, Func<T, T, bool> less)
        => throw new NotImplementedException();

    /// <summary>
    /// Port of glibc 2.39 <c>qsort(base, n, size, compar)</c>: the same algorithm, comparisons
    /// and element moves as the glibc version of the oracle toolchain, including any switch
    /// between algorithms that depends on the element count or size.
    /// <paramref name="compare"/> returns negative, zero or positive like the C comparator.
    /// <paramref name="elementSize"/> is the <c>size</c> argument the C code passes
    /// (<c>sizeof</c> of the element in the native build); glibc may choose its method by it.
    /// </summary>
    public static void QSort<T>(Span<T> items, int elementSize, Comparison<T> compare)
        => throw new NotImplementedException();
}
