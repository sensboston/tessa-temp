// Unit tests for the M3.5 blkocc and underlin ports, including the outline-backed split path.

using System.Collections.Generic;
using Tesseract.CCStruct;
using Tesseract.Textord;

namespace Tesseract.Tests.Textord;

public sealed class UnderlinTests
{
    private static C_OUTLINE Rectangle(int left, int bottom, int right, int top)
    {
        List<ICOORD> steps = new List<ICOORD>();
        for (int x = left; x < right; ++x)
        {
            steps.Add(new ICOORD(1, 0));
        }
        for (int y = bottom; y < top; ++y)
        {
            steps.Add(new ICOORD(0, 1));
        }
        for (int x = right; x > left; --x)
        {
            steps.Add(new ICOORD(-1, 0));
        }
        for (int y = top; y > bottom; --y)
        {
            steps.Add(new ICOORD(0, -1));
        }
        return new C_OUTLINE(new ICOORD((short)left, (short)bottom), steps);
    }

    private static C_BLOB Blob(params C_OUTLINE[] outlines)
    {
        return new C_BLOB(new List<C_OUTLINE>(outlines));
    }

    private static QSPLINE Baseline(int left, int right, double y = 0.0)
    {
        return new QSPLINE(1, new[] { left, right }, new[] { 0.0, 0.0, y });
    }

    private static C_OUTLINE[] Characters() => new[]
    {
        Rectangle(3, 1, 8, 10),
        Rectangle(12, 1, 17, 10),
        Rectangle(21, 1, 26, 10),
    };

    [Fact]
    public void BlobConstructionNestsHolesAndPreservesSignedArea()
    {
        C_OUTLINE outer = Rectangle(0, 0, 20, 20);
        C_OUTLINE hole = Rectangle(5, 5, 15, 15);
        hole.reverse();
        List<C_OUTLINE> source = new List<C_OUTLINE> { hole, outer };

        C_BLOB blob = new C_BLOB(source);

        Assert.Empty(source);
        Assert.Equal(1, blob.out_list().Length());
        Assert.Equal(1, blob.out_list().First()!.child().Length());
        Assert.Equal(300, blob.area());
        Assert.Equal(120, blob.perimeter());
    }

    private static C_BLOB UnderlinedWord()
    {
        List<C_OUTLINE> outlines = new List<C_OUTLINE>
        {
            Rectangle(0, -3, 31, -1),
        };
        outlines.AddRange(Characters());
        return new C_BLOB(outlines);
    }

    [Fact]
    public void BlockOccupancyRecognizesUnderlinesAndOverlinesButNotPlainText()
    {
        Assert.True(BlkOcc.test_underline(false, UnderlinedWord(), 0, 10));
        Assert.False(BlkOcc.test_underline(false, Blob(Characters()), 0, 10));

        List<C_OUTLINE> overlined = new List<C_OUTLINE>
        {
            Rectangle(0, 12, 31, 14),
        };
        overlined.AddRange(Characters());
        Assert.True(BlkOcc.test_underline(false, new C_BLOB(overlined), 0, 10));
    }

    [Fact]
    public void UnderlineProjectionFindsEachTextRun()
    {
        BLOBNBOX underline = new BLOBNBOX(UnderlinedWord());
        List<ICOORDELT> chopCells = new List<ICOORDELT>();
        Underlin.find_underlined_blobs(underline, Baseline(-5, 35), 10.0f, 0.0f, chopCells);

        Assert.Equal(3, chopCells.Count);
        Assert.Equal((3, 8), ((int)chopCells[0].x(), (int)chopCells[0].y()));
        Assert.Equal((12, 17), ((int)chopCells[1].x(), (int)chopCells[1].y()));
        Assert.Equal((21, 26), ((int)chopCells[2].x(), (int)chopCells[2].y()));
    }

    [Fact]
    public void MostOverlappingRowSelectsTheBaselineBesideTheBlob()
    {
        TO_ROW high = new TO_ROW { baseline = Baseline(-5, 35, 20.0), xheight = 10.0f, ascrise = 2.0f, descdrop = 2.0f };
        TO_ROW target = new TO_ROW { baseline = Baseline(-5, 35), xheight = 10.0f, ascrise = 2.0f, descdrop = 2.0f };
        TO_ROW low = new TO_ROW { baseline = Baseline(-5, 35, -20.0), xheight = 10.0f, ascrise = 2.0f, descdrop = 2.0f };
        BLOBNBOX underline = new BLOBNBOX(UnderlinedWord());

        Assert.Same(target, Underlin.most_overlapping_row(new[] { high, target, low }, underline));
        Assert.Null(Underlin.most_overlapping_row(new TO_ROW[0], underline));
    }

    [Fact]
    public void RestoreWithNoRowsLeavesUnderlineCandidatesUntouched()
    {
        TO_BLOCK block = new TO_BLOCK();
        block.underlines.Add(new BLOBNBOX(UnderlinedWord()));

        Underlin.restore_underlined_blobs(block);

        Assert.Single(block.underlines);
    }

    [Fact]
    public void RestoreUnderlinedBlobsChopsTextBackIntoTheRow()
    {
        TO_BLOCK block = new TO_BLOCK();
        TO_ROW row = new TO_ROW
        {
            baseline = Baseline(-5, 35),
            xheight = 10.0f,
            ascrise = 0.0f,
            descdrop = 0.0f,
        };
        block.get_rows().Add(row);
        block.underlines.Add(new BLOBNBOX(UnderlinedWord()));

        Underlin.restore_underlined_blobs(block);

        Assert.Equal(new[] { 3, 12, 21 },
            row.blob_list().ConvertAll(blob => (int)blob.bounding_box().left()));
        Assert.Equal(3, row.blob_list().Count);
        Assert.Equal(new[] { 55, 55, 55 }, row.blob_list().ConvertAll(blob => blob.cblob()!.area()));
        Assert.Equal(new[] { 0, 8, 17, 26 },
            block.underlines.ConvertAll(blob => (int)blob.bounding_box().left()));
        Assert.Equal(new[] { 3, 12, 21, 31 },
            block.underlines.ConvertAll(blob => (int)blob.bounding_box().right()));
        Assert.All(row.blob_list(), blob => Assert.NotNull(blob.cblob()));
        Assert.All(block.underlines, blob => Assert.NotNull(blob.cblob()));
    }
}
