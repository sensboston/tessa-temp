// SIMD kernels for the int8 matrix times vector. They follow the design of Tesseract
// 5.5.5 src/arch/intsimdmatrixavx2.cpp (AVX2), intsimdmatrixneon.cpp (NEON, dot
// product) and intsimdmatrixsse.cpp (portable 128 bit path), and compute exactly
// the result of src/arch/intsimdmatrix.cpp: IntSimdMatrix::MatrixDotVector.
//
// Exactness:
// - The sums are done in 32 bit integers. The largest sum is 127 * 128 * n for n inputs
//   (n below 2^16 for any real model), far below 2^31, so no integer overflow.
// - The kernels that use a 16 bit intermediate (AVX2 and AVX-512BW: multiply of an
//   unsigned byte by a signed byte, adjacent pairs added into 16 bits) get the
//   absolute value of the weight (at most 128) as the unsigned operand and the
//   input, with the sign of the weight applied, as the signed one. The inputs must be
//   in [-127, 127] (upstream clips them: FloatToInt8 and the random fill never make
//   -128). Then a pair sum is at most 2 * 128 * 127 = 32512 < 32767, so it never
//   saturates. The weights may use the whole range of int8.
// - AVX-VNNI and AVX-512 also apply the sign of the weight to the input, so they too need
//   inputs in [-127, 127] (negating -128 would wrap), but they have no 16 bit step.
// - The NEON dot product, AdvSimd and portable kernels are exact for every int8 input.
// - The final step is the same as the generic one: (total + bias * 127) as int, converted
//   to float, multiplied by the float scale. The conversion rounds to nearest even in
//   both, and there is no fused multiply-add, so the floats are bit identical.
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace Tesseract.Arch;

/// <summary>One instruction set of the int8 kernels (see IntSimdMatrix.Init for the layout).</summary>
internal interface IIntKernel
{
    // Computes the sums of the weights times the inputs of a set of 4 registers, that is
    // 4 * lanes outputs. w starts at the first weight of the set. u holds the inputs.
    // Groups 0 .. fullGroups - 1 are read from u; if hasTail, one more group is the
    // packed 4 bytes in tail. totals gets 4 * lanes values.
    static abstract void Block4(ReadOnlySpan<sbyte> w, ReadOnlySpan<sbyte> u, int fullGroups, int tail, bool hasTail, Span<int> totals);

    // The same for a set of one register: lanes outputs.
    static abstract void Block1(ReadOnlySpan<sbyte> w, ReadOnlySpan<sbyte> u, int fullGroups, int tail, bool hasTail, Span<int> totals);
}

/// <summary>The driver shared by all kernels: walks the sets, adds the bias, scales.</summary>
internal static class IntSimdKernels
{
    // Number of lanes of the widest kernel (AVX-512: 16) times 4 registers.
    private const int MaxTotals = 64;

    // intsimdmatrix.h: MatrixDotVectorFunction. dim1 outputs, dim2 - 1 inputs, shaped weights wi.
    internal static void Run<TKernel>(int dim1, int dim2, ReadOnlySpan<sbyte> wi, ReadOnlySpan<float> scales, ReadOnlySpan<sbyte> u, Span<float> v)
        where TKernel : struct, IIntKernel
    {
        int numOut = dim1;
        int numIn = dim2 - 1;
        if (numIn < 0 || u.Length < numIn || v.Length < numOut || scales.Length < numOut)
        {
            throw new ArgumentException("IntSimdMatrix: vector too short.");
        }
        int lanes = LanesOf<TKernel>();
        int groups = (numIn + 3) / 4;
        int rowBytes = 4 * groups + 1;
        int paddedOut = (numOut + lanes - 1) / lanes * lanes;
        if (wi.Length < paddedOut * rowBytes)
        {
            throw new ArgumentException("IntSimdMatrix: shaped weights too short.");
        }
        int fullGroups = numIn / 4;
        int rem = numIn - fullGroups * 4;
        bool hasTail = rem != 0;
        int tail = 0;
        for (int k = 0; k < rem; ++k)
        {
            tail |= (byte)u[fullGroups * 4 + k] << (8 * k);
        }
        Span<int> totals = stackalloc int[MaxTotals];
        int output = 0;
        int woff = 0;
        while (output < paddedOut)
        {
            int setSize;
            if (output + 4 * lanes <= paddedOut)
            {
                setSize = 4 * lanes;
                TKernel.Block4(wi.Slice(woff, setSize * rowBytes), u, fullGroups, tail, hasTail, totals);
            }
            else
            {
                setSize = lanes;
                TKernel.Block1(wi.Slice(woff, setSize * rowBytes), u, fullGroups, tail, hasTail, totals);
            }
            ReadOnlySpan<sbyte> bias = wi.Slice(woff + setSize * 4 * groups, setSize);
            int valid = Math.Min(setSize, numOut - output);
            Finish(totals, bias, scales.Slice(output), v.Slice(output), valid, default);
            woff += setSize * rowBytes;
            output += setSize;
        }
    }

