# Standard algorithms reference

The native reference runs on GitHub Actions ubuntu-24.04, x86-64. The observed
versions are GCC `13.3.0` (`__VERSION__`) and glibc `2.39`
(`gnu_get_libc_version()`). The reference file records both. Tests must reject a
change until the reference implementation has been checked again.

The runner reported:

```text
g++ (Ubuntu 13.3.0-6ubuntu2~24.04.1) 13.3.0
ldd (Ubuntu GLIBC 2.39-0ubuntu8.12) 2.39
```

Sources:

- GCC 13.3.0, libstdc++ `libstdc++-v3/include/bits/stl_algo.h`:
  [stl_algo.h](https://github.com/gcc-mirror/gcc/blob/releases/gcc-13.3.0/libstdc%2B%2B-v3/include/bits/stl_algo.h).
- GCC 13.3.0, libstdc++ `libstdc++-v3/include/bits/stl_heap.h`:
  [stl_heap.h](https://github.com/gcc-mirror/gcc/blob/releases/gcc-13.3.0/libstdc%2B%2B-v3/include/bits/stl_heap.h).
- glibc 2.39, `stdlib/qsort.c`:
  [qsort.c](https://github.com/bminor/glibc/blob/glibc-2.39/stdlib/qsort.c).

The glibc implementation returns for zero or one element. Otherwise it uses
merge sort, with a 1024-byte stack buffer or a dynamically allocated buffer.
Elements larger than 32 bytes are sorted indirectly. Direct merge has word-32,
word-64 and byte-copy paths. If allocation fails, it uses heap sort. Managed
code uses managed buffers for both stack and allocated cases and an internal
allocation-failure hook to test the fallback. A real managed allocation failure
propagates as OutOfMemoryException rather than selecting heap sort. The harness
intercepts malloc only
during selected qsort calls to exercise the real glibc allocation failure path;
the resulting permutations are compared with the managed fallback. Word and byte copy variants have
the same element comparison and ordering behavior.

The adversarial inputs use the adaptive gas-and-solid technique described in
M. Douglas McIlroy, "A Killer Adversary for Quicksort", Software - Practice
and Experience 29(4), 1999. The harness runs the actual standard algorithms
to construct keys, then runs them again with a fixed comparator for the result.
