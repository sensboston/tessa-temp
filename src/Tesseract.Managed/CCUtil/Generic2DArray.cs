// Port of Tesseract 5.5.5 src/ccstruct/matrix.h: GENERIC_2D_ARRAY.
// Contiguous row-major storage. TFile DeSerialize is ported (M1.3); training arithmetic and the FILE* variants are not.
using System;
using System.Runtime.CompilerServices;

namespace Tesseract.CCUtil;

internal class Generic2DArray<T> where T : unmanaged
{
    private T[] data = Array.Empty<T>();
    private T empty_;
    internal int Dim1 { get; private set; }
    internal int Dim2 { get; private set; }
    internal Span<T> Data => data.AsSpan(0, Dim1 * Dim2);
    internal Span<T> this[int row] => Data.Slice(row * Dim2, Dim2);

    // matrix.h: GENERIC_2D_ARRAY::GENERIC_2D_ARRAY.
    public Generic2DArray()
    {
    }

    // matrix.h: GENERIC_2D_ARRAY::ResizeNoInit. Padding is at the end, not between rows.
    internal void ResizeNoInit(int size1, int size2, int pad = 0)
    {
        long total = (long)size1 * size2 + pad;
        if (size1 < 0 || size2 < 0 || pad < 0 || total > int.MaxValue)
        {
            return;
        }
        int size = (int)total;
        if (size > data.Length)
        {
            data = new T[size];
        }
        Dim1 = size1;
        Dim2 = size2;
    }

    // matrix.h: GENERIC_2D_ARRAY::Resize.
    internal void Resize(int size1, int size2, T empty)
    {
        ResizeNoInit(size1, size2);
        empty_ = empty;
        Clear();
    }

    // matrix.h: GENERIC_2D_ARRAY::Clear.
    internal void Clear()
    {
        Data.Fill(empty_);
    }

    // matrix.h: GENERIC_2D_ARRAY::DeSerialize(TFile *fp).
    internal bool DeSerialize(TFile fp)
    {
        if (!DeSerializeSize(fp))
        {
            return false;
        }
        if (!fp.DeSerialize(out empty_))
        {
            return false;
        }
        return fp.DeSerialize(Data);
    }

    // matrix.h: GENERIC_2D_ARRAY::DeSerializeSize(TFile *fp).
    private bool DeSerializeSize(TFile fp)
    {
        // The dimensions are read as unsigned, so a negative value fails the bound check.
        if (!fp.DeSerialize(out uint size1))
        {
            return false;
        }
        if (!fp.DeSerialize(out uint size2))
        {
            return false;
        }
        // Arbitrarily limit the number of elements to protect against bad data.
        if (size1 > ushort.MaxValue)
        {
            return false;
        }
        if (size2 > ushort.MaxValue)
        {
            return false;
        }
        // The declared size must be backed by the bytes that remain in the stream
        // (empty_ plus the element data).
        ulong required = ((ulong)size1 * size2 + 1) * (ulong)Unsafe.SizeOf<T>();
        if (required > (ulong)fp.RemainingBytes)
        {
            return false;
        }
        Resize((int)size1, (int)size2, empty_);
        return true;
    }

    // matrix.h: GENERIC_2D_ARRAY::operator=.
    internal void CopyFrom(Generic2DArray<T> src)
    {
        ResizeNoInit(src.Dim1, src.Dim2);
        empty_ = src.empty_;
        src.Data.CopyTo(Data);
    }
}
