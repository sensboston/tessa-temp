using Tesseract.CCStruct;

namespace Tesseract.Tests.CCStruct;

public sealed class PointsTests
{
    // points_test.cc: PointsTest.ICooordArithmeticIsConstant.
    [Fact]
    public void ICoordArithmetic()
    {
        var a = new ICOORD(3, 4);
        var b = new ICOORD(1, 2);
        Assert.Equal(a, b + new ICOORD(2, 2));
        Assert.Equal(new ICOORD(-1, 0), b - new ICOORD(2, 2));
        Assert.Equal(new ICOORD(-4, 3), !a);
        Assert.Equal(new ICOORD(-3, -4), -a);
        Assert.Equal(new ICOORD(6, 8), a * (short)2);
        Assert.Equal(new ICOORD(6, 8), (short)2 * a);
        Assert.Equal(a, new ICOORD(6, 8) / (short)2);
        Assert.Equal(11, a % b);
        Assert.Equal(2, a * b);
        Assert.Equal(new ICOORD(0, 0), default(ICOORD));
    }

    // points.h: coordinate operations narrow to TDimension.
    [Fact]
    public void ICoordNarrowing()
    {
        Assert.Equal(new ICOORD(short.MinValue, short.MaxValue), new ICOORD(short.MaxValue, short.MinValue) + new ICOORD(1, -1));
        Assert.Equal(new ICOORD(short.MinValue, 0), -new ICOORD(short.MinValue, 0));
    }
}
