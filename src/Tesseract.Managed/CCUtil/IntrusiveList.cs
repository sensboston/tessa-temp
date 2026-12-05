// Port of ccutil/elst2.h (Tesseract 5.5.5): IntrusiveList, also known as ELIST2.
//
// A doubly linked circular list whose link field is embedded in the element (T derives from
// IntrusiveList<T>.Link). The list stores only a pointer to its last element; the
// first element is last.next. Iterators keep prev / current / next and the cycle point, and
// support mutation while iterating: this is relied on all over textord, so the semantics must
// stay exactly as upstream, including the state after Extract().
//
// Rules of this port:
// - Behavior follows the upstream release build (NDEBUG). Checks that upstream performs only
//   without NDEBUG become Debug.Assert. Checks that upstream always performs (for example
//   BAD_SUBLIST in extract_sublist, LIST_NOT_EMPTY in assign_to_sublist) throw
//   TessErrorException.
// - C++ copies iterators by value (Iterator temp_it = *this). In C# the iterator is a class,
//   so every such copy must be explicit: new Iterator(other) or other.Clone().
// - clear() in C++ deletes the elements. Here Clear() unlinks them and sets each next to null.
// - Sorting uses StdAlgorithms.Sort (exact std::sort of libstdc++), comparator(a, b) < 0.

using System;

namespace Tesseract.CCUtil;

internal class IntrusiveList<T>
    where T : IntrusiveList<T>.Link
{
    /// <summary>Base class of every element type: the embedded link (ELIST2_LINK).</summary>
    public abstract class Link
    {
        internal T? prev;
        internal T? next;

        /// <summary>The C++ copy constructor and assignment reset the link; call this after
        /// copying an element field by field.</summary>
        protected void ResetLink() => prev = next = null;
    }

    /// <summary>ELIST2_ITERATOR.</summary>
    public sealed class Iterator
    {
        internal IntrusiveList<T>? list;
        internal T? prev;
        internal T? current;
        internal T? next;
        internal T? cycle_pt;
        internal bool ex_current_was_last;
        internal bool ex_current_was_cycle_pt;
        internal bool started_cycling;

        /// <summary>Iterator with no list (upstream default constructor).</summary>
        public Iterator() => throw new NotImplementedException();

        /// <summary>Iterator set to the start of <paramref name="listToIterate"/>.</summary>
        public Iterator(IntrusiveList<T> listToIterate) => throw new NotImplementedException();

        /// <summary>Copy of another iterator: all fields copied (C++ copy by value).</summary>
        public Iterator(Iterator other) => throw new NotImplementedException();

        /// <summary>Same as <see cref="Iterator(Iterator)"/>.</summary>
        public Iterator Clone() => throw new NotImplementedException();

        // elst2.h: extract_sublist (private in upstream, used by assign_to_sublist).
        internal T ExtractSublist(Iterator otherIt) => throw new NotImplementedException();

        public void SetToList(IntrusiveList<T> listToIterate) => throw new NotImplementedException();
        public void AddAfterThenMove(T newElement) => throw new NotImplementedException();
        public void AddAfterStayPut(T newElement) => throw new NotImplementedException();
        public void AddBeforeThenMove(T newElement) => throw new NotImplementedException();
        public void AddBeforeStayPut(T newElement) => throw new NotImplementedException();
        public void AddListAfter(IntrusiveList<T> listToAdd) => throw new NotImplementedException();
        public void AddListBefore(IntrusiveList<T> listToAdd) => throw new NotImplementedException();
        public T Data() => throw new NotImplementedException();
        public T DataRelative(int offset) => throw new NotImplementedException();
        public T? Forward() => throw new NotImplementedException();
        public T? Backward() => throw new NotImplementedException();
        public T? Extract() => throw new NotImplementedException();
        public T? MoveToFirst() => throw new NotImplementedException();
        public T? MoveToLast() => throw new NotImplementedException();
        public void MarkCyclePt() => throw new NotImplementedException();
        public bool Empty() => throw new NotImplementedException();
        public bool CurrentExtracted() => throw new NotImplementedException();
        public bool AtFirst() => throw new NotImplementedException();
        public bool AtLast() => throw new NotImplementedException();
        public bool CycledList() => throw new NotImplementedException();
        public void AddToEnd(T newElement) => throw new NotImplementedException();
        public void Exchange(Iterator otherIt) => throw new NotImplementedException();
        public int Length() => throw new NotImplementedException();
        public void Sort(Comparison<T> comparator) => throw new NotImplementedException();
    }

    internal T? last;

    public T? First() => throw new NotImplementedException();
    public void Clear() => throw new NotImplementedException();
    public void DeepCopy(IntrusiveList<T> srcList, Func<T, T> copier) => throw new NotImplementedException();
    public bool Empty() => throw new NotImplementedException();
    public bool Singleton() => throw new NotImplementedException();
    public void ShallowCopy(IntrusiveList<T> fromList) => throw new NotImplementedException();
    public void AssignToSublist(Iterator startIt, Iterator endIt) => throw new NotImplementedException();
    public int Length() => throw new NotImplementedException();
    public void Sort(Comparison<T> comparator) => throw new NotImplementedException();
    public void AddSorted(Comparison<T> comparator, T newLink) => throw new NotImplementedException();
}