    // The integer sums of the first count inputs (count is a multiple of 4, no bias) of rows
    // vectors at once: u holds the vectors with the distance uStride, sums gets for the vector r
    // the dim1 sums at r * sumsStride. The weights of a set are read once for all the vectors,
    // so they stay in the cache. The sums are exactly the first part of the total of Run.
    internal static void PartialSums<TKernel>(int dim1, int dim2, ReadOnlySpan<sbyte> wi, ReadOnlySpan<sbyte> u, int uStride, int rows, int count, Span<int> sums, int sumsStride)
        where TKernel : struct, IIntKernel
    {
        int numOut = dim1;
        int numIn = dim2 - 1;
        if (count < 0 || (count & 3) != 0 || count > numIn || rows < 0 || sumsStride < numOut)
        {
            throw new ArgumentException("IntSimdMatrix: bad partial sum arguments.");
        }
        if (rows == 0)
        {
            return;
        }
        if (uStride < count || u.Length < (rows - 1) * uStride + count || sums.Length < (rows - 1) * sumsStride + numOut)
        {
            throw new ArgumentException("IntSimdMatrix: vector too short.");
        }
        int lanes = LanesOf<TKernel>();
        int groups = (numIn + 3) / 4;
        int rowBytes = 4 * groups + 1;
        int paddedOut = (numOut + lanes - 1) / lanes * lanes;
        if (wi.Length < paddedOut * rowBytes)
        {
            throw new ArgumentException("IntSimdMatrix: shaped weights too short.");
        }
        int fullGroups = count / 4;
        Span<int> totals = stackalloc int[MaxTotals];
        int output = 0;
        int woff = 0;
        while (output < paddedOut)
        {
            int setSize = output + 4 * lanes <= paddedOut ? 4 * lanes : lanes;
            int valid = Math.Min(setSize, numOut - output);
            ReadOnlySpan<sbyte> set = wi.Slice(woff, setSize * rowBytes);
            for (int r = 0; r < rows; ++r)
            {
                ReadOnlySpan<sbyte> ur = u.Slice(r * uStride);
                if (setSize == 4 * lanes)
                {
                    TKernel.Block4(set, ur, fullGroups, 0, false, totals);
                }
                else
                {
                    TKernel.Block1(set, ur, fullGroups, 0, false, totals);
                }
                totals.Slice(0, valid).CopyTo(sums.Slice(r * sumsStride + output));
            }
            woff += setSize * rowBytes;
            output += setSize;
        }
    }

