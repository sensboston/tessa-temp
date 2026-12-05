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
        ICOORD c = new(1, 1);
        c += a;
        Assert.Equal(new ICOORD(4, 5), c);
        c -= b;
        Assert.Equal(new ICOORD(3, 3), c);
        c *= 2;
        Assert.Equal(new ICOORD(6, 6), c);
        c /= 2;
        Assert.Equal(new ICOORD(3, 3), c);
    }

    // points.h: coordinate operations narrow to TDimension.
    [Fact]
    public void ICoordNarrowing()
    {
        Assert.Equal(new ICOORD(short.MinValue, short.MaxValue), new ICOORD(short.MaxValue, short.MinValue) + new ICOORD(1, -1));
        Assert.Equal(new ICOORD(short.MinValue, 0), -new ICOORD(short.MinValue, 0));
    }
    // points_test.cc: FCoordsArithmetic and FCoordsArithmeticIsConstant.
    [Fact]
    public void FCoordArithmetic()
    {
        FCOORD a = new(3.0f, 4.0f);
        FCOORD b = new(1.0f, 2.0f);
        Assert.Equal(new FCOORD(4.0f, 6.0f), a + b);
        Assert.Equal(new FCOORD(2.0f, 2.0f), a - b);
        Assert.Equal(new FCOORD(-4.0f, 3.0f), !a);
        Assert.Equal(new FCOORD(-3.0f, -4.0f), -a);
        Assert.Equal(new FCOORD(6.0f, 8.0f), a * 2.0f);
        Assert.Equal(new FCOORD(6.0f, 8.0f), 2.0f * a);
        Assert.Equal(11.0f, a % b);
        Assert.Equal(2.0f, a * b);
        Assert.Equal(new FCOORD(3.0f, 4.0f), new FCOORD(new ICOORD(3, 4)));
        FCOORD c = new(1.0f, 1.0f);
        c += a;
        Assert.Equal(new FCOORD(4.0f, 5.0f), c);
        c -= b;
        Assert.Equal(new FCOORD(3.0f, 3.0f), c);
        c *= 2.0f;
        Assert.Equal(new FCOORD(6.0f, 6.0f), c);
        c /= 2.0f;
        Assert.Equal(new FCOORD(3.0f, 3.0f), c);
    }
}
