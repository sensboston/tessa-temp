using Tesseract.CCStruct;

namespace Tesseract.Tests.CCStruct;

// Port of unittest/rect_test.cc.
public sealed class RectTests
{
    // rect_test.cc: OverlapInside, OverlapBoolCorners, OverlapFractionCorners,
    // OverlapBoolSides, OverlapFractionSides, OverlapBoolSpan, OverlapFractionSpan,
    // and OverlapOutsideTests.
    [Theory]
    [InlineData(10, 10, 20, 20, 11, 11, 12, 12, true, 0.01, 1.0)]
    [InlineData(10, 10, 30, 30, 5, 5, 15, 15, true, 0.0625, 0.25)]
    [InlineData(10, 10, 30, 30, 5, 25, 15, 35, true, 0.0625, 0.25)]
    [InlineData(10, 10, 30, 30, 5, 15, 15, 25, true, 0.125, 0.5)]
    [InlineData(10, 10, 30, 30, 15, 5, 25, 15, true, 0.125, 0.5)]
    [InlineData(10, 10, 30, 30, 15, 5, 25, 35, true, 0.5, 2.0 / 3.0)]
    [InlineData(10, 10, 30, 30, 5, 15, 35, 25, true, 0.5, 2.0 / 3.0)]
    [InlineData(10, 10, 30, 30, 0, 15, 5, 25, false, 0.0, 0.0)]
    public void Overlap(short l1, short b1, short r1, short t1, short l2, short b2, short r2, short t2, bool overlaps, double ab, double ba)
    {
        TBOX a = new(l1, b1, r1, t1);
        TBOX b = new(l2, b2, r2, t2);
        Assert.Equal(overlaps, a.overlap(b));
        Assert.Equal(overlaps, b.overlap(a));
        Assert.Equal(ab, a.overlap_fraction(b));
        Assert.Equal(ba, b.overlap_fraction(a));
    }

    // rect_test.cc: OverlapXFraction, OverlapYFraction and zero-size cases.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AxisFractions(bool vertical)
    {
        TBOX a = new(10, 10, 20, 20);
        TBOX b = vertical ? new TBOX(100, 12, 200, 26) : new TBOX(12, 100, 26, 200);
        TBOX big = new(0, 0, 100, 100);
        TBOX small = new(0, 0, 1, 1);
        TBOX zero = new(10, 10, 10, 10);
        double Fraction(TBOX x, TBOX y) => vertical ? x.y_overlap_fraction(y) : x.x_overlap_fraction(y);
        Assert.Equal(8.0 / 10.0, Fraction(a, b));
        Assert.Equal(8.0 / 14.0, Fraction(b, a));
        Assert.Equal(1.0, Fraction(a, big));
        Assert.Equal(10.0 / 100.0, Fraction(big, a));
        Assert.Equal(0.0, Fraction(a, small));
        Assert.Equal(0.0, Fraction(small, a));
        Assert.Equal(1.0, Fraction(zero, big));
        Assert.Equal(0.0, Fraction(big, zero));
        Assert.Equal(0.0, Fraction(zero, small));
        Assert.Equal(0.0, Fraction(small, zero));
    }
    // rect.h: TBOX::major_overlap with a zero box and a wrapped TDimension height.
    // geometry/harness.cpp: scenario 31, before any floating point operations.
    [Fact]
    public void MajorOverlapWithWrappedHeight()
    {
        TBOX point = new(-19784, -7621, -19784, -7621);
        TBOX wideHeight = new(new ICOORD(-14850, 12444), new ICOORD(-29382, -26174));
        Assert.True(point.null_box());
        Assert.False(wideHeight.null_box());
        Assert.Equal(14532, wideHeight.width());
        Assert.Equal(-26918, wideHeight.height());
        Assert.Equal(0, point.x_gap(wideHeight));
        Assert.Equal(0, point.y_gap(wideHeight));
        Assert.True(point.major_overlap(wideHeight));
        Assert.True(wideHeight.major_overlap(point));
    }
}
