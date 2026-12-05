# Standard algorithms reference

The native differential reference was produced on GitHub Actions ubuntu-24.04, x86-64,
with GCC `13.3.0` and glibc `2.39`. The version header in the reference file is checked
against this document. Keep the differential inputs and comparisons unchanged when
replacing the managed implementations.

## Behavioral specification

The implementations below are defined by their observable operations: comparator calls,
swaps, element moves and boundary conditions. Ranges use the half-open form `[first, last)`.
`less(a, b)` is true only when `a` strictly precedes `b`; `swap(x, y)` exchanges the values
at two indices. Let `n` be the range length and `lg(n)` be `floor(log2(n))` for positive `n`.

### Sort

`Sort(items, less)` returns immediately for an empty range. Otherwise it invokes
`IntroLoop(0, n, 2 * lg(n))`, followed by `FinalInsertion(0, n)`.

`IntroLoop(first, last, depth)` repeatedly handles ranges longer than 16 elements. At each
iteration, depth zero causes a heap sort of the range and ends the loop. Otherwise, decrement
depth, partition around a selected pivot to get `cut`, recursively process `[cut, last)` at
the decremented depth, then continue the loop on `[first, cut)`. Ranges of at most 16
finish in the insertion pass.

`PartitionPivot(first, last)` chooses `mid = first + (last - first) / 2`, moves the median of
the values at `first + 1`, `mid`, and `last - 1` into `first`, and returns the cut from an
unguarded partition of `[first + 1, last)` using `items[first]` as pivot.

For `MedianToFirst(result, a, b, c)`, use these ordered comparisons and swaps exactly:

- If `less(a, b)`, then swap `result` with `b` if `less(b, c)`; otherwise swap `result`
  with `c` if `less(a, c)`; otherwise swap `result` with `a`.
- Otherwise, swap `result` with `a` if `less(a, c)`; otherwise swap `result` with `c` if
  `less(b, c)`; otherwise swap `result` with `b`.

`UnguardedPartition(lo, hi, pivot)` repeats the following. Advance `lo` while
`less(items[lo], items[pivot])` is true. Decrement `hi`, then move it left while
`less(items[pivot], items[hi])` is true. If `lo` is not less than `hi`, return `lo`.
Otherwise swap the elements at `lo` and `hi`, increment `lo`, and continue.

`FinalInsertion(first, last)` uses `Insertion(first, last)` when the range has at most 16
elements. For a longer range, first insertion-sort its first 16 elements, then apply
`UnguardedInsert(i)` in increasing index order to each remaining element.

`Insertion(first, last)` visits each index `i` after `first`. If `items[i]` precedes
`items[first]`, save the value, shift the preceding elements right in reverse index order,
and put the saved value at `first`. Otherwise insert it with `UnguardedInsert(i)`.

`UnguardedInsert(i)` saves `items[i]`, then repeatedly moves the preceding element one slot
to the right while the saved value precedes it. It finishes by writing the saved value into
the resulting hole.

The heap fallback is defined by these operations. `HeapSortRange` calls `MakeHeap`, then
repeatedly reduces `last` by one and calls `PopHeap(first, last, last)` while more than one
element remains. `MakeHeap` returns for lengths below two. Starting at parent
`(len - 2) / 2`, it calls `AdjustHeap` for each parent in descending order through zero.

`AdjustHeap(first, hole, len, value)` remembers the original hole as `top`. While
`child < (len - 1) / 2`, it selects the larger child (choosing the left child unless the
right child strictly precedes it), moves that child into the hole, and descends. If `len` is
even and the current child is `(len - 2) / 2`, it moves the lone left child and updates the
hole. It completes by calling `PushHeap(first, hole, top, value)`.

`PushHeap(first, hole, top, value)` moves parents down while the hole is below `top` and the
parent strictly precedes `value`; it then stores `value` in the final hole. `PopHeap` saves
the result element, moves the first element into the result position, and restores the heap
with `AdjustHeap(first, 0, last - first, savedValue)`.

### NthElement

`NthElement(items, nth, less)` returns without work when `n` is zero or `nth == n`.
Otherwise it invokes `IntroSelect(0, nth, n, 2 * lg(n))`.

