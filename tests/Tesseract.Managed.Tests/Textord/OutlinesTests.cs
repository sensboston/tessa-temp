// Unit tests for outline extraction that need no native reference: expected values are derived
// from the algorithm of scanedg.cpp, edgloop.cpp and coutln.cpp and agree with the dumps of the
// native harness (OutlinesDifferentialTests).

using System.Collections.Generic;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using C_OUTLINE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>;

namespace Tesseract.Tests.Textord;

public class OutlinesTests
{
    private static Pix Blank(int width, int height)
    {
        return Pix.Create(width, height, 1);
    }

    private static void FillRect(Pix pix, int x0, int y0, int x1, int y1, uint value)
    {
        for (int y = y0; y < y1; y++)
        {
            for (int x = x0; x < x1; x++)
            {
                pix.SetPixel(x, y, value);
            }
        }
    }

    private static List<C_OUTLINE> Extract(Pix pix)
    {
        C_OUTLINE_LIST list = new C_OUTLINE_LIST();
        C_OUTLINE_IT it = new C_OUTLINE_IT(list);
        PDBLK block = new PDBLK(0, 0, (short)pix.Width, (short)pix.Height);
        ScanEdg.block_edges(new Image(pix), block, it);
        List<C_OUTLINE> result = new List<C_OUTLINE>();
        it.MoveToFirst();
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            result.Add(it.Data());
        }
        return result;
    }

    private static string Steps(C_OUTLINE outline)
    {
        char[] steps = new char[outline.pathlength()];
        for (int i = 0; i < steps.Length; i++)
        {
            steps[i] = (char)('0' + outline.chain_code(i));
        }
        return new string(steps);
    }

    [Fact]
    public void EmptyImageHasNoOutlines()
    {
        Assert.Empty(Extract(Blank(33, 17)));
    }

    [Fact]
    public void SinglePixelIsTooShortToKeep()
    {
        Pix pix = Blank(11, 9);
        pix.SetPixel(5, 5, 1);
        Assert.Empty(Extract(pix));
    }

    [Fact]
    public void SolidRectangleGivesOneCounterClockwiseOutline()
    {
        Pix pix = Blank(7, 3);
        FillRect(pix, 0, 0, 7, 3, 1);
        List<C_OUTLINE> outlines = Extract(pix);
        C_OUTLINE outline = Assert.Single(outlines);
        Assert.Equal("11122222223330000000", Steps(outline));
        Assert.Equal(new ICOORD(0, 3), outline.start_pos());
        Assert.Equal(new TBOX(0, 0, 7, 3), outline.bounding_box());
        Assert.Equal(21, outline.area());
        Assert.Equal(21, outline.outer_area());
        Assert.Equal(20, outline.perimeter());
        Assert.Equal(128, outline.turn_direction());
    }

    [Fact]
    public void HoleIsANegativeOutlineInsideTheParent()
    {
        Pix pix = Blank(10, 10);
        FillRect(pix, 0, 0, 10, 10, 1);
        FillRect(pix, 3, 3, 7, 7, 0);
        List<C_OUTLINE> outlines = Extract(pix);
        Assert.Equal(2, outlines.Count);
        C_OUTLINE outer = outlines[0].outer_area() > 0 ? outlines[0] : outlines[1];
        C_OUTLINE hole = outlines[0].outer_area() > 0 ? outlines[1] : outlines[0];
        Assert.Equal(100, outer.outer_area());
        Assert.Equal(-16, hole.outer_area());
        Assert.True(hole < outer);
        Assert.False(outer < hole);
        Assert.True(outer > hole);
        C_OUTLINE_IT child_it = new C_OUTLINE_IT(outer.child());
        child_it.AddToEnd(hole);
        Assert.Equal(84, outer.area());
        Assert.Equal(56, outer.perimeter());
        Assert.True(outer.IsLegallyNested());
    }

    [Fact]
    public void OutlineLongerThanTheLimitIsDropped()
    {
        Pix pix = Blank(300, 200);
        for (int y = 0; y < 200; y += 2)
        {
            FillRect(pix, 0, y, 299, y + 1, 1);
            if (y + 2 < 200)
            {
                pix.SetPixel((y / 2) % 2 == 0 ? 298 : 0, y + 1, 1);
            }
        }
        Assert.Empty(Extract(pix));
    }

    [Fact]
    public void ReverseTwiceRestoresTheSteps()
    {
        Pix pix = Blank(7, 3);
        FillRect(pix, 0, 0, 7, 3, 1);
        C_OUTLINE outline = Extract(pix)[0];
        string before = Steps(outline);
        outline.reverse();
        Assert.NotEqual(before, Steps(outline));
        outline.reverse();
        Assert.Equal(before, Steps(outline));
    }

    [Fact]
    public void QuarterTurnRotationKeepsTheArea()
    {
        Pix pix = Blank(7, 3);
        FillRect(pix, 0, 0, 7, 3, 1);
        C_OUTLINE outline = Extract(pix)[0];
        C_OUTLINE rotated = new C_OUTLINE(outline, new FCOORD(0.0f, 1.0f));
        Assert.Equal(outline.pathlength(), rotated.pathlength());
        Assert.Equal(21, rotated.outer_area());
        Assert.Equal(3, rotated.bounding_box().width());
        Assert.Equal(7, rotated.bounding_box().height());
    }
}
