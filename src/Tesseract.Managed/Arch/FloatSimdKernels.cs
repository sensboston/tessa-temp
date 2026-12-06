// SIMD kernels for the float dot product. They follow the design of Tesseract 5.5.5
// src/arch/dotproductsse.cpp (4 lanes, no FMA), dotproductavx.cpp (8 lanes, no FMA),
// dotproductfma.cpp (8 lanes, FMA), dotproductavx512.cpp (16 lanes, FMA) and
// dotproductneon.cpp (4 lanes, FMA), and replace DotProductGeneric of
// src/arch/simddetect.cpp when the parameter dotproduct selects them.
//
// Exactness: none of these sums is bit-equal to the generic sequential sum. The order of the
// additions differs, and the FMA kernels do not round the product. The result of every
// kernel is deterministic: for the same kernel and the same inputs it gives the same bits
// on every OS and runtime, because
// - the order of the operations is fixed in the code below (the accumulators take the
//   elements of fixed strides, the accumulators and the lanes are folded in an explicit
//   order, the tail is added one element at a time),
// - the horizontal sums are written with explicit scalar additions, not with Vector.Sum,
//   whose order is not specified,
// - a plain multiply and add is never contracted by the JIT, and a fused multiply-add is
//   exact, so FMA gives the same bits on every CPU that has it.
// Kernels with a different lane count or with or without FMA give different bits.
// The tolerance against the generic sum is stated in docs/SIMD.md.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace Tesseract.Arch;

/// <summary>The float dot product kernels and their selection.</summary>
internal static class FloatSimdKernels
{
    /// <summary>One selectable kernel: the value of the parameter dotproduct and the function.</summary>
    internal sealed class Kernel
    {
        internal Kernel(string name, SimdDetect.DotProductFunction function)
        {
            Name = name;
            Function = function;
        }

        internal string Name { get; }

        internal SimdDetect.DotProductFunction Function { get; }
    }

    // Name of the environment variable that overrides what "auto" selects.
    internal const string OverrideVariable = "TESSERACT_MANAGED_DOTPRODUCT";

    // Built once, thread safely (several engines may select kernels at the same time).
    private static readonly Lazy<IReadOnlyList<Kernel>> available = new Lazy<IReadOnlyList<Kernel>>(BuildAvailable);

    // All kernels that run on this machine, the portable one first.
    internal static IReadOnlyList<Kernel> AvailableKernels => available.Value;

    private static IReadOnlyList<Kernel> BuildAvailable()
    {
        {
            {
                List<Kernel> list = new List<Kernel>();
                if (Vector128.IsHardwareAccelerated)
                {
                    list.Add(new Kernel("sse", DotProductVector128));
                }
                if (AdvSimd.IsSupported)
                {
                    list.Add(new Kernel("neon", DotProductNeon));
                }
                if (Avx.IsSupported && Vector256.IsHardwareAccelerated)
                {
                    list.Add(new Kernel("avx", DotProductVector256));
                    list.Add(new Kernel("avx2", DotProductVector256));
                }
                if (Fma.IsSupported && Avx.IsSupported && Vector256.IsHardwareAccelerated)
                {
                    list.Add(new Kernel("fma", DotProductFma));
                }
                if (Avx512F.IsSupported && Vector512.IsHardwareAccelerated)
                {
                    list.Add(new Kernel("avx512", DotProductAvx512));
                }
                return list;
            }
        }
    }

    // Finds an available kernel by the name of the parameter value; null if there is none.
    internal static Kernel? Find(string name)
    {
        foreach (Kernel k in AvailableKernels)
        {
            if (k.Name == name)
            {
                return k;
            }
        }
        return null;
    }

    // Picks the kernel for "auto". The environment variable TESSERACT_MANAGED_DOTPRODUCT
    // ("generic" or a kernel name) overrides it. Order of preference: FMA (8 lanes), the
    // ARM64 kernel, AVX, the portable Vector128 kernel. AVX-512 is never the default: it
    // is not faster than FMA on the vector lengths of the LSTM and it may lower the clock.
    // Returns null for the generic path.
    internal static Kernel? SelectBest()
    {
        string? requested = Environment.GetEnvironmentVariable(OverrideVariable);
        if (!string.IsNullOrEmpty(requested))
        {
            if (requested == "generic")
            {
                return null;
            }
            Kernel? forced = Find(requested);
            if (forced != null)
            {
                return forced;
            }
        }
        string[] order = { "fma", "neon", "avx", "sse" };
        foreach (string n in order)
        {
            Kernel? k = Find(n);
            if (k != null)
            {
                return k;
            }
        }
        return null;
    }