    // The rest of Run after PartialSums: u holds the inputs from firstInput on (a multiple of 4),
    // partial the dim1 sums of the first inputs. v = (partial + sum of the rest + bias * 127) * scale,
    // the same integer as the whole sum of Run, so the floats are bit identical.
    internal static void RunFrom<TKernel>(int dim1, int dim2, ReadOnlySpan<sbyte> wi, ReadOnlySpan<float> scales, int firstInput, ReadOnlySpan<sbyte> u, ReadOnlySpan<int> partial, Span<float> v)
        where TKernel : struct, IIntKernel
    {
        int numOut = dim1;
        int numIn = dim2 - 1;
        if (firstInput < 0 || (firstInput & 3) != 0 || firstInput > numIn)
        {
            throw new ArgumentException("IntSimdMatrix: bad first input.");
        }
        int count = numIn - firstInput;
        if (u.Length < count || v.Length < numOut || scales.Length < numOut || partial.Length < numOut)
        {
            throw new ArgumentException("IntSimdMatrix: vector too short.");
        }
        int lanes = LanesOf<TKernel>();
        int groups = (numIn + 3) / 4;
        int rowBytes = 4 * groups + 1;
        int paddedOut = (numOut + lanes - 1) / lanes * lanes;
        if (wi.Length < paddedOut * rowBytes)
        {
            throw new ArgumentException("IntSimdMatrix: shaped weights too short.");
        }
        int firstGroup = firstInput / 4;
        int fullGroups = count / 4;
        int rem = count - fullGroups * 4;
        bool hasTail = rem != 0;
        int tail = 0;
        for (int k = 0; k < rem; ++k)
        {
            tail |= (byte)u[fullGroups * 4 + k] << (8 * k);
        }
        Span<int> totals = stackalloc int[MaxTotals];
        int output = 0;
        int woff = 0;
        while (output < paddedOut)
        {
            int setSize;
            ReadOnlySpan<sbyte> from;
            if (output + 4 * lanes <= paddedOut)
            {
                setSize = 4 * lanes;
                from = wi.Slice(woff + firstGroup * setSize * 4, setSize * rowBytes - firstGroup * setSize * 4);
                TKernel.Block4(from, u, fullGroups, tail, hasTail, totals);
            }
            else
            {
                setSize = lanes;
                from = wi.Slice(woff + firstGroup * setSize * 4, setSize * rowBytes - firstGroup * setSize * 4);
                TKernel.Block1(from, u, fullGroups, tail, hasTail, totals);
            }
            ReadOnlySpan<sbyte> bias = wi.Slice(woff + setSize * 4 * groups, setSize);
            int valid = Math.Min(setSize, numOut - output);
            Finish(totals, bias, scales.Slice(output), v.Slice(output), valid, partial.Slice(output));
            woff += setSize * rowBytes;
            output += setSize;
        }
    }

    // Lanes of the kernel TKernel (outputs per register).
    private static int LanesOf<TKernel>()
        where TKernel : struct, IIntKernel
    {
        if (typeof(TKernel) == typeof(PortableKernel))
        {
            return PortableKernel.LanesCount;
        }
        if (typeof(TKernel) == typeof(AdvSimdKernel))
        {
            return AdvSimdKernel.LanesCount;
        }
        if (typeof(TKernel) == typeof(DotProdKernel))
        {
            return DotProdKernel.LanesCount;
        }
        if (typeof(TKernel) == typeof(Avx2Kernel))
        {
            return Avx2Kernel.LanesCount;
        }
#if NET10_0_OR_GREATER
        if (typeof(TKernel) == typeof(AvxVnniKernel))
        {
            return AvxVnniKernel.LanesCount;
        }
#endif
        return Avx512Kernel.LanesCount;
    }

    // intsimdmatrix.cpp: the last lines of the loop of MatrixDotVector. v = (total + bias * 127) * scale
    // for the first valid outputs of the set.
    private static void Finish(ReadOnlySpan<int> totals, ReadOnlySpan<sbyte> bias, ReadOnlySpan<float> scales, Span<float> v, int valid, ReadOnlySpan<int> partial)
    {
        bool hasPartial = partial.Length != 0;
        int j = 0;
        for (; j + 4 <= valid; j += 4)
        {
            Vector128<int> b = Vector128.Create(bias[j] * 127, bias[j + 1] * 127, bias[j + 2] * 127, bias[j + 3] * 127);
            Vector128<int> t = Vector128.Create(totals[j], totals[j + 1], totals[j + 2], totals[j + 3]) + b;
            if (hasPartial)
            {
                t += Vector128.Create(partial[j], partial[j + 1], partial[j + 2], partial[j + 3]);
            }
            Vector128<float> s = Vector128.Create(scales[j], scales[j + 1], scales[j + 2], scales[j + 3]);
            Vector128<float> r = Vector128.ConvertToSingle(t) * s;
            v[j] = r.GetElement(0);
            v[j + 1] = r.GetElement(1);
            v[j + 2] = r.GetElement(2);
            v[j + 3] = r.GetElement(3);
        }
        for (; j < valid; ++j)
        {
            int total = totals[j] + bias[j] * 127;
            if (hasPartial)
            {
                total += partial[j];
            }
            v[j] = total * scales[j];
        }
    }

    // Reads 4 inputs at index g * 4 as one little endian int.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ReadGroup(ref sbyte u0, int g)
    {
        return Unsafe.ReadUnaligned<int>(ref Unsafe.As<sbyte, byte>(ref Unsafe.Add(ref u0, g * 4)));
    }
}

