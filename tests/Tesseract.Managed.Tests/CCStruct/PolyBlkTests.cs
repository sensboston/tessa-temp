// Unit tests of POLY_BLOCK, PB_LINE_IT, PDBLK, BLOCK_RECT_IT and BLOCK_LINE_IT with hand-computed
// expectations. The bit-exact comparison against the native code is PolyBlkDifferentialTests.

using Tesseract.CCStruct;
using Tesseract.CCUtil;
using ICOORDELT_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>;
using ICOORDELT_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>.Iterator;

namespace Tesseract.Tests.CCStruct;

public sealed class PolyBlkTests
{
    private static ICOORD P(int x, int y) => new ICOORD((short)x, (short)y);

    private static POLY_BLOCK Triangle()
    {
        ICOORDELT_LIST list = new ICOORDELT_LIST();
        ICOORDELT_IT it = new ICOORDELT_IT(list);
        it.AddToEnd(new ICOORDELT(0, 0));
        it.AddToEnd(new ICOORDELT(10, 0));
        it.AddToEnd(new ICOORDELT(0, 10));
        return new POLY_BLOCK(list, PolyBlockType.PT_FLOWING_TEXT);
    }

    [Fact]
    public void BoxConstructorMakesFourVerticesAndBoundingBox()
    {
        POLY_BLOCK b = new POLY_BLOCK(new TBOX(2, 3, 12, 8), PolyBlockType.PT_TABLE);
        Assert.Equal(4, b.points().Length());
        Assert.Equal(new TBOX(2, 3, 12, 8), b.bounding_box());
        Assert.Equal(PolyBlockType.PT_TABLE, b.isA());
        Assert.True(b.IsText());
    }

    [Fact]
    public void ListConstructorTakesTheElements()
    {
        ICOORDELT_LIST list = new ICOORDELT_LIST();
        ICOORDELT_IT it = new ICOORDELT_IT(list);
        it.AddToEnd(new ICOORDELT(1, 1));
        it.AddToEnd(new ICOORDELT(5, 1));
        it.AddToEnd(new ICOORDELT(3, 9));
        POLY_BLOCK b = new POLY_BLOCK(list, PolyBlockType.PT_HORZ_LINE);
        Assert.True(list.Empty());
        Assert.Equal(3, b.points().Length());
        Assert.Equal(new TBOX(1, 1, 5, 9), b.bounding_box());
        Assert.False(b.IsText());
        Assert.True(PolyBlockTypes.PTIsLineType(b.isA()));
    }

    [Fact]
    public void WindingNumber()
    {
        // Vertices (l,t) (l,b) (r,b) (r,t) run anticlockwise.
        POLY_BLOCK box = new POLY_BLOCK(new TBOX(0, 0, 10, 10), PolyBlockType.PT_FLOWING_TEXT);
        Assert.Equal(1, box.winding_number(P(5, 5)));
        Assert.Equal(0, box.winding_number(P(11, 5)));
        Assert.Equal(0, box.winding_number(P(5, 11)));
        Assert.Equal(short.MaxValue, box.winding_number(P(0, 0)));
        Assert.Equal(short.MaxValue, box.winding_number(P(10, 4)));
        POLY_BLOCK triangle = Triangle();
        Assert.Equal(1, triangle.winding_number(P(2, 2)));
        triangle.reflect_in_y_axis();
        Assert.Equal(-1, triangle.winding_number(P(-2, 2)));
    }

    [Fact]
    public void ContainsAndOverlap()
    {
        POLY_BLOCK big = new POLY_BLOCK(new TBOX(0, 0, 100, 100), PolyBlockType.PT_FLOWING_TEXT);
        POLY_BLOCK small = new POLY_BLOCK(new TBOX(10, 10, 20, 20), PolyBlockType.PT_FLOWING_TEXT);
        POLY_BLOCK cross = new POLY_BLOCK(new TBOX(90, 40, 150, 60), PolyBlockType.PT_FLOWING_TEXT);
        POLY_BLOCK far = new POLY_BLOCK(new TBOX(200, 200, 210, 210), PolyBlockType.PT_FLOWING_TEXT);
        Assert.True(big.contains(small));
        Assert.False(small.contains(big));
        Assert.True(big.overlap(small));
        Assert.True(small.overlap(big));
        Assert.False(big.contains(cross));
        Assert.True(big.overlap(cross));
        Assert.True(cross.overlap(big));
        Assert.False(big.overlap(far));
        Assert.False(big.contains(far));
    }

