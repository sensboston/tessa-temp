// Port of Tesseract 5.5.5 unittest/stridemap_test.cc.
// The Array2D fixtures are represented by row-major offsets. No TensorFlow dependency.
using System;
using System.Collections.Generic;
using Tesseract.Lstm;
using static Tesseract.Lstm.FlexDimensions;

namespace Tesseract.Tests.Lstm;

public sealed class StrideMapTests
{
    private static readonly (int height, int width)[] Sizes = { (3, 4), (4, 5), (4, 4), (3, 5) };
    private static readonly int[] Starts = { 0, 12, 32, 48 };

    // stridemap_test.cc: SetupArray.
    private static int Value(StrideMap.Index index)
    {
        int b = index.index(FD_BATCH);
        return Starts[b] + index.index(FD_HEIGHT) * Sizes[b].width + index.index(FD_WIDTH);
    }

    // stridemap_test.cc: Indexing, including the upstream TensorFlow-only assertions.
    [Fact]
    public void Indexing()
    {
        var map = new StrideMap();
        map.SetStride(Sizes);
        var index = new StrideMap.Index(map);
        int pos = 0;
        do
        {
            Assert.True(index.t >= pos);
            Assert.Equal(pos++, Value(index));
            int b = index.index(FD_BATCH);
            Assert.Equal(b == Sizes.Length - 1, index.IsLast(FD_BATCH));
            Assert.Equal(index.index(FD_HEIGHT) == Sizes[b].height - 1, index.IsLast(FD_HEIGHT));
            Assert.Equal(index.index(FD_WIDTH) == Sizes[b].width - 1, index.IsLast(FD_WIDTH));
            Assert.True(index.IsValid());
        } while (index.Increment());
        Assert.Equal(63, pos);
        index.InitToLast();
        do
        {
            --pos;
            Assert.True(index.t >= pos);
            Assert.Equal(pos, Value(index));
            var copy = index;
            if (index.IsLast(FD_BATCH))
            {
                Assert.False(copy.AddOffset(1, FD_BATCH));
            }
            copy = index;
            Assert.Equal(index.IsLast(FD_HEIGHT), !copy.AddOffset(1, FD_HEIGHT));
            copy = index;
            Assert.Equal(index.IsLast(FD_WIDTH), !copy.AddOffset(1, FD_WIDTH));
            copy = index;
            if (index.index(FD_BATCH) == 0)
            {
                Assert.False(copy.AddOffset(-1, FD_BATCH));
            }
            copy = index;
            Assert.Equal(index.index(FD_HEIGHT) == 0, !copy.AddOffset(-1, FD_HEIGHT));
            copy = index;
            Assert.Equal(index.index(FD_WIDTH) == 0, !copy.AddOffset(-1, FD_WIDTH));
            copy = index;
            Assert.False(copy.AddOffset(10, FD_WIDTH));
            copy = index;
            Assert.False(copy.AddOffset(-10, FD_HEIGHT));
            Assert.True(index.IsValid());
        } while (index.Decrement());
        Assert.Equal(0, pos);
    }

    // stridemap_test.cc: Scaling.
    [Fact]
    public void Scaling()
    {
        var map = new StrideMap();
        map.SetStride(Sizes);
        {
            var test_map = new StrideMap(map);
            test_map.ScaleXY(2, 1);
            var actual = new List<int>();
            var index = new StrideMap.Index(test_map);
            do
            {
                actual.Add(Value(index));
            } while (index.Increment());
            Assert.Equal(new[] { 0, 1, 4, 5, 8, 9, 12, 13, 17, 18, 22, 23, 27, 28, 32, 33, 36, 37, 40, 41, 44, 45, 48, 49, 53, 54, 58, 59 }, actual);
        }
        {
            var test_map = new StrideMap(map);
            test_map.ScaleXY(1, 2);
            var actual = new List<int>();
            var index = new StrideMap.Index(test_map);
            do
            {
                actual.Add(Value(index));
            } while (index.Increment());
            Assert.Equal(new[] { 0, 1, 2, 3, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 32, 33, 34, 35, 36, 37, 38, 39, 48, 49, 50, 51, 52 }, actual);
        }
        {
            var test_map = new StrideMap(map);
            test_map.ScaleXY(2, 2);
            var actual = new List<int>();
            var index = new StrideMap.Index(test_map);
            do
            {
                actual.Add(Value(index));
            } while (index.Increment());
            Assert.Equal(new[] { 0, 1, 12, 13, 17, 18, 32, 33, 36, 37, 48, 49 }, actual);
        }
        {
            var test_map = new StrideMap(map);
            test_map.ReduceWidthTo1();
            var actual = new List<int>();
            var index = new StrideMap.Index(test_map);
            do
            {
                actual.Add(Value(index));
            } while (index.Increment());
            Assert.Equal(new[] { 0, 4, 8, 12, 17, 22, 27, 32, 36, 40, 44, 48, 53, 58 }, actual);
        }
    }
}