/// <summary>Portable Vector128 kernel: no 16 bit intermediate, works on every platform.</summary>
internal struct PortableKernel : IIntKernel
{
    internal const int LanesCount = 4;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> Step(Vector128<int> acc, ref sbyte w0, nuint off, int packed)
    {
        Vector128<int> w = Vector128.LoadUnsafe(ref w0, off).AsInt32();
        Vector128<int> w0v = Vector128.ShiftRightArithmetic(Vector128.ShiftLeft(w, 24), 24);
        Vector128<int> w1v = Vector128.ShiftRightArithmetic(Vector128.ShiftLeft(w, 16), 24);
        Vector128<int> w2v = Vector128.ShiftRightArithmetic(Vector128.ShiftLeft(w, 8), 24);
        Vector128<int> w3v = Vector128.ShiftRightArithmetic(w, 24);
        acc += w0v * Vector128.Create((int)(sbyte)packed);
        acc += w1v * Vector128.Create((int)(sbyte)(packed >> 8));
        acc += w2v * Vector128.Create((int)(sbyte)(packed >> 16));
        acc += w3v * Vector128.Create(packed >> 24);
        return acc;
    }

    public static void Block4(ReadOnlySpan<sbyte> w, ReadOnlySpan<sbyte> u, int fullGroups, int tail, bool hasTail, Span<int> totals)
    {
        ref sbyte w0 = ref MemoryMarshal.GetReference(w);
        ref sbyte u0 = ref MemoryMarshal.GetReference(u);
        Vector128<int> a0 = Vector128<int>.Zero;
        Vector128<int> a1 = Vector128<int>.Zero;
        Vector128<int> a2 = Vector128<int>.Zero;
        Vector128<int> a3 = Vector128<int>.Zero;
        nuint off = 0;
        for (int g = 0; g < fullGroups; ++g)
        {
            int p = IntSimdKernels.ReadGroup(ref u0, g);
            a0 = Step(a0, ref w0, off, p);
            a1 = Step(a1, ref w0, off + 16, p);
            a2 = Step(a2, ref w0, off + 32, p);
            a3 = Step(a3, ref w0, off + 48, p);
            off += 64;
        }
        if (hasTail)
        {
            a0 = Step(a0, ref w0, off, tail);
            a1 = Step(a1, ref w0, off + 16, tail);
            a2 = Step(a2, ref w0, off + 32, tail);
            a3 = Step(a3, ref w0, off + 48, tail);
        }
        ref int t0 = ref MemoryMarshal.GetReference(totals);
        a0.StoreUnsafe(ref t0, 0);
        a1.StoreUnsafe(ref t0, 4);
        a2.StoreUnsafe(ref t0, 8);
        a3.StoreUnsafe(ref t0, 12);
    }

    public static void Block1(ReadOnlySpan<sbyte> w, ReadOnlySpan<sbyte> u, int fullGroups, int tail, bool hasTail, Span<int> totals)
    {
        ref sbyte w0 = ref MemoryMarshal.GetReference(w);
        ref sbyte u0 = ref MemoryMarshal.GetReference(u);
        Vector128<int> a0 = Vector128<int>.Zero;
        nuint off = 0;
        for (int g = 0; g < fullGroups; ++g)
        {
            a0 = Step(a0, ref w0, off, IntSimdKernels.ReadGroup(ref u0, g));
            off += 16;
        }
        if (hasTail)
        {
            a0 = Step(a0, ref w0, off, tail);
        }
        a0.StoreUnsafe(ref MemoryMarshal.GetReference(totals), 0);
    }
}

/// <summary>AVX2: sign, multiply unsigned by signed with pair add (vpmaddubsw), then pair add to 32 bit (vpmaddwd).</summary>
internal struct Avx2Kernel : IIntKernel
{
    internal const int LanesCount = 8;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<int> Step(Vector256<int> acc, ref sbyte w0, nuint off, Vector256<sbyte> input, Vector256<short> ones)
    {
        Vector256<sbyte> w = Vector256.LoadUnsafe(ref w0, off);
        Vector256<sbyte> reps = Avx2.Sign(input, w);
        Vector256<byte> absW = Avx2.Sign(w, w).AsByte();
        Vector256<short> pairs = Avx2.MultiplyAddAdjacent(absW, reps);
        return acc + Avx2.MultiplyAddAdjacent(pairs, ones);
    }