    [Fact]
    public void RotateReflectMove()
    {
        POLY_BLOCK b = new POLY_BLOCK(new TBOX(0, 0, 10, 4), PolyBlockType.PT_FLOWING_TEXT);
        b.rotate(new FCOORD(0.0f, 1.0f)); // 90 degrees anticlockwise
        Assert.Equal(new TBOX(-4, 0, 0, 10), b.bounding_box());
        b.reflect_in_y_axis();
        Assert.Equal(new TBOX(0, 0, 4, 10), b.bounding_box());
        b.move(P(5, -3));
        Assert.Equal(new TBOX(5, -3, 9, 7), b.bounding_box());
    }

    [Fact]
    public void ScanlinesOfATriangle()
    {
        PB_LINE_IT it = new PB_LINE_IT(Triangle());
        ICOORDELT_LIST outside = it.get_line(10);
        Assert.True(outside.Empty());
        ICOORDELT_LIST row = it.get_line(5);
        Assert.Equal(1, row.Length());
        Assert.Equal(0, row.First()!.x());
        Assert.Equal(5, row.First()!.y());
        ICOORDELT_LIST below = it.get_line(-1);
        Assert.True(below.Empty());
    }

    [Fact]
    public void RectangularBlock()
    {
        PDBLK b = new PDBLK(0, 0, 10, 20);
        Assert.Equal(new TBOX(0, 0, 10, 20), b.bounding_box());
        Assert.True(b.contains(P(0, 0)));
        Assert.True(b.contains(P(10, 20)));
        Assert.False(b.contains(P(11, 5)));
        Assert.False(b.contains(P(5, -1)));
        b.move(P(3, 4));
        Assert.Equal(new TBOX(3, 4, 13, 24), b.bounding_box());
        Assert.True(b.contains(P(13, 24)));
        Assert.False(b.contains(P(2, 5)));
        b.set_index(7);
        Assert.Equal(7, b.index());
        Assert.Null(b.poly_block());
    }

    [Fact]
    public void SideListsMakeRectanglesAndLines()
    {
        PDBLK b = new PDBLK(0, 0, 20, 30);
        ICOORDELT_LIST left = new ICOORDELT_LIST();
        ICOORDELT_IT l = new ICOORDELT_IT(left);
        l.AddToEnd(new ICOORDELT(0, 0));
        l.AddToEnd(new ICOORDELT(5, 10));
        l.AddToEnd(new ICOORDELT(5, 30));
        ICOORDELT_LIST right = new ICOORDELT_LIST();
        ICOORDELT_IT r = new ICOORDELT_IT(right);
        r.AddToEnd(new ICOORDELT(20, 0));
        r.AddToEnd(new ICOORDELT(15, 20));
        r.AddToEnd(new ICOORDELT(15, 30));
        b.set_sides(left, right);
        Assert.True(left.Empty());
        Assert.True(right.Empty());

        // Rectangles: [0,10) x 0..20 wide, then x 5..20 up to y 20, then x 5..15 up to y 30.
        BLOCK_RECT_IT it = new BLOCK_RECT_IT(b);
        int count = 0;
        for (it.start_block(); !it.cycled_rects(); it.forward())
        {
            count++;
        }
        Assert.Equal(3, count);

        BLOCK_LINE_IT lines = new BLOCK_LINE_IT(b);
        Assert.Equal(0, lines.get_line(0, out short xext));
        Assert.Equal(20, xext);
        Assert.Equal(5, lines.get_line(10, out xext));
        Assert.Equal(15, xext);
        Assert.Equal(5, lines.get_line(25, out xext));
        Assert.Equal(10, xext);
        Assert.Equal(0, lines.get_line(9, out xext));
        Assert.True(b.contains(P(2, 5)));
        Assert.False(b.contains(P(2, 15)));
        Assert.True(b.contains(P(18, 15)));
        Assert.False(b.contains(P(18, 25)));
    }

