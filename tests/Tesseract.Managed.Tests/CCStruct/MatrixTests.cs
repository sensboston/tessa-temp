// Port of unittest/matrix_deserializesize_test.cc (GENERIC_2D_ARRAY<int8_t>).
// Skipped: FileDeSerializeRejectsOversizedProduct and FileDeSerializeAcceptsLargeMatrix.
// They test the FILE* variant of DeSerialize, which is not ported (the LSTM path reads
// models only through TFile; ccstruct/matrix.h FILE* is for legacy files).
using System.Collections.Generic;
using Tesseract.CCUtil;

namespace Tesseract.Tests.CCStruct;

public sealed class MatrixDeserializeSizeTests
{
    private static byte[] MakeMatrixBlob(int dim1, int dim2, int numCells)
    {
        var data = new List<byte>();
        for (int i = 0; i < 4; ++i)
        {
            data.Add((byte)((dim1 >> (8 * i)) & 0xFF));
        }
        for (int i = 0; i < 4; ++i)
        {
            data.Add((byte)((dim2 >> (8 * i)) & 0xFF));
        }
        data.Add(0); // empty_
        for (int i = 0; i < numCells; ++i)
        {
            data.Add(0);
        }
        return data.ToArray();
    }

    private static bool DeSerializeMatrix(byte[] blob, Generic2DArray<sbyte> m)
    {
        var fp = new TFile();
        fp.Open(blob);
        if (fp.RemainingBytes != blob.Length)
        {
            return false;
        }
        return m.DeSerialize(fp);
    }

    [Fact]
    public void AcceptsValidMatrix()
    {
        var m = new Generic2DArray<sbyte>();
        Assert.True(DeSerializeMatrix(MakeMatrixBlob(2, 3, 6), m));
        Assert.Equal(2, m.Dim1);
        Assert.Equal(3, m.Dim2);
    }

    [Fact]
    public void RejectsNegativeDim()
    {
        var m = new Generic2DArray<sbyte>();
        Assert.False(DeSerializeMatrix(MakeMatrixBlob(-1, -1, 1), m));
    }

    [Fact]
    public void RejectsNegativeDim2()
    {
        var m = new Generic2DArray<sbyte>();
        Assert.False(DeSerializeMatrix(MakeMatrixBlob(3, -1, 0), m));
    }

    [Fact]
    public void RejectsOverflowingProduct()
    {
        var m = new Generic2DArray<sbyte>();
        Assert.False(DeSerializeMatrix(MakeMatrixBlob(65535, 65535, 0), m));
    }

    [Fact]
    public void RejectsOversizedDim()
    {
        var m = new Generic2DArray<sbyte>();
        Assert.False(DeSerializeMatrix(MakeMatrixBlob(65536, 1, 0), m));
    }

    [Fact]
    public void RejectsDeclaredSizeLargerThanStream()
    {
        // 32768 * 65535 = 2147450880 < INT32_MAX, but the blob carries only a
        // handful of payload bytes.
        var m = new Generic2DArray<sbyte>();
        Assert.False(DeSerializeMatrix(MakeMatrixBlob(32768, 65535, 8), m));
    }

    [Fact]
    public void AcceptsLargeFullyBackedMatrix()
    {
        var m = new Generic2DArray<sbyte>();
        Assert.True(DeSerializeMatrix(MakeMatrixBlob(65535, 1, 65535), m));
        Assert.Equal(65535, m.Dim1);
        Assert.Equal(1, m.Dim2);
    }

    [Fact]
    public void ResizeNoInitAcceptsSizeAboveFormerDoSCap()
    {
        var m = new Generic2DArray<sbyte>();
        m.ResizeNoInit(10001, 10000); // 100010000 elements, > 100000000
        Assert.Equal(10001, m.Dim1);
        Assert.Equal(10000, m.Dim2);
    }

    [Fact]
    public void ResizeNoInitRejectsNegative()
    {
        var m = new Generic2DArray<sbyte>();
        m.ResizeNoInit(-1, -1);
        Assert.Equal(0, m.Dim1);
        Assert.Equal(0, m.Dim2);
    }

    [Fact]
    public void ResizeNoInitRejectsOverflowingProduct()
    {
        var m = new Generic2DArray<sbyte>();
        m.ResizeNoInit(65535, 65535);
        Assert.Equal(0, m.Dim1);
        Assert.Equal(0, m.Dim2);
    }
}