    public static void Block4(ReadOnlySpan<sbyte> w, ReadOnlySpan<sbyte> u, int fullGroups, int tail, bool hasTail, Span<int> totals)
    {
        ref sbyte w0 = ref MemoryMarshal.GetReference(w);
        ref sbyte u0 = ref MemoryMarshal.GetReference(u);
        Vector256<short> ones = Vector256.Create((short)1);
        Vector256<int> a0 = Vector256<int>.Zero;
        Vector256<int> a1 = Vector256<int>.Zero;
        Vector256<int> a2 = Vector256<int>.Zero;
        Vector256<int> a3 = Vector256<int>.Zero;
        nuint off = 0;
        for (int g = 0; g < fullGroups; ++g)
        {
            Vector256<sbyte> input = Vector256.Create(IntSimdKernels.ReadGroup(ref u0, g)).AsSByte();
            a0 = Step(a0, ref w0, off, input, ones);
            a1 = Step(a1, ref w0, off + 32, input, ones);
            a2 = Step(a2, ref w0, off + 64, input, ones);
            a3 = Step(a3, ref w0, off + 96, input, ones);
            off += 128;
        }
        if (hasTail)
        {
            Vector256<sbyte> input = Vector256.Create(tail).AsSByte();
            a0 = Step(a0, ref w0, off, input, ones);
            a1 = Step(a1, ref w0, off + 32, input, ones);
            a2 = Step(a2, ref w0, off + 64, input, ones);
            a3 = Step(a3, ref w0, off + 96, input, ones);
        }
        ref int t0 = ref MemoryMarshal.GetReference(totals);
        a0.StoreUnsafe(ref t0, 0);
        a1.StoreUnsafe(ref t0, 8);
        a2.StoreUnsafe(ref t0, 16);
        a3.StoreUnsafe(ref t0, 24);
    }

    public static void Block1(ReadOnlySpan<sbyte> w, ReadOnlySpan<sbyte> u, int fullGroups, int tail, bool hasTail, Span<int> totals)
    {
        ref sbyte w0 = ref MemoryMarshal.GetReference(w);
        ref sbyte u0 = ref MemoryMarshal.GetReference(u);
        Vector256<short> ones = Vector256.Create((short)1);
        Vector256<int> a0 = Vector256<int>.Zero;
        nuint off = 0;
        for (int g = 0; g < fullGroups; ++g)
        {
            Vector256<sbyte> input = Vector256.Create(IntSimdKernels.ReadGroup(ref u0, g)).AsSByte();
            a0 = Step(a0, ref w0, off, input, ones);
            off += 32;
        }
        if (hasTail)
        {
            a0 = Step(a0, ref w0, off, Vector256.Create(tail).AsSByte(), ones);
        }
        a0.StoreUnsafe(ref MemoryMarshal.GetReference(totals), 0);
    }
}

#if NET10_0_OR_GREATER
/// <summary>AVX-VNNI (256 bit): vpdpbusd accumulates 4 byte products into 32 bits, no 16 bit step.</summary>
internal struct AvxVnniKernel : IIntKernel
{
    internal const int LanesCount = 8;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<int> Step(Vector256<int> acc, ref sbyte w0, nuint off, Vector256<sbyte> input)
    {
        Vector256<sbyte> w = Vector256.LoadUnsafe(ref w0, off);
        Vector256<sbyte> reps = Avx2.Sign(input, w);
        Vector256<byte> absW = Avx2.Sign(w, w).AsByte();
        return AvxVnni.MultiplyWideningAndAdd(acc, absW, reps);
    }

    public static void Block4(ReadOnlySpan<sbyte> w, ReadOnlySpan<sbyte> u, int fullGroups, int tail, bool hasTail, Span<int> totals)
    {
        ref sbyte w0 = ref MemoryMarshal.GetReference(w);
        ref sbyte u0 = ref MemoryMarshal.GetReference(u);
        Vector256<int> a0 = Vector256<int>.Zero;
        Vector256<int> a1 = Vector256<int>.Zero;
        Vector256<int> a2 = Vector256<int>.Zero;
        Vector256<int> a3 = Vector256<int>.Zero;
        nuint off = 0;
        for (int g = 0; g < fullGroups; ++g)
        {
            Vector256<sbyte> input = Vector256.Create(IntSimdKernels.ReadGroup(ref u0, g)).AsSByte();
            a0 = Step(a0, ref w0, off, input);
            a1 = Step(a1, ref w0, off + 32, input);
            a2 = Step(a2, ref w0, off + 64, input);
            a3 = Step(a3, ref w0, off + 96, input);
            off += 128;
        }
        if (hasTail)
        {
            Vector256<sbyte> input = Vector256.Create(tail).AsSByte();
            a0 = Step(a0, ref w0, off, input);
            a1 = Step(a1, ref w0, off + 32, input);
            a2 = Step(a2, ref w0, off + 64, input);
            a3 = Step(a3, ref w0, off + 96, input);
        }
        ref int t0 = ref MemoryMarshal.GetReference(totals);
        a0.StoreUnsafe(ref t0, 0);
        a1.StoreUnsafe(ref t0, 8);
        a2.StoreUnsafe(ref t0, 16);
        a3.StoreUnsafe(ref t0, 24);
    }

