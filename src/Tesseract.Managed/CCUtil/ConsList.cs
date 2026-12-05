// Port of ccutil/clst.h (Tesseract 5.5.5): ConsList, also known as CLIST.
//
// A singly linked circular list of cons cells: each Link holds a reference to the data, so an
// object can be on many ConsLists at once. Iterator semantics are the same as in
// IntrusiveForwardList (see the rules there): release-build behavior, explicit iterator
// copies, StdAlgorithms.Sort for sorting.
//
// deep_clear in C++ deletes the data objects; here DeepClear() drops the links (the data is
// collected by the GC) and ShallowClear() does the same. Both are kept so ported call sites
// stay recognizable.

using System;

namespace Tesseract.CCUtil;

internal class ConsList<T>
    where T : class
{
    /// <summary>CLIST_LINK: a cons cell.</summary>
    internal sealed class Link
    {
        internal Link? next;
        internal T? data;
    }

    /// <summary>CLIST_ITERATOR.</summary>
    public sealed class Iterator
    {
        internal ConsList<T>? list;
        internal Link? prev;
        internal Link? current;
        internal Link? next;
        internal Link? cycle_pt;
        internal bool ex_current_was_last;
        internal bool ex_current_was_cycle_pt;
        internal bool started_cycling;

        public Iterator() => throw new NotImplementedException();
        public Iterator(ConsList<T> listToIterate) => throw new NotImplementedException();
        public Iterator(Iterator other) => throw new NotImplementedException();
        public Iterator Clone() => throw new NotImplementedException();

        // clst.h: extract_sublist (private in upstream, used by assign_to_sublist).
        internal Link ExtractSublist(Iterator otherIt) => throw new NotImplementedException();

        public void SetToList(ConsList<T> listToIterate) => throw new NotImplementedException();
        public void AddAfterThenMove(T newData) => throw new NotImplementedException();
        public void AddAfterStayPut(T newData) => throw new NotImplementedException();
        public void AddBeforeThenMove(T newData) => throw new NotImplementedException();
        public void AddBeforeStayPut(T newData) => throw new NotImplementedException();
        public void AddListAfter(ConsList<T> listToAdd) => throw new NotImplementedException();
        public void AddListBefore(ConsList<T> listToAdd) => throw new NotImplementedException();
        public T Data() => throw new NotImplementedException();
        public T DataRelative(int offset) => throw new NotImplementedException();
        public T? Forward() => throw new NotImplementedException();
        public T? Extract() => throw new NotImplementedException();
        public T? MoveToFirst() => throw new NotImplementedException();
        public T? MoveToLast() => throw new NotImplementedException();
        public void MarkCyclePt() => throw new NotImplementedException();
        public bool Empty() => throw new NotImplementedException();
        public bool CurrentExtracted() => throw new NotImplementedException();
        public bool AtFirst() => throw new NotImplementedException();
        public bool AtLast() => throw new NotImplementedException();
        public bool CycledList() => throw new NotImplementedException();
        public void AddToEnd(T newData) => throw new NotImplementedException();
        public void Exchange(Iterator otherIt) => throw new NotImplementedException();
        public int Length() => throw new NotImplementedException();
        public void Sort(Comparison<T> comparator) => throw new NotImplementedException();
    }

    internal Link? last;

    public void DeepClear() => throw new NotImplementedException();
    public void ShallowClear() => throw new NotImplementedException();
    public bool Empty() => throw new NotImplementedException();
    public bool Singleton() => throw new NotImplementedException();
    public void ShallowCopy(ConsList<T> fromList) => throw new NotImplementedException();
    public void AssignToSublist(Iterator startIt, Iterator endIt) => throw new NotImplementedException();
    public int Length() => throw new NotImplementedException();
    public void Sort(Comparison<T> comparator) => throw new NotImplementedException();
    public bool AddSorted(Comparison<T> comparator, bool unique, T newData) => throw new NotImplementedException();
    public void SetSubtract(Comparison<T> comparator, bool unique, ConsList<T> minuend, ConsList<T> subtrahend) => throw new NotImplementedException();
}
