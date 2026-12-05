// Port of unittest/matrix_test.cc (GENERIC_2D_ARRAY: RotatingTranspose and the padding of copies)
// and unit tests of the other members of the array and of BandTriMatrix. The ported
// matrix_deserializesize_test.cc is in MatrixTests.cs.

using Tesseract.CCUtil;

namespace Tesseract.Tests.CCStruct;

public sealed class MatrixArrayTests
{
    private const int kNumDims = 4;
    private const int kInputSize = 120;

    // matrix_test.cc: MatrixTest::MatrixTest. Fills src with data so it can pretend to be a tensor
    // thus: dims = [5, 4, 3, 2], array = [0, 1, 2, ....119]
    private static Generic2DArray<int> MakeSource(out int[] dims)
    {
        var src = new Generic2DArray<int>();
        src.Resize(1, kInputSize, 0);
        for (int i = 0; i < kInputSize; ++i)
        {
            src.put(0, i, i);
        }
        dims = new int[kNumDims];
        for (int i = 0; i < kNumDims; ++i)
        {
            dims[i] = 5 - i;
        }
        return src;
    }

    // dims=[5, 4, 3, 2]->[5, 2, 4, 3]
    // matrix_test.cc: MatrixTest.RotatingTranspose_3_1.
    [Fact]
    public void RotatingTranspose_3_1()
    {
        Generic2DArray<int> src = MakeSource(out int[] dims);
        var m = new Generic2DArray<int>();
        src.RotatingTranspose(dims, kNumDims, 3, 1, m);
        m.ResizeNoInit(kInputSize / 3, 3);
        // output tensor=[[[[0, 2, 4][6, 8, 10][12, 14, 16][18, 20, 22]]
        //                 [[1, 3, 5][7, 9, 11][13, 15, 17][19, 21, 23]]]
        //                [[[24, 26, 28]...
        Assert.Equal(0, m[0, 0]);
        Assert.Equal(2, m[0, 1]);
        Assert.Equal(4, m[0, 2]);
        Assert.Equal(6, m[1, 0]);
        Assert.Equal(1, m[4, 0]);
        Assert.Equal(24, m[8, 0]);
        Assert.Equal(26, m[8, 1]);
        Assert.Equal(25, m[12, 0]);
    }

    // dims=[5, 4, 3, 2]->[3, 5, 4, 2]
    // matrix_test.cc: MatrixTest.RotatingTranspose_2_0.
    [Fact]
    public void RotatingTranspose_2_0()
    {
        Generic2DArray<int> src = MakeSource(out int[] dims);
        var m = new Generic2DArray<int>();
        src.RotatingTranspose(dims, kNumDims, 2, 0, m);
        m.ResizeNoInit(kInputSize / 2, 2);
        // output tensor=[[[[0, 1][6, 7][12, 13][18, 19]]
        //                 [[24, 25][30, 31][36, 37][42, 43]]
        //                 [[48, 49][54, 55][60, 61][66, 67]]
        //                 [[72, 73][78, 79][84, 85][90, 91]]
        //                 [[96, 97][102, 103][108, 109][114, 115]]]
        //                [[[2,3]...
        Assert.Equal(0, m[0, 0]);
        Assert.Equal(1, m[0, 1]);
        Assert.Equal(6, m[1, 0]);
        Assert.Equal(7, m[1, 1]);
        Assert.Equal(24, m[4, 0]);
        Assert.Equal(25, m[4, 1]);
        Assert.Equal(30, m[5, 0]);
        Assert.Equal(2, m[20, 0]);
    }

    // dims=[5, 4, 3, 2]->[5, 3, 2, 4]
    // matrix_test.cc: MatrixTest.RotatingTranspose_1_3.
    [Fact]
    public void RotatingTranspose_1_3()
    {
        Generic2DArray<int> src = MakeSource(out int[] dims);
        var m = new Generic2DArray<int>();
        src.RotatingTranspose(dims, kNumDims, 1, 3, m);
        m.ResizeNoInit(kInputSize / 4, 4);
        // output tensor=[[[[0, 6, 12, 18][1, 7, 13, 19]]
        //                 [[2, 8, 14, 20][3, 9, 15, 21]]
        //                 [[4, 10, 16, 22][5, 11, 17, 23]]]
        //                [[[24, 30, 36, 42]...
        Assert.Equal(0, m[0, 0]);
        Assert.Equal(6, m[0, 1]);
        Assert.Equal(1, m[1, 0]);
        Assert.Equal(2, m[2, 0]);
        Assert.Equal(3, m[3, 0]);
        Assert.Equal(4, m[4, 0]);
        Assert.Equal(5, m[5, 0]);
        Assert.Equal(24, m[6, 0]);
        Assert.Equal(30, m[6, 1]);
    }