    [Fact]
    public void LineOutsideTheBlockFails()
    {
        PDBLK b = new PDBLK(0, 0, 10, 20);
        BLOCK_LINE_IT lines = new BLOCK_LINE_IT(b);
        Assert.Throws<TessErrorException>(() => lines.get_line(-1, out _));
        Assert.Throws<TessErrorException>(() => lines.get_line(20, out _));
        Assert.Equal(0, lines.get_line(19, out short xext));
        Assert.Equal(10, xext);
    }

    [Fact]
    public void AssignmentCopiesSidesAndBox()
    {
        PDBLK a = new PDBLK(1, 2, 11, 22);
        a.set_index(5);
        a.set_poly_block(new POLY_BLOCK(new TBOX(1, 2, 11, 22), PolyBlockType.PT_FLOWING_TEXT));
        PDBLK b = new PDBLK();
        b.operator_assign(a);
        Assert.Equal(a.bounding_box(), b.bounding_box());
        Assert.Equal(2, b.leftside.Length());
        Assert.Equal(2, b.rightside.Length());
        Assert.NotSame(a.leftside.First(), b.leftside.First());
        Assert.Equal(0, b.index());
        Assert.Null(b.poly_block());
    }

    [Fact]
    public void RenderMaskOfABoundingBoxBlock()
    {
        PDBLK b = new PDBLK(10, 20, 17, 25);
        Image mask = b.render_mask(new FCOORD(1.0f, 0.0f), out TBOX box);
        Assert.Equal(new TBOX(10, 20, 17, 25), box);
        Assert.Equal(7, mask.Pix!.Width);
        Assert.Equal(5, mask.Pix.Height);
        for (int y = 0; y < 5; y++)
        {
            for (int x = 0; x < 7; x++)
            {
                mask.Pix.GetPixel(x, y, out uint v);
                Assert.Equal(1u, v);
            }
        }
    }

    [Fact]
    public void RenderMaskOfATriangle()
    {
        PDBLK b = new PDBLK(0, 0, 10, 10);
        b.set_poly_block(Triangle());
        Image mask = b.render_mask(new FCOORD(1.0f, 0.0f), out TBOX box);
        Assert.Equal(new TBOX(0, 0, 10, 10), box);
        Assert.Equal(10, mask.Pix!.Width);
        Assert.Equal(10, mask.Pix.Height);
        // Mask row 0 is the top of the block (y = 9, a run of 1 pixel), the last row is y = 0 (10 pixels).
        mask.Pix.GetPixel(0, 9, out uint bottomLeft);
        mask.Pix.GetPixel(9, 9, out uint bottomRight);
        mask.Pix.GetPixel(9, 0, out uint topRight);
        mask.Pix.GetPixel(0, 0, out uint topLeft);
        Assert.Equal(1u, bottomLeft);
        Assert.Equal(1u, bottomRight);
        Assert.Equal(0u, topRight);
        Assert.Equal(1u, topLeft);
        mask.Pix.GetPixel(4, 9, out uint v);
        Assert.Equal(1u, v);
        mask.Pix.GetPixel(4, 0, out v);
        Assert.Equal(0u, v);
    }

    [Fact]
    public void RenderMaskOfAnEmptyBoxHasNoPix()
    {
        PDBLK b = new PDBLK(5, 5, 5, 9);
        Image mask = b.render_mask(new FCOORD(1.0f, 0.0f), out TBOX box);
        Assert.Null(mask.Pix);
        Assert.Equal(new TBOX(5, 5, 5, 9), box);
    }
}
