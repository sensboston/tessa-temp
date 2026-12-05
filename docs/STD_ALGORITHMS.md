# Sorting algorithms

Tesseract sorts with `std::sort`, `std::nth_element`, `std::stable_sort` and `qsort`. Three of them
are not stable, and some Tesseract comparators are not a strict weak order, so the final order
depends on the exact sequence of comparisons and moves. `CCUtil/StdAlgorithms` must produce the
same order as the native oracle build (GCC `13.3.0`, glibc `2.39`). The native comparison tests
(`tools/reference/010-native-reference.sh`, `StdAlgorithmsTests` and the differential tests of the
modules that sort) check this.

The implementation in `CCUtil/StdAlgorithms.cs` is written from the behavioral specification
below, not from library source code.

## Behavioral specification

Notation: `less(a, b)` is the "goes before" comparator; ranges are half-open `[first, last)`;
`n = last - first`; `lg(n) = floor(log2(n))`; `swap(i, j)` exchanges two elements; `items[i] = x`
is a move. Comparisons are made exactly in the order given, and no others are made.

### Sort(items, less)

1. If `n == 0`, return. Run `IntroLoop(first, last, depth = 2 * lg(n))`, then `FinalInsertion(first, last)`.
2. `IntroLoop(first, last, depth)`: while `last - first > 16`: if `depth == 0`, run
   `HeapSortRange(first, last)` and return; otherwise `depth = depth - 1`,
   `cut = PartitionPivot(first, last)`, `IntroLoop(cut, last, depth)`, `last = cut`.
3. `PartitionPivot(first, last)`: `mid = first + (last - first) / 2`;
   `MedianToFirst(first, first + 1, mid, last - 1)`; return `UnguardedPartition(first + 1, last, pivot = first)`.
4. `MedianToFirst(result, a, b, c)` (comparing the elements at those indices):
   if `less(a, b)`: { if `less(b, c)` swap(result, b); else if `less(a, c)` swap(result, c); else swap(result, a) }
   else: { if `less(a, c)` swap(result, a); else if `less(b, c)` swap(result, c); else swap(result, b) }.
5. `UnguardedPartition(lo, hi, pivot)`: loop forever: while `less(items[lo], items[pivot])`, `lo++`;
   then `hi--`; while `less(items[pivot], items[hi])`, `hi--`; if not `lo < hi`, return `lo`;
   `swap(lo, hi)`; `lo++`.
6. `FinalInsertion(first, last)`: if `n > 16`: `Insertion(first, first + 16)`, then for each `i` from
   `first + 16` to `last - 1`: `UnguardedInsert(i)`; otherwise `Insertion(first, last)`.
7. `Insertion(first, last)`: for `i` from `first + 1` to `last - 1`: if `less(items[i], items[first])`:
   `v = items[i]`; move `items[first .. i-1]` one position to the right (from the end to the
   start); `items[first] = v`; otherwise `UnguardedInsert(i)`.
8. `UnguardedInsert(i)`: `v = items[i]`; `j = i - 1`; while `less(v, items[j])`: `items[i] = items[j]`;
   `i = j`; `j = j - 1`; finally `items[i] = v`.
9. `HeapSortRange(first, last)`: `MakeHeap(first, last)`; then while `last - first > 1`:
   `last = last - 1`; `PopHeap(first, last, result = last)`.
10. `MakeHeap(first, last)`: `len = last - first`; if `len < 2`, return; `parent = (len - 2) / 2`;
    loop: `v = items[first + parent]`; `AdjustHeap(first, parent, len, v)`; if `parent == 0`, return; `parent--`.
11. `AdjustHeap(first, hole, len, v)`: `top = hole`; `child = hole`; while `child < (len - 1) / 2`:
    `child = 2 * (child + 1)`; if `less(items[first + child], items[first + child - 1])`, `child--`;
    `items[first + hole] = items[first + child]`; `hole = child`.
    After the loop: if `len` is even and `child == (len - 2) / 2`: `child = 2 * (child + 1)`;
    `items[first + hole] = items[first + child - 1]`; `hole = child - 1`.
    Then `PushHeap(first, hole, top, v)`.
