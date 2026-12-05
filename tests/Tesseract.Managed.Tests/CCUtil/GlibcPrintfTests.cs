// Checks GlibcPrintf.FormatG9 against values produced by glibc printf
// with %.9g (the native FloatField of the tessdump oracle). The expected
// strings below were printed by a small C program with the system glibc.
using System;
using Tesseract.CCUtil;

namespace Tesseract.Tests.CCUtil;

public sealed class GlibcPrintfTests
{
    private static float FromBits(int bits)
    {
        return BitConverter.Int32BitsToSingle(bits);
    }

    // Exact halfway cases round to even at the 9th significant digit.
    [Theory]
    [InlineData(511, "0.998046875")]
    [InlineData(513, "1.00195312")]
    [InlineData(515, "1.00585938")]
    [InlineData(517, "1.00976562")]
    [InlineData(519, "1.01367188")]
    [InlineData(521, "1.01757812")]
    [InlineData(523, "1.02148438")]
    [InlineData(525, "1.02539062")]
    [InlineData(527, "1.02929688")]
    [InlineData(529, "1.03320312")]
    public void TiesToEven(int numerator, string expected)
    {
        var value = numerator / 512.0f;
        Assert.Equal(expected, GlibcPrintf.FormatG9(value));
    }

    [Theory]
    [InlineData(0x3F800000, "1")]
    [InlineData(0x00000000, "0")]
    [InlineData(unchecked((int)0x80000000), "-0")]
    [InlineData(0x4E6E6B28, "1e+09")]
    [InlineData(0x4CBEBc20, "100000000")]
    [InlineData(0x4CEB79A3, "123456792")]
    [InlineData(0x38D1B717, "9.99999975e-05")]
    [InlineData(0x3727C5AC, "9.99999975e-06")]
    [InlineData(0x00000001, "1.40129846e-45")]
    [InlineData(0x7F7FFFFF, "3.40282347e+38")]
    [InlineData(0x7FC00000, "nan")]
    [InlineData(unchecked((int)0xFFC00000), "-nan")]
    [InlineData(0x7F800001, "nan")]
    [InlineData(unchecked((int)0xFF800001), "-nan")]
    [InlineData(0x7F800000, "inf")]
    [InlineData(unchecked((int)0xFF800000), "-inf")]
    public void KnownGlibcValues(int bits, string expected)
    {
        Assert.Equal(expected, GlibcPrintf.FormatG9(FromBits(bits)));
    }

    [Fact]
    public void PlainValues()
    {
        Assert.Equal("100", GlibcPrintf.FormatG9(100.0f));
        Assert.Equal("0.5", GlibcPrintf.FormatG9(0.5f));
        Assert.Equal("2.5", GlibcPrintf.FormatG9(2.5f));
        Assert.Equal("-0", GlibcPrintf.FormatG9(-0.0f));
        // float.NaN has platform-dependent sign bits; the NaN cases with
        // explicit bit patterns are in KnownGlibcValues above.
        Assert.Equal("inf", GlibcPrintf.FormatG9(float.PositiveInfinity));
        Assert.Equal("-inf", GlibcPrintf.FormatG9(float.NegativeInfinity));
        Assert.Equal("1.40129846e-45", GlibcPrintf.FormatG9(float.Epsilon));
        Assert.Equal("3.40282347e+38", GlibcPrintf.FormatG9(float.MaxValue));
    }
}
