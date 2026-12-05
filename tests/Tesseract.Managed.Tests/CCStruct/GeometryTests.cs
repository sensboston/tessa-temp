using Tesseract.CCStruct;

namespace Tesseract.Tests.CCStruct;

public sealed class GeometryTests
{
    // mod128.h: modular construction, addition and signed subtraction.
    [Fact]
    public void DirectionArithmetic()
    {
        for (int i = short.MinValue; i <= short.MaxValue; ++i)
        {
            DIR128 value = new((short)i);
            Assert.Equal((i % 128 + 128) % 128, value.get_dir());
        }
        Assert.Equal(64, new DIR128(64) - new DIR128(0));
        Assert.Equal(-64, new DIR128(0) - new DIR128(64));
        Assert.Equal(-1, new DIR128(0) - new DIR128(1));
        Assert.Equal(0, (new DIR128(127) + new DIR128(1)).get_dir());
    }

    // points.h: ICOORDELT copies the coordinate but not the embedded list link.
    [Fact]
    public void CoordinateElementCopy()
    {
        ICOORDELT first = new(7, -4);
        ICOORDELT copy = ICOORDELT.deep_copy(first);
        copy.set_x(3);
        Assert.Equal(7, first.x());
        Assert.Equal(-4, copy.y());
        Assert.Equal(3, copy.x());
        Assert.Null(copy.next);
    }

    // quadratc.h: QUAD_COEFFS::move and y.
    [Fact]
    public void QuadraticTranslation()
    {
        QUAD_COEFFS value = new(0.5, 2.0f, 3.0f);
        Assert.Equal(13.5f, value.y(3.0f));
        value.move(new ICOORD(2, 4));
        Assert.Equal(0.0f, value.b);
        Assert.Equal(5.0f, value.c);
        Assert.Equal(9.5f, value.y(3.0f));
    }
}