    // The sum of the 4 lanes in a fixed order: (e0 + e1) + (e2 + e3).
    private static float Sum(Vector128<float> x)
    {
        return (x.GetElement(0) + x.GetElement(1)) + (x.GetElement(2) + x.GetElement(3));
    }

    // The sum of the 8 lanes: the upper half is added to the lower half, then Sum.
    private static float Sum(Vector256<float> x)
    {
        return Sum(x.GetLower() + x.GetUpper());
    }

    // The sum of the 16 lanes: the upper half is added to the lower half, then Sum.
    private static float Sum(Vector512<float> x)
    {
        return Sum(x.GetLower() + x.GetUpper());
    }

    // The tail: the elements from start on, added to the result one by one, like upstream.
    private static float Tail(ReadOnlySpan<float> u, ReadOnlySpan<float> v, int start, float result)
    {
        for (int k = start; k < u.Length; ++k)
        {
            result += u[k] * v[k];
        }
        return result;
    }

    // dotproductsse.cpp: DotProductSSE, the portable version. 4 lanes, 4 accumulators, no FMA.
    internal static float DotProductVector128(ReadOnlySpan<float> u, ReadOnlySpan<float> v)
    {
        Debug.Assert(u.Length == v.Length);
        int n = u.Length;
        v = v.Slice(0, n);
        ref float pu = ref MemoryMarshal.GetReference(u);
        ref float pv = ref MemoryMarshal.GetReference(v);
        Vector128<float> a0 = Vector128<float>.Zero;
        Vector128<float> a1 = Vector128<float>.Zero;
        Vector128<float> a2 = Vector128<float>.Zero;
        Vector128<float> a3 = Vector128<float>.Zero;
        int k = 0;
        for (; k + 16 <= n; k += 16)
        {
            a0 += Vector128.LoadUnsafe(ref pu, (nuint)k) * Vector128.LoadUnsafe(ref pv, (nuint)k);
            a1 += Vector128.LoadUnsafe(ref pu, (nuint)(k + 4)) * Vector128.LoadUnsafe(ref pv, (nuint)(k + 4));
            a2 += Vector128.LoadUnsafe(ref pu, (nuint)(k + 8)) * Vector128.LoadUnsafe(ref pv, (nuint)(k + 8));
            a3 += Vector128.LoadUnsafe(ref pu, (nuint)(k + 12)) * Vector128.LoadUnsafe(ref pv, (nuint)(k + 12));
        }
        Vector128<float> sum = (a0 + a1) + (a2 + a3);
        for (; k + 4 <= n; k += 4)
        {
            sum += Vector128.LoadUnsafe(ref pu, (nuint)k) * Vector128.LoadUnsafe(ref pv, (nuint)k);
        }
        return Tail(u, v, k, Sum(sum));
    }

    // dotproductavx.cpp: DotProductAVX. 8 lanes, 2 accumulators (upstream has 1), no FMA.
    internal static float DotProductVector256(ReadOnlySpan<float> u, ReadOnlySpan<float> v)
    {
        Debug.Assert(u.Length == v.Length);
        int n = u.Length;
        v = v.Slice(0, n);
        ref float pu = ref MemoryMarshal.GetReference(u);
        ref float pv = ref MemoryMarshal.GetReference(v);
        Vector256<float> a0 = Vector256<float>.Zero;
        Vector256<float> a1 = Vector256<float>.Zero;
        int k = 0;
        for (; k + 16 <= n; k += 16)
        {
            a0 += Vector256.LoadUnsafe(ref pu, (nuint)k) * Vector256.LoadUnsafe(ref pv, (nuint)k);
            a1 += Vector256.LoadUnsafe(ref pu, (nuint)(k + 8)) * Vector256.LoadUnsafe(ref pv, (nuint)(k + 8));
        }
        Vector256<float> sum = a0 + a1;
        for (; k + 8 <= n; k += 8)
        {
            sum += Vector256.LoadUnsafe(ref pu, (nuint)k) * Vector256.LoadUnsafe(ref pv, (nuint)k);
        }
        return Tail(u, v, k, Sum(sum));
    }