    // dims=[5, 4, 3, 2]->[4, 3, 5, 2]
    // matrix_test.cc: MatrixTest.RotatingTranspose_0_2.
    [Fact]
    public void RotatingTranspose_0_2()
    {
        Generic2DArray<int> src = MakeSource(out int[] dims);
        var m = new Generic2DArray<int>();
        src.RotatingTranspose(dims, kNumDims, 0, 2, m);
        m.ResizeNoInit(kInputSize / 2, 2);
        // output tensor=[[[[0, 1][24, 25][48, 49][72, 73][96, 97]]
        //                 [[2, 3][26, 27][50, 51][74, 75][98, 99]]
        //                 [[4, 5][28, 29][52, 53][76, 77][100, 101]]]
        //                [[[6, 7]...
        Assert.Equal(0, m[0, 0]);
        Assert.Equal(1, m[0, 1]);
        Assert.Equal(24, m[1, 0]);
        Assert.Equal(25, m[1, 1]);
        Assert.Equal(96, m[4, 0]);
        Assert.Equal(97, m[4, 1]);
        Assert.Equal(2, m[5, 0]);
        Assert.Equal(6, m[15, 0]);
    }

    // Tests that a copy of an array keeps the padding requested by ResizeNoInit, as NetworkIO
    // relies on it for the SIMD code reading an int8_t array.
    // matrix_test.cc: MatrixTest.CopyKeepsPadding. The C++ move constructor has no counterpart:
    // the "moved" array is the source itself.
    [Fact]
    public void CopyKeepsPadding()
    {
        const int kDim1 = 5;
        const int kDim2 = 3;
        const int kPad = 31;
        var src = new Generic2DArray<sbyte>();
        src.ResizeNoInit(kDim1, kDim2, kPad);
        src.Clear();
        var assigned = new Generic2DArray<sbyte>();
        assigned.CopyFrom(src);
        Assert.Equal(kDim1, assigned.Dim1);
        Assert.Equal(kDim2, assigned.Dim2);
        Assert.Equal(kDim1 * kDim2 + kPad, assigned.SizeAllocated);
        var constructed = new Generic2DArray<sbyte>(src);
        Assert.Equal(kDim1 * kDim2 + kPad, constructed.SizeAllocated);
        // The padding also survives a copy of a copy.
        var moved = src;
        assigned = new Generic2DArray<sbyte>();
        assigned.CopyFrom(moved);
        Assert.Equal(kDim1 * kDim2 + kPad, assigned.SizeAllocated);
    }

    [Fact]
    public void ResizeFillsWithTheEmptyValueAndPaddingGrowsTheAllocation()
    {
        var array = new Generic2DArray<int>();
        array.Resize(2, 2, 7);
        Assert.Equal(new[] { 7, 7, 7, 7 }, array.Data.ToArray());
        Assert.Equal(7, array.Empty);
        array.ResizeNoInit(1, 2, 3);
        Assert.Equal(5, array.SizeAllocated);
        Assert.Equal(2, array.Data.Length);
        // Invalid sizes are rejected and leave the array as it is.
        array.ResizeNoInit(-1, 2);
        Assert.Equal(1, array.Dim1);
    }

    [Fact]
    public void ResizeWithCopyKeepsTheOldDataAndFillsTheRestWithTheEmptyValue()
    {
        var array = new Generic2DArray<int>(2, 2, -1);
        array.put(0, 0, 1);
        array.put(0, 1, 2);
        array.put(1, 0, 3);
        array.put(1, 1, 4);
        array.ResizeWithCopy(3, 3);
        Assert.Equal(3, array.Dim1);
        Assert.Equal(3, array.Dim2);
        Assert.Equal(new[] { 1, 2, -1, 3, 4, -1, -1, -1, -1 }, array.Data.ToArray());
        array.ResizeWithCopy(1, 2);
        Assert.Equal(new[] { 1, 2 }, array.Data.ToArray());
        // The same size keeps the array as it is.
        array.ResizeWithCopy(1, 2);
        Assert.Equal(new[] { 1, 2 }, array.Data.ToArray());
    }

    [Fact]
    public void IndexAndAccessorsAreColumnMajor()
    {
        var array = new Generic2DArray<int>(3, 4, 0);
        Assert.Equal(12, array.num_elements());
        Assert.Equal(1 * 4 + 2, array.index(1, 2));
        array[1, 2] = 9;
        Assert.Equal(9, array.get(1, 2));
        array.put(2, 3, 5);
        Assert.Equal(5, array.Data[2 * 4 + 3]);
        Assert.Equal(5, array[2][3]);
    }

    [Fact]
    public void BandTriMatrixIndexesBandsAndRejectsOutsideCells()
    {
        var band = new BandTriMatrix<int>(5, 3, -1);
        Assert.Equal(5, band.dimension());
        Assert.Equal(3, band.bandwidth());
        Assert.Equal(2 * 3 + 1, band.index(2, 3));
        band.put(2, 4, 8);
        Assert.Equal(8, band.get(2, 4));
        Assert.Throws<TessErrorException>(() => band.get(3, 2));
        Assert.Throws<TessErrorException>(() => band.get(0, 3));
        var other = new BandTriMatrix<int>(2, 2, -1);
        other.put(0, 1, 6);
        band.AttachOnCorner(other);
        Assert.Equal(7, band.dimension());
        Assert.Equal(3, band.bandwidth());
        Assert.Equal(8, band.get(2, 4));
        Assert.Equal(6, band.get(5, 6));
        Assert.Equal(0, other.get(0, 1));
    }
}