    public static void Block1(ReadOnlySpan<sbyte> w, ReadOnlySpan<sbyte> u, int fullGroups, int tail, bool hasTail, Span<int> totals)
    {
        ref sbyte w0 = ref MemoryMarshal.GetReference(w);
        ref sbyte u0 = ref MemoryMarshal.GetReference(u);
        Vector256<int> a0 = Vector256<int>.Zero;
        nuint off = 0;
        for (int g = 0; g < fullGroups; ++g)
        {
            a0 = Step(a0, ref w0, off, Vector256.Create(IntSimdKernels.ReadGroup(ref u0, g)).AsSByte());
            off += 32;
        }
        if (hasTail)
        {
            a0 = Step(a0, ref w0, off, Vector256.Create(tail).AsSByte());
        }
        a0.StoreUnsafe(ref MemoryMarshal.GetReference(totals), 0);
    }
}

#endif

/// <summary>AVX-512BW (512 bit): the AVX2 scheme with 64 byte registers. Only chosen when asked for by name.</summary>
internal struct Avx512Kernel : IIntKernel
{
    internal const int LanesCount = 16;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<int> Step(Vector512<int> acc, ref sbyte w0, nuint off, Vector512<sbyte> input, Vector512<sbyte> negInput, Vector512<short> ones)
    {
        Vector512<sbyte> w = Vector512.LoadUnsafe(ref w0, off);
        // Apply the sign of the weight to the input; a zero weight gives a zero product anyway.
        Vector512<sbyte> reps = Vector512.ConditionalSelect(Vector512.LessThan(w, Vector512<sbyte>.Zero), negInput, input);
        Vector512<byte> absW = Vector512.Abs(w).AsByte();
        Vector512<short> pairs = Avx512BW.MultiplyAddAdjacent(absW, reps);
        return acc + Avx512BW.MultiplyAddAdjacent(pairs, ones);
    }

    public static void Block4(ReadOnlySpan<sbyte> w, ReadOnlySpan<sbyte> u, int fullGroups, int tail, bool hasTail, Span<int> totals)
    {
        ref sbyte w0 = ref MemoryMarshal.GetReference(w);
        ref sbyte u0 = ref MemoryMarshal.GetReference(u);
        Vector512<short> ones = Vector512.Create((short)1);
        Vector512<int> a0 = Vector512<int>.Zero;
        Vector512<int> a1 = Vector512<int>.Zero;
        Vector512<int> a2 = Vector512<int>.Zero;
        Vector512<int> a3 = Vector512<int>.Zero;
        nuint off = 0;
        for (int g = 0; g < fullGroups; ++g)
        {
            Vector512<sbyte> input = Vector512.Create(IntSimdKernels.ReadGroup(ref u0, g)).AsSByte();
            Vector512<sbyte> neg = -input;
            a0 = Step(a0, ref w0, off, input, neg, ones);
            a1 = Step(a1, ref w0, off + 64, input, neg, ones);
            a2 = Step(a2, ref w0, off + 128, input, neg, ones);
            a3 = Step(a3, ref w0, off + 192, input, neg, ones);
            off += 256;
        }
        if (hasTail)
        {
            Vector512<sbyte> input = Vector512.Create(tail).AsSByte();
            Vector512<sbyte> neg = -input;
            a0 = Step(a0, ref w0, off, input, neg, ones);
            a1 = Step(a1, ref w0, off + 64, input, neg, ones);
            a2 = Step(a2, ref w0, off + 128, input, neg, ones);
            a3 = Step(a3, ref w0, off + 192, input, neg, ones);
        }
        ref int t0 = ref MemoryMarshal.GetReference(totals);
        a0.StoreUnsafe(ref t0, 0);
        a1.StoreUnsafe(ref t0, 16);
        a2.StoreUnsafe(ref t0, 32);
        a3.StoreUnsafe(ref t0, 48);
    }

