using Tesseract.CCStruct;
using Tesseract.Textord;
using Xunit;

namespace Tesseract.Tests.Textord;

// Translation of Tesseract 5.5.5 unittest/tabvector_test.cc.
public sealed class TabVectorUpstreamTests
{
    private static TabVector MakeSimpleTabVector(int x1, int y1, int x2, int y2)
    {
        TabVector vector = new TabVector();
        vector.set_startpt(new ICOORD((short)x1, (short)y1));
        vector.set_endpt(new ICOORD((short)x2, (short)y2));
        return vector;
    }

    [Fact]
    public void SetStartEndPointsMatch()
    {
        TabVector vector = new TabVector();
        ICOORD start = new ICOORD(51, 65);
        ICOORD end = new ICOORD(7568, 234);
        vector.set_startpt(start);
        Assert.Equal(start.x(), vector.startpt().x());
        Assert.Equal(start.y(), vector.startpt().y());
        vector.set_endpt(end);
        Assert.Equal(end.x(), vector.endpt().x());
        Assert.Equal(end.y(), vector.endpt().y());
    }

    [Fact]
    public void XAtY45DegreeSlopeInRangeExact()
    {
        TabVector vector = MakeSimpleTabVector(0, 0, 100, 100);
        for (int y = 0; y <= 100; ++y)
        {
            Assert.Equal(y, vector.XAtY(y));
        }
    }

    [Fact]
    public void XAtYVerticalInRangeExact()
    {
        const int x = 120;
        TabVector vector = MakeSimpleTabVector(x, 0, x, 100);
        for (int y = 0; y <= 100; ++y)
        {
            Assert.Equal(x, vector.XAtY(y));
        }
    }

    [Fact]
    public void XAtYHorizontal()
    {
        const int y = 76;
        TabVector vector = MakeSimpleTabVector(0, y, 100, y);
        Assert.Equal(0, vector.XAtY(y));
        Assert.Equal(0, vector.XAtY(10));
    }

    [Fact]
    public void XAtYRoundingSimple()
    {
        TabVector vector = MakeSimpleTabVector(0, 0, 2, 10000);
        Assert.Equal(0, vector.XAtY(1));
        Assert.Equal(0, vector.XAtY(4999));
        Assert.Equal(1, vector.XAtY(5001));
        Assert.Equal(1, vector.XAtY(9999));
    }

    [Fact]
    public void XAtYLargeNumbers()
    {
        TabVector vector = MakeSimpleTabVector(7804, 504, 7968, 11768);
        Assert.Equal(7886, vector.XAtY(6136));
    }

    [Fact]
    public void XAtYHorizontalInRangeExact()
    {
        const int y = 120;
        TabVector vector = MakeSimpleTabVector(50, y, 150, y);
        Assert.Equal(50, vector.XAtY(y));
    }

    [Fact]
    public void VOverlapInRangeSimple()
    {
        TabVector vector = MakeSimpleTabVector(0, 0, 100, 100);
        Assert.Equal(80, vector.VOverlap(90, 10));
        Assert.Equal(100, vector.VOverlap(100, 0));
    }

    [Fact]
    public void VOverlapOutOfRange()
    {
        TabVector vector = MakeSimpleTabVector(0, 10, 100, 90);
        Assert.Equal(80, vector.VOverlap(100, 0));
    }

    [Fact]
    public void XYFlip()
    {
        TabVector vector = MakeSimpleTabVector(1, 2, 3, 4);
        vector.XYFlip();
        Assert.Equal(2, vector.startpt().x());
        Assert.Equal(1, vector.startpt().y());
        Assert.Equal(4, vector.endpt().x());
        Assert.Equal(3, vector.endpt().y());
    }
}
