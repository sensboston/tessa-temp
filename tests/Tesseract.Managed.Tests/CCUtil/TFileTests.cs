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
}
