using System;
using System.Buffers.Binary;
using System.Text;
using Tesseract.CCUtil;

namespace Tesseract.Tests.CCUtil;

public sealed class TFileTests
{
    /// <summary>Read and Rewind from unittest/tfile_test.cc.</summary>
    [Fact]
    public void ReadsPrimitiveArrayFromMemoryAndRewinds()
    {
        var bytes = new byte[12];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0, 4), -7);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4, 4), 42);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8, 4), 99);
        var file = new TFile();

        Assert.True(file.Open((ReadOnlyMemory<byte>)bytes));
        Assert.True(file.DeSerialize(out int first));
        Assert.Equal(-7, first);
        var values = new int[2];
        Assert.True(file.DeSerialize(values.AsSpan()));
        Assert.Equal(new[] { 42, 99 }, values);
        Assert.Equal(0, file.RemainingBytes);
        Assert.False(file.DeSerialize(out int ignored));
        file.Rewind();
        Assert.True(file.DeSerialize(out int rewound));
        Assert.Equal(-7, rewound);
    }

    /// <summary>BigEndian from unittest/tfile_test.cc.</summary>
    [Fact]
    public void ReadsBigEndianPrimitiveAndArrayWhenSwapIsSet()
    {
        var bytes = new byte[12];
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(0, 4), 0x01020304);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(4, 4), -11);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8, 4), 27);
        var file = new TFile();

        Assert.True(file.Open(bytes));
        file.SetSwap(true);
        Assert.True(file.DeSerialize(out int scalar));
        Assert.Equal(0x01020304, scalar);
        var values = new int[2];
        Assert.True(file.DeSerialize(values.AsSpan()));
        Assert.Equal(new[] { -11, 27 }, values);
    }

    /// <summary>FReadEndian and DeSerialize endian paths from unittest/tfile_test.cc.</summary>
    [Fact]
    public void SwapsPrimitiveScalarsAndArraysOfEverySupportedWidth()
    {
        var sbyteScalar = new byte[] { 0xfe };
        var sbyteArray = new byte[] { 0x80, 0x7f, 0xff };
        AssertPrimitiveSwap(sbyteScalar, unchecked((sbyte)sbyteScalar[0]), sbyteArray,
            new[] { unchecked((sbyte)0x80), (sbyte)0x7f, (sbyte)-1 });

        var byteScalar = new byte[] { 0xfe };
        var byteArray = new byte[] { 0x80, 0x7f, 0xff };
        AssertPrimitiveSwap(byteScalar, byteScalar[0], byteArray, new byte[] { 0x80, 0x7f, 0xff });

        var int16Scalar = new byte[] { 0x80, 0x01 };
        var int16Array = new byte[] { 0xff, 0xfe, 0x12, 0x34 };
        AssertPrimitiveSwap(int16Scalar, BinaryPrimitives.ReadInt16BigEndian(int16Scalar), int16Array,
            new[] { BinaryPrimitives.ReadInt16BigEndian(int16Array), BinaryPrimitives.ReadInt16BigEndian(int16Array.AsSpan(2)) });

        var uint16Scalar = new byte[] { 0x12, 0x34 };
        var uint16Array = new byte[] { 0xab, 0xcd, 0x00, 0x01 };
        AssertPrimitiveSwap(uint16Scalar, BinaryPrimitives.ReadUInt16BigEndian(uint16Scalar), uint16Array,
            new[] { BinaryPrimitives.ReadUInt16BigEndian(uint16Array), BinaryPrimitives.ReadUInt16BigEndian(uint16Array.AsSpan(2)) });

        var int32Scalar = new byte[] { 0xff, 0xff, 0xff, 0x85 };
        var int32Array = new byte[] { 0x01, 0x02, 0x03, 0x04, 0xff, 0xff, 0xff, 0xf9 };
        AssertPrimitiveSwap(int32Scalar, BinaryPrimitives.ReadInt32BigEndian(int32Scalar), int32Array,
            new[] { BinaryPrimitives.ReadInt32BigEndian(int32Array), BinaryPrimitives.ReadInt32BigEndian(int32Array.AsSpan(4)) });

        var uint32Scalar = new byte[] { 0x89, 0xab, 0xcd, 0xef };
        var uint32Array = new byte[] { 0x12, 0x34, 0x56, 0x78, 0xfe, 0xdc, 0xba, 0x98 };
        AssertPrimitiveSwap(uint32Scalar, BinaryPrimitives.ReadUInt32BigEndian(uint32Scalar), uint32Array,
            new[] { BinaryPrimitives.ReadUInt32BigEndian(uint32Array), BinaryPrimitives.ReadUInt32BigEndian(uint32Array.AsSpan(4)) });

        var int64Scalar = new byte[] { 0x80, 0, 0, 0, 0, 0, 0, 1 };
        var int64Array = new byte[] { 0x01, 0x23, 0x45, 0x67, 0x89, 0xab, 0xcd, 0xef,
            0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xf0 };
        AssertPrimitiveSwap(int64Scalar, BinaryPrimitives.ReadInt64BigEndian(int64Scalar), int64Array,
            new[] { BinaryPrimitives.ReadInt64BigEndian(int64Array), BinaryPrimitives.ReadInt64BigEndian(int64Array.AsSpan(8)) });

        var floatScalar = new byte[] { 0x41, 0x48, 0, 0 };
        var floatArray = new byte[] { 0xc0, 0x20, 0, 0, 0x3f, 0x80, 0, 0 };
        AssertPrimitiveSwap(floatScalar, BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32BigEndian(floatScalar)),
            floatArray, new[]
            {
                BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32BigEndian(floatArray)),
                BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32BigEndian(floatArray.AsSpan(4)))
            });

        var doubleScalar = new byte[] { 0x40, 0x09, 0x21, 0xfb, 0x54, 0x44, 0x2d, 0x18 };
        var doubleArray = new byte[] { 0xbf, 0xf0, 0, 0, 0, 0, 0, 0, 0x40, 0x05, 0xbf, 0x0a, 0x8b, 0x14, 0x57, 0x69 };
        AssertPrimitiveSwap(doubleScalar, BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64BigEndian(doubleScalar)),
            doubleArray, new[]
            {
                BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64BigEndian(doubleArray)),
                BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64BigEndian(doubleArray.AsSpan(8)))
            });
    }

    /// <summary>FReadEndian from ccutil/serialis.cpp.</summary>
    [Fact]
    public void ReadEndianReversesEachMultiByteItemButNotSingleBytes()
    {
        var data = new byte[] { 0x7f, 0x12, 0x34, 0x01, 0x02, 0x03, 0x04, 0x10, 0x20, 0x30, 0x40, 0x50, 0x60, 0x70, 0x80 };
        var file = new TFile();
        Assert.True(file.Open(data));
        file.SetSwap(true);

        var oneByte = new byte[1];
        Assert.Equal(1, file.ReadEndian(oneByte, 1, 1));
        Assert.Equal((byte)0x7f, oneByte[0]);
        var twoBytes = new byte[2];
        Assert.Equal(1, file.ReadEndian(twoBytes, 2, 1));
        Assert.Equal(new byte[] { 0x34, 0x12 }, twoBytes);
        var fourBytes = new byte[4];
        Assert.Equal(1, file.ReadEndian(fourBytes, 4, 1));
        Assert.Equal(new byte[] { 0x04, 0x03, 0x02, 0x01 }, fourBytes);
        var eightBytes = new byte[8];
        Assert.Equal(1, file.ReadEndian(eightBytes, 8, 1));
        Assert.Equal(new byte[] { 0x80, 0x70, 0x60, 0x50, 0x40, 0x30, 0x20, 0x10 }, eightBytes);
    }

    /// <summary>Big-endian string/vector lengths from ccutil/serialis.cpp.</summary>
    [Fact]
    public void SwapsStringAndPrimitiveVectorLengths()
    {
        var data = new byte[]
        {
            0, 0, 0, 3, (byte)'o', (byte)'c', (byte)'r',
            0, 0, 0, 2, 0xff, 0xfe, 0x12, 0x34
        };
        var file = new TFile();
        Assert.True(file.Open(data));
        file.SetSwap(true);

        Assert.True(file.DeSerialize(out string text));
        Assert.Equal("ocr", text);
        Assert.True(file.DeSerialize(out short[] values));
        Assert.Equal(new short[] { -2, 0x1234 }, values);
    }

    /// <summary>DeSerializeSize endian auto-detection from ccutil/serialis.cpp.</summary>
    [Fact]
    public void DeSerializeSizeAutoDetectsBigEndianBeforeFollowingValues()
    {
        var data = new byte[9];
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(0, 4), 3);
        BinaryPrimitives.WriteInt16BigEndian(data.AsSpan(4, 2), 0x1234);
        var file = new TFile();
        Assert.True(file.Open(data));

        Assert.True(file.DeSerializeSize(out int size));
        Assert.Equal(3, size);
        Assert.True(file.DeSerialize(out short followingValue));
        Assert.Equal(0x1234, followingValue);
    }

    /// <summary>DeSerialize(std::vector&lt;T&gt;) from ccutil/serialis.h.</summary>
    [Fact]
    public void ReadsCountPrefixedPrimitiveVector()
    {
        var bytes = new byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0, 4), 2);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4, 4), -19);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8, 4), 37);
        var file = new TFile();

        Assert.True(file.Open(bytes));
        Assert.True(file.DeSerialize(out int[] values));
        Assert.Equal(new[] { -19, 37 }, values);
    }

    /// <summary>String and vector reads from unittest/tfile_test.cc.</summary>
    [Fact]
    public void ReadsUtf8StringAndByteVector()
    {
        byte[] text = Encoding.UTF8.GetBytes("hello");
        var bytes = new byte[4 + text.Length + 4 + 3];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0, 4), (uint)text.Length);
        text.CopyTo(bytes.AsSpan(4));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(9, 4), 3);
        bytes[13] = 4;
        bytes[14] = 5;
        bytes[15] = 6;
        var file = new TFile();

        Assert.True(file.Open(bytes));
        Assert.True(file.DeSerialize(out string actualText));
        Assert.Equal("hello", actualText);
        Assert.True(file.DeSerialize(out byte[] actualBytes));
        Assert.Equal(new byte[] { 4, 5, 6 }, actualBytes);
    }

    /// <summary>FGets interleaving from unittest/tfile_test.cc.</summary>
    [Fact]
    public void ReadsStringVectorAndFgetsInterleavedWithBinary()
    {
        var bytes = new byte[]
        {
            2, 0, 0, 0, 2, 0, 0, 0, (byte)'a', (byte)'b', 1, 0, 0, 0, (byte)'c',
            (byte)'x', (byte)'y', (byte)'\n', 7, 0, 0, 0
        };
        var file = new TFile();

        Assert.True(file.Open(bytes));
        Assert.True(file.DeSerialize(out string[] values));
        Assert.Equal(new[] { "ab", "c" }, values);
        Assert.Equal("xy\n", file.FGets(32));
        Assert.True(file.DeSerialize(out int trailing));
        Assert.Equal(7, trailing);
        Assert.Null(file.FGets(32));
    }

    /// <summary>Truncated reads and safe vector lengths from unittest/tfile_test.cc.</summary>
    [Fact]
    public void RejectsTruncatedAndUnbackedLengthsWithoutAllocating()
    {
        var hugeLength = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(hugeLength.AsSpan(0, 4), 50_000_000);
        var file = new TFile();
        Assert.True(file.Open(hugeLength));
        Assert.False(file.DeSerialize(out byte[] vector));
        Assert.Empty(vector);

        var shortScalar = new TFile();
        Assert.True(shortScalar.Open(new byte[] { 1, 2, 3 }));
        Assert.False(shortScalar.DeSerialize(out long value));
        Assert.Equal(0, value);

        var empty = new TFile();
        var emptyPath = System.IO.Path.GetTempFileName();
        try
        {
            Assert.False(empty.Open(emptyPath));
        }
        finally
        {
            System.IO.File.Delete(emptyPath);
        }

        var skip = new TFile();
        Assert.True(skip.Open(hugeLength));
        Assert.False(skip.DeSerializeSkip(sizeof(long)));
    }

    /// <summary>DeSerializeSize and DeSerializeSkip from ccutil/serialis.cpp.</summary>
    [Fact]
    public void DeSerializeSizeDetectsOppositeEndianAndSkipUsesCountPrefix()
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(0, 4), 2);
        var file = new TFile();

        Assert.True(file.Open(bytes));
        Assert.True(file.DeSerializeSize(out int size));
        Assert.Equal(2, size);
        Assert.True(file.DeSerializeSkip());
        Assert.Equal(0, file.RemainingBytes);

        var skipBytes = new byte[] { 1, 0, 0, 0, 0x7f };
        var skipFile = new TFile();
        Assert.True(skipFile.Open(skipBytes));
        Assert.True(skipFile.DeSerializeSkip());
        Assert.Equal(0, skipFile.RemainingBytes);
    }

    /// <summary>Byte swap assertions for DeSerialize from ccutil/serialis.h.</summary>
    private static void AssertPrimitiveSwap<T>(byte[] scalarBytes, T expectedScalar, byte[] arrayBytes, T[] expectedArray)
        where T : unmanaged
    {
        var scalarFile = new TFile();
        Assert.True(scalarFile.Open(scalarBytes));
        scalarFile.SetSwap(true);
        Assert.True(scalarFile.DeSerialize(out T actualScalar));
        Assert.Equal(expectedScalar, actualScalar);

        var arrayFile = new TFile();
        Assert.True(arrayFile.Open(arrayBytes));
        arrayFile.SetSwap(true);
        var actualArray = new T[expectedArray.Length];
        Assert.True(arrayFile.DeSerialize(actualArray.AsSpan()));
        Assert.Equal(expectedArray, actualArray);
    }
}