    public static void Block1(ReadOnlySpan<sbyte> w, ReadOnlySpan<sbyte> u, int fullGroups, int tail, bool hasTail, Span<int> totals)
    {
        ref sbyte w0 = ref MemoryMarshal.GetReference(w);
        ref sbyte u0 = ref MemoryMarshal.GetReference(u);
        Vector512<short> ones = Vector512.Create((short)1);
        Vector512<int> a0 = Vector512<int>.Zero;
        nuint off = 0;
        for (int g = 0; g < fullGroups; ++g)
        {
            Vector512<sbyte> input = Vector512.Create(IntSimdKernels.ReadGroup(ref u0, g)).AsSByte();
            a0 = Step(a0, ref w0, off, input, -input, ones);
            off += 64;
        }
        if (hasTail)
        {
            Vector512<sbyte> input = Vector512.Create(tail).AsSByte();
            a0 = Step(a0, ref w0, off, input, -input, ones);
        }
        a0.StoreUnsafe(ref MemoryMarshal.GetReference(totals), 0);
    }
}

/// <summary>ARM64 AdvSimd: widening multiply, pairwise add and accumulate. Exact for every int8.</summary>
internal struct AdvSimdKernel : IIntKernel
{
    internal const int LanesCount = 4;

    // Adds the 16 products of a register (4 outputs x 4 weights) into the two accumulators.
    // Each int of lo holds the sum of two products of one output (outputs 0 and 1),
    // each int of hi the same for outputs 2 and 3.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Step(ref Vector128<int> lo, ref Vector128<int> hi, ref sbyte w0, nuint off, Vector128<sbyte> input)
    {
        Vector128<sbyte> w = Vector128.LoadUnsafe(ref w0, off);
        Vector128<short> pLo = AdvSimd.MultiplyWideningLower(w.GetLower(), input.GetLower());
        Vector128<short> pHi = AdvSimd.MultiplyWideningUpper(w, input);
        lo = AdvSimd.AddPairwiseWideningAndAdd(lo, pLo);
        hi = AdvSimd.AddPairwiseWideningAndAdd(hi, pHi);
    }

    // Adds the two halves of every output: [o0a + o0b, o1a + o1b, o2a + o2b, o3a + o3b].
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> Combine(Vector128<int> lo, Vector128<int> hi)
    {
        return AdvSimd.Arm64.AddPairwise(lo, hi);
    }

    public static void Block4(ReadOnlySpan<sbyte> w, ReadOnlySpan<sbyte> u, int fullGroups, int tail, bool hasTail, Span<int> totals)
    {
        ref sbyte w0 = ref MemoryMarshal.GetReference(w);
        ref sbyte u0 = ref MemoryMarshal.GetReference(u);
        Vector128<int> l0 = Vector128<int>.Zero;
        Vector128<int> h0 = Vector128<int>.Zero;
        Vector128<int> l1 = Vector128<int>.Zero;
        Vector128<int> h1 = Vector128<int>.Zero;
        Vector128<int> l2 = Vector128<int>.Zero;
        Vector128<int> h2 = Vector128<int>.Zero;
        Vector128<int> l3 = Vector128<int>.Zero;
        Vector128<int> h3 = Vector128<int>.Zero;
        nuint off = 0;
        for (int g = 0; g < fullGroups; ++g)
        {
            Vector128<sbyte> input = Vector128.Create(IntSimdKernels.ReadGroup(ref u0, g)).AsSByte();
            Step(ref l0, ref h0, ref w0, off, input);
            Step(ref l1, ref h1, ref w0, off + 16, input);
            Step(ref l2, ref h2, ref w0, off + 32, input);
            Step(ref l3, ref h3, ref w0, off + 48, input);
            off += 64;
        }
        if (hasTail)
        {
            Vector128<sbyte> input = Vector128.Create(tail).AsSByte();
            Step(ref l0, ref h0, ref w0, off, input);
            Step(ref l1, ref h1, ref w0, off + 16, input);
            Step(ref l2, ref h2, ref w0, off + 32, input);
            Step(ref l3, ref h3, ref w0, off + 48, input);
        }
        ref int t0 = ref MemoryMarshal.GetReference(totals);
        Combine(l0, h0).StoreUnsafe(ref t0, 0);
        Combine(l1, h1).StoreUnsafe(ref t0, 4);
        Combine(l2, h2).StoreUnsafe(ref t0, 8);
        Combine(l3, h3).StoreUnsafe(ref t0, 12);
    }