12. `PushHeap(first, hole, top, v)`: `parent = (hole - 1) / 2`; while `hole > top` and
    `less(items[first + parent], v)`: `items[first + hole] = items[first + parent]`; `hole = parent`;
    `parent = (hole - 1) / 2`. Finally `items[first + hole] = v`.
13. `PopHeap(first, last, result)`: `v = items[result]`; `items[result] = items[first]`;
    `AdjustHeap(first, 0, last - first, v)`.

### NthElement(items, nth, less)

1. `nth` outside `[0, n]` is an error. If `n == 0` or `nth == n`, return.
   Run `IntroSelect(first, nth, last, depth = 2 * lg(n))`.
2. `IntroSelect`: while `last - first > 3`: if `depth == 0`: `HeapSelect(first, nth + 1, last)`;
   `swap(first, nth)`; return. Otherwise `depth--`; `cut = PartitionPivot(first, last)`;
   if `cut <= nth`, `first = cut`, else `last = cut`. After the loop: `Insertion(first, last)`.
3. `HeapSelect(first, middle, last)`: `MakeHeap(first, middle)`; for `i` from `middle` to `last - 1`:
   if `less(items[i], items[first])`, `PopHeap(first, middle, result = i)`.

### StableSort(items, less)

The result of a stable sort is unique for a strict weak order, so any correct stable sort gives
the same result (for example a merge sort with one temporary buffer).

### QSort(items, elementSize, compare)

The reference `qsort` is a stable top-down merge sort. Because some comparators are not a strict
weak order, the exact merge structure matters:

- `MergeSort(b, n)`: if `n <= 1`, return; `n1 = n / 2`; `n2 = n - n1`; `MergeSort(b, n1)`;
  `MergeSort(b + n1, n2)`; `Merge`.
- `Merge`: write index `t = 0` into a scratch buffer `tmp`; left index `i` over the first `n1`
  elements, right index `j` over the next `n2` elements. While `n1 > 0` and `n2 > 0`: if
  `compare(left[i], right[j]) <= 0`, then `tmp[t++] = left[i++]`, `n1--`; else `tmp[t++] = right[j++]`,
  `n2--`. Then, if `n1 > 0`, copy the remaining `n1` left elements to `tmp[t ..]`. Finally copy
  `tmp[0 .. n - n2)` back to `b[0 ..)` (the remaining right elements are already in place).
- One `compare` call per loop iteration as above; no other calls (no pre-checks, no insertion sort
  for short runs, no galloping). `elementSize` does not change the result.

## Where the .NET sort is used instead

Where a comparator can never report two different elements as equivalent (keys unique by
construction), every correct sort gives the same order, and `MemoryExtensions.Sort` is used.
Everywhere else `StdAlgorithms` is used. Call sites:

| Call site | Key | Equal keys possible | Decision |
|---|---|---|---|
| src/Tesseract.Managed/CCStruct/Blobs.cs:995 | Edge x-coordinate (int) | Yes | StdAlgorithms |
| src/Tesseract.Managed/CCStruct/Blobs.cs:999 | Edge y-coordinate (int) | Yes | StdAlgorithms |
| src/Tesseract.Managed/CCStruct/DetLineFit.cs:131 | Distance key (double) | Yes | StdAlgorithms |
| src/Tesseract.Managed/CCStruct/DetLineFit.cs:207 | Distance key (double) | Yes | StdAlgorithms |
| src/Tesseract.Managed/CCStruct/LLSQ.cs:235 | Circular value (T) | Yes | StdAlgorithms |
| src/Tesseract.Managed/Dict/Trie.cs:266 | Word length (int) | Yes | StdAlgorithms |
| src/Tesseract.Managed/CCUtil/ConsList.cs:703 | List element (comparator) | Yes | StdAlgorithms |
| src/Tesseract.Managed/CCUtil/IntrusiveForwardList.cs:713 | List element (comparator) | Yes | StdAlgorithms |
| src/Tesseract.Managed/CCUtil/IntrusiveList.cs:718 | List element (comparator) | Yes | StdAlgorithms |
| src/Tesseract.Managed/Lstm/RecodeBeam.cs:763 | RecodeNode score (double) | Yes | StdAlgorithms |
| src/Tesseract.Managed/Textord/TordMain.cs:509 | Blob height (int) | Yes | StdAlgorithms |