    // dotproductfma.cpp: DotProductFMA. 8 lanes, 4 accumulators (upstream has 2), FMA.
    internal static float DotProductFma(ReadOnlySpan<float> u, ReadOnlySpan<float> v)
    {
        Debug.Assert(u.Length == v.Length);
        int n = u.Length;
        v = v.Slice(0, n);
        ref float pu = ref MemoryMarshal.GetReference(u);
        ref float pv = ref MemoryMarshal.GetReference(v);
        Vector256<float> a0 = Vector256<float>.Zero;
        Vector256<float> a1 = Vector256<float>.Zero;
        Vector256<float> a2 = Vector256<float>.Zero;
        Vector256<float> a3 = Vector256<float>.Zero;
        int k = 0;
        for (; k + 32 <= n; k += 32)
        {
            a0 = Fma.MultiplyAdd(Vector256.LoadUnsafe(ref pu, (nuint)k), Vector256.LoadUnsafe(ref pv, (nuint)k), a0);
            a1 = Fma.MultiplyAdd(Vector256.LoadUnsafe(ref pu, (nuint)(k + 8)), Vector256.LoadUnsafe(ref pv, (nuint)(k + 8)), a1);
            a2 = Fma.MultiplyAdd(Vector256.LoadUnsafe(ref pu, (nuint)(k + 16)), Vector256.LoadUnsafe(ref pv, (nuint)(k + 16)), a2);
            a3 = Fma.MultiplyAdd(Vector256.LoadUnsafe(ref pu, (nuint)(k + 24)), Vector256.LoadUnsafe(ref pv, (nuint)(k + 24)), a3);
        }
        Vector256<float> sum = (a0 + a1) + (a2 + a3);
        for (; k + 8 <= n; k += 8)
        {
            sum = Fma.MultiplyAdd(Vector256.LoadUnsafe(ref pu, (nuint)k), Vector256.LoadUnsafe(ref pv, (nuint)k), sum);
        }
        return Tail(u, v, k, Sum(sum));
    }

    // dotproductavx512.cpp: DotProductAVX512F. 16 lanes, 2 accumulators (upstream has 1), FMA.
    internal static float DotProductAvx512(ReadOnlySpan<float> u, ReadOnlySpan<float> v)
    {
        Debug.Assert(u.Length == v.Length);
        int n = u.Length;
        v = v.Slice(0, n);
        ref float pu = ref MemoryMarshal.GetReference(u);
        ref float pv = ref MemoryMarshal.GetReference(v);
        Vector512<float> a0 = Vector512<float>.Zero;
        Vector512<float> a1 = Vector512<float>.Zero;
        int k = 0;
        for (; k + 32 <= n; k += 32)
        {
            a0 = Avx512F.FusedMultiplyAdd(Vector512.LoadUnsafe(ref pu, (nuint)k), Vector512.LoadUnsafe(ref pv, (nuint)k), a0);
            a1 = Avx512F.FusedMultiplyAdd(Vector512.LoadUnsafe(ref pu, (nuint)(k + 16)), Vector512.LoadUnsafe(ref pv, (nuint)(k + 16)), a1);
        }
        Vector512<float> sum = a0 + a1;
        for (; k + 16 <= n; k += 16)
        {
            sum = Avx512F.FusedMultiplyAdd(Vector512.LoadUnsafe(ref pu, (nuint)k), Vector512.LoadUnsafe(ref pv, (nuint)k), sum);
        }
        return Tail(u, v, k, Sum(sum));
    }

    // dotproductneon.cpp: DotProductNEON. 4 lanes, 4 accumulators, FMA.
    internal static float DotProductNeon(ReadOnlySpan<float> u, ReadOnlySpan<float> v)
    {
        Debug.Assert(u.Length == v.Length);
        int n = u.Length;
        v = v.Slice(0, n);
        ref float pu = ref MemoryMarshal.GetReference(u);
        ref float pv = ref MemoryMarshal.GetReference(v);
        Vector128<float> a0 = Vector128<float>.Zero;
        Vector128<float> a1 = Vector128<float>.Zero;
        Vector128<float> a2 = Vector128<float>.Zero;
        Vector128<float> a3 = Vector128<float>.Zero;
        int k = 0;
        for (; k + 16 <= n; k += 16)
        {
            a0 = AdvSimd.FusedMultiplyAdd(a0, Vector128.LoadUnsafe(ref pu, (nuint)k), Vector128.LoadUnsafe(ref pv, (nuint)k));
            a1 = AdvSimd.FusedMultiplyAdd(a1, Vector128.LoadUnsafe(ref pu, (nuint)(k + 4)), Vector128.LoadUnsafe(ref pv, (nuint)(k + 4)));
            a2 = AdvSimd.FusedMultiplyAdd(a2, Vector128.LoadUnsafe(ref pu, (nuint)(k + 8)), Vector128.LoadUnsafe(ref pv, (nuint)(k + 8)));
            a3 = AdvSimd.FusedMultiplyAdd(a3, Vector128.LoadUnsafe(ref pu, (nuint)(k + 12)), Vector128.LoadUnsafe(ref pv, (nuint)(k + 12)));
        }
        Vector128<float> sum = (a0 + a1) + (a2 + a3);
        for (; k + 4 <= n; k += 4)
        {
            sum = AdvSimd.FusedMultiplyAdd(sum, Vector128.LoadUnsafe(ref pu, (nuint)k), Vector128.LoadUnsafe(ref pv, (nuint)k));
        }
        return Tail(u, v, k, Sum(sum));
    }
}
