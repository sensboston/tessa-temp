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

    [Fact]
    public void DoubleFormatGMatchesGlibcPrintf()
    {
        Assert.Equal("0", GlibcPrintf.FormatG(0.0, 8));
        Assert.Equal("-0", GlibcPrintf.FormatG(-0.0, 8));
        Assert.Equal("0.015625", GlibcPrintf.FormatG(1.0 / 64.0, 8));
        Assert.Equal("0.0001", GlibcPrintf.FormatG(1e-4, 8));
        Assert.Equal("9.999999e-05", GlibcPrintf.FormatG(9.999999e-5, 8));
        Assert.Equal("999999.5", GlibcPrintf.FormatG(999999.5, 8));
        Assert.Equal("1.7976931e+308", GlibcPrintf.FormatG(double.MaxValue, 8));
        Assert.Equal("4.9406565e-324", GlibcPrintf.FormatG(double.Epsilon, 8));
        Assert.Equal("inf", GlibcPrintf.FormatG(double.PositiveInfinity, 8));
        Assert.Equal("-inf", GlibcPrintf.FormatG(double.NegativeInfinity, 8));
        Assert.Equal("nan", GlibcPrintf.FormatG(BitConverter.Int64BitsToDouble(0x7FF8000000000000L), 8));
        Assert.Equal("-nan", GlibcPrintf.FormatG(BitConverter.Int64BitsToDouble(unchecked((long)0xFFF8000000000000UL)), 8));
    }

    [Fact]
    public void FixedFormatFMatchesGlibcPrintf()
    {
        Assert.Equal("0.00", GlibcPrintf.FormatF(0.0f, 2));
        Assert.Equal("-0.00", GlibcPrintf.FormatF(-0.0f, 2));
        Assert.Equal("0.12", GlibcPrintf.FormatF(0.125f, 2));
        Assert.Equal("0.38", GlibcPrintf.FormatF(0.375f, 2));
        Assert.Equal("1.12", GlibcPrintf.FormatF(1.125f, 2));
        Assert.Equal("1.38", GlibcPrintf.FormatF(1.375f, 2));
        Assert.Equal("2.67", GlibcPrintf.FormatF(2.675f, 2));
        Assert.Equal("1.00", GlibcPrintf.FormatF(0.995f, 2));
        Assert.Equal("1.00", GlibcPrintf.FormatF(1.005f, 2));
        Assert.Equal("1.01", GlibcPrintf.FormatF(1.015f, 2));
        Assert.Equal("inf", GlibcPrintf.FormatF(float.PositiveInfinity, 2));
        Assert.Equal("-inf", GlibcPrintf.FormatF(float.NegativeInfinity, 2));
        Assert.Equal("nan", GlibcPrintf.FormatF(BitConverter.Int32BitsToSingle(0x7FC00000), 2));
        Assert.Equal("-nan", GlibcPrintf.FormatF(BitConverter.Int32BitsToSingle(unchecked((int)0xFFC00000)), 2));
    }
}