`IntroSelect(first, nth, last, depth)` partitions while the active range has more than three
elements. At depth zero, it heap-selects through `nth + 1`, swaps the first element with the
nth element, and returns. Otherwise decrement depth, partition the range, and keep the left
part if `cut > nth`, or the right part beginning at `cut` if `cut <= nth`. When at most three
elements remain, insertion-sort the active range.

`HeapSelect(first, middle, last)` builds a heap over `[first, middle)`. For each later
element `i` in increasing order, if `items[i]` precedes the heap root, call
`PopHeap(first, middle, i)`.

### StableSort and QSort

`StableSort(items, less)` must produce the stable ascending sequence: elements for which
neither value strictly precedes the other retain their input order. Any correct stable
algorithm has the same observable result; a merge sort using one temporary buffer is suitable.

For the reference libc, `QSort(items, elementSize, compare)` uses a stable top-down merge
sort with one shared scratch buffer. Split each range at `first + (last - first) / 2`, sort
the left half and then the right half, and merge them. At each merge step compare the left
head with the right head exactly once: when `compare(left, right) <= 0`, write the left head
to scratch; otherwise write the right head. Continue until one half is empty, then append any
remaining left items to scratch. Copy the produced prefix back to the range; any unconsumed
right suffix is already in place. Do not use small-run insertion sorting, pre-checks, or other
comparison shortcuts. This fixed merge order also defines behavior for comparison routines
that do not form a strict weak ordering. The allocation-failure-only libc fallback is outside
the managed contract. Keep `elementSize` in the public signature for compatibility; it does
not affect the result and is intentionally unused.

## Call-site review: possible equal keys

Each listed call was reviewed for whether distinct elements can compare equivalent. A
`MemoryExtensions.Sort` substitution is safe only when the key is unique by construction;
none of these sites establishes that guarantee, so every call remains on `StdAlgorithms`.

| File:line | Comparison key | Can distinct elements compare equal? | Decision |
|---|---|---|---|
| `src/Tesseract.Managed/CCStruct/Blobs.cs:995` | x-coordinate integer | Yes, multiple edges can share an x coordinate. | Keep `StdAlgorithms.Sort`. |
| `src/Tesseract.Managed/CCStruct/Blobs.cs:999` | y-coordinate integer | Yes, multiple edges can share a y coordinate. | Keep `StdAlgorithms.Sort`. |
| `src/Tesseract.Managed/CCStruct/DetLineFit.cs:131` | `KDPairInc` distance key | Yes, separate points can have the same distance. | Keep `StdAlgorithms.NthElement`. |
| `src/Tesseract.Managed/CCStruct/DetLineFit.cs:207` | absolute distance key | Yes, distinct points can have equal absolute distances. | Keep `StdAlgorithms.NthElement`. |
| `src/Tesseract.Managed/CCStruct/LLSQ.cs:235` | input numeric value | Yes, repeated values are allowed. | Keep `StdAlgorithms.NthElement`. |
| `src/Tesseract.Managed/CCStruct/Stats.cs:494` | source bucket count, descending | Yes, different buckets can have equal counts. | Keep `StdAlgorithms.StableSort` (input order matters). |
| `src/Tesseract.Managed/CCUtil/ConsList.cs:703` | caller-provided comparison | Yes; the comparison contract does not require unique keys. | Keep `StdAlgorithms.Sort`. |
| `src/Tesseract.Managed/CCUtil/IntrusiveForwardList.cs:713` | caller-provided comparison | Yes; the comparison contract does not require unique keys. | Keep `StdAlgorithms.Sort`. |
| `src/Tesseract.Managed/CCUtil/IntrusiveList.cs:718` | caller-provided comparison | Yes; the comparison contract does not require unique keys. | Keep `StdAlgorithms.Sort`. |
| `src/Tesseract.Managed/Dict/Trie.cs:266` | byte-array length, descending | Yes, word entries can have the same length. | Keep `StdAlgorithms.Sort`. |
| `src/Tesseract.Managed/Lstm/RecodeBeam.cs:654` | `RecodeNode.score`, descending | Yes, separate nodes can have the same score. | Keep `StdAlgorithms.Sort`. |
| `src/Tesseract.Managed/Textord/TordMain.cs:509` | blob height | Yes, repeated heights are common. | Keep `StdAlgorithms.Sort`. |

The table records the call sites before any later line-number-changing edits. Re-run the call
site search when updating this document so the inventory stays complete.
