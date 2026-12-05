// Sorting algorithms with the same observable results as the native toolchain of the oracle.
//
// Tesseract uses std::sort, std::nth_element, std::stable_sort and qsort. std::sort,
// std::nth_element and qsort are not stable, and some Tesseract comparators are not a strict
// weak order, so the result depends on the exact sequence of comparisons and moves.
// The required behavior is defined in docs/STD_ALGORITHMS.md ("Behavioral specification").
//
// Independent implementation written from the behavioral specification in
// docs/STD_ALGORITHMS.md; not derived from library source code.
using System;

namespace Tesseract.CCUtil;

/// <summary>
/// Strict weak ordering used by the sort algorithms: <c>Less(a, b)</c> returns true if a
/// goes before b.
/// </summary>
internal interface ILessThan<T>
{
    bool Less(T a, T b);
}

internal static class StdAlgorithms
{
    /// <summary>Sort as specified in docs/STD_ALGORITHMS.md (Sort).</summary>
    public static void Sort<T, TLess>(Span<T> items, TLess less)
        where TLess : ILessThan<T>
    {
        throw new NotImplementedException("Sort: to be written from docs/STD_ALGORITHMS.md.");
    }

    /// <summary><see cref="Sort{T, TLess}(Span{T}, TLess)"/> with a delegate comparator.</summary>
    public static void Sort<T>(Span<T> items, Func<T, T, bool> less)
        => Sort(items, new DelegateLess<T>(less));

    /// <summary><see cref="Sort{T, TLess}(Span{T}, TLess)"/> with <see cref="IComparable{T}"/>.</summary>
    public static void Sort<T>(Span<T> items)
        where T : IComparable<T>
        => Sort(items, new ComparableLess<T>());

    /// <summary>
    /// NthElement as specified in docs/STD_ALGORITHMS.md (NthElement). The whole resulting order
    /// of <paramref name="items"/> must match, not only the element at <paramref name="nth"/>.
    /// Throws <see cref="ArgumentOutOfRangeException"/> if nth is outside [0, items.Length].
    /// </summary>
    public static void NthElement<T, TLess>(Span<T> items, int nth, TLess less)
        where TLess : ILessThan<T>
    {
        throw new NotImplementedException("NthElement: to be written from docs/STD_ALGORITHMS.md.");
    }

    /// <summary><see cref="NthElement{T, TLess}(Span{T}, int, TLess)"/> with a delegate comparator.</summary>
    public static void NthElement<T>(Span<T> items, int nth, Func<T, T, bool> less)
        => NthElement(items, nth, new DelegateLess<T>(less));

    /// <summary><see cref="NthElement{T, TLess}(Span{T}, int, TLess)"/> with <see cref="IComparable{T}"/>.</summary>
    public static void NthElement<T>(Span<T> items, int nth)
        where T : IComparable<T>
        => NthElement(items, nth, new ComparableLess<T>());

    /// <summary>
    /// Stable sort. Any correct stable sort gives the same result; at most one temporary buffer
    /// of the input size. Throws <see cref="ArgumentNullException"/> if less is null.
    /// </summary>
    public static void StableSort<T>(Span<T> items, Func<T, T, bool> less)
    {
        throw new NotImplementedException("StableSort: to be written from docs/STD_ALGORITHMS.md.");
    }

    /// <summary>
    /// QSort as specified in docs/STD_ALGORITHMS.md (QSort). <paramref name="compare"/> returns
    /// negative, zero or positive like a C comparator. <paramref name="elementSize"/> is the size
    /// argument of the C call; it must be positive and does not change the result.
    /// Throws <see cref="ArgumentOutOfRangeException"/> if elementSize is not positive and
    /// <see cref="ArgumentNullException"/> if compare is null.
    /// </summary>
    public static void QSort<T>(Span<T> items, int elementSize, Comparison<T> compare)
    {
        throw new NotImplementedException("QSort: to be written from docs/STD_ALGORITHMS.md.");
    }

    // Adapter from a delegate to ILessThan.
    private readonly struct DelegateLess<T> : ILessThan<T>
    {
        private readonly Func<T, T, bool> less;

        public DelegateLess(Func<T, T, bool> less)
        {
            this.less = less ?? throw new ArgumentNullException(nameof(less));
        }

        public bool Less(T first, T second) => less(first, second);
    }

    // Adapter from IComparable to ILessThan.
    private readonly struct ComparableLess<T> : ILessThan<T> where T : IComparable<T>
    {
        public bool Less(T first, T second) => first.CompareTo(second) < 0;
    }
}