    public static void Block1(ReadOnlySpan<sbyte> w, ReadOnlySpan<sbyte> u, int fullGroups, int tail, bool hasTail, Span<int> totals)
    {
        ref sbyte w0 = ref MemoryMarshal.GetReference(w);
        ref sbyte u0 = ref MemoryMarshal.GetReference(u);
        Vector128<int> l0 = Vector128<int>.Zero;
        Vector128<int> h0 = Vector128<int>.Zero;
        nuint off = 0;
        for (int g = 0; g < fullGroups; ++g)
        {
            Step(ref l0, ref h0, ref w0, off, Vector128.Create(IntSimdKernels.ReadGroup(ref u0, g)).AsSByte());
            off += 16;
        }
        if (hasTail)
        {
            Step(ref l0, ref h0, ref w0, off, Vector128.Create(tail).AsSByte());
        }
        Combine(l0, h0).StoreUnsafe(ref MemoryMarshal.GetReference(totals), 0);
    }
}

/// <summary>ARMv8.2 dot product (sdot): 4 signed byte products summed into each 32 bit lane.</summary>
internal struct DotProdKernel : IIntKernel
{
    internal const int LanesCount = 4;

    public static void Block4(ReadOnlySpan<sbyte> w, ReadOnlySpan<sbyte> u, int fullGroups, int tail, bool hasTail, Span<int> totals)
    {
        ref sbyte w0 = ref MemoryMarshal.GetReference(w);
        ref sbyte u0 = ref MemoryMarshal.GetReference(u);
        Vector128<int> a0 = Vector128<int>.Zero;
        Vector128<int> a1 = Vector128<int>.Zero;
        Vector128<int> a2 = Vector128<int>.Zero;
        Vector128<int> a3 = Vector128<int>.Zero;
        nuint off = 0;
        for (int g = 0; g < fullGroups; ++g)
        {
            Vector128<sbyte> input = Vector128.Create(IntSimdKernels.ReadGroup(ref u0, g)).AsSByte();
            a0 = Dp.DotProduct(a0, Vector128.LoadUnsafe(ref w0, off), input);
            a1 = Dp.DotProduct(a1, Vector128.LoadUnsafe(ref w0, off + 16), input);
            a2 = Dp.DotProduct(a2, Vector128.LoadUnsafe(ref w0, off + 32), input);
            a3 = Dp.DotProduct(a3, Vector128.LoadUnsafe(ref w0, off + 48), input);
            off += 64;
        }
        if (hasTail)
        {
            Vector128<sbyte> input = Vector128.Create(tail).AsSByte();
            a0 = Dp.DotProduct(a0, Vector128.LoadUnsafe(ref w0, off), input);
            a1 = Dp.DotProduct(a1, Vector128.LoadUnsafe(ref w0, off + 16), input);
            a2 = Dp.DotProduct(a2, Vector128.LoadUnsafe(ref w0, off + 32), input);
            a3 = Dp.DotProduct(a3, Vector128.LoadUnsafe(ref w0, off + 48), input);
        }
        ref int t0 = ref MemoryMarshal.GetReference(totals);
        a0.StoreUnsafe(ref t0, 0);
        a1.StoreUnsafe(ref t0, 4);
        a2.StoreUnsafe(ref t0, 8);
        a3.StoreUnsafe(ref t0, 12);
    }

    public static void Block1(ReadOnlySpan<sbyte> w, ReadOnlySpan<sbyte> u, int fullGroups, int tail, bool hasTail, Span<int> totals)
    {
        ref sbyte w0 = ref MemoryMarshal.GetReference(w);
        ref sbyte u0 = ref MemoryMarshal.GetReference(u);
        Vector128<int> a0 = Vector128<int>.Zero;
        nuint off = 0;
        for (int g = 0; g < fullGroups; ++g)
        {
            Vector128<sbyte> input = Vector128.Create(IntSimdKernels.ReadGroup(ref u0, g)).AsSByte();
            a0 = Dp.DotProduct(a0, Vector128.LoadUnsafe(ref w0, off), input);
            off += 16;
        }
        if (hasTail)
        {
            a0 = Dp.DotProduct(a0, Vector128.LoadUnsafe(ref w0, off), Vector128.Create(tail).AsSByte());
        }
        a0.StoreUnsafe(ref MemoryMarshal.GetReference(totals), 0);
    }
}
