// Tests for TBLOB, TESSLINE, EDGEPT and TWERD (blobs.h, blobs.cpp). The first two tests are the cases
// of unittest/blobs_test.cc of upstream Tesseract 5.5.5. The exact results of the polygonal
// approximation and the normalization on real outlines are checked by BlobsDifferentialTests.

using System.Collections.Generic;
using Tesseract.CCStruct;

namespace Tesseract.Tests.CCStruct;

public sealed class BlobsTests
{
    // blobs_test.cc: CycleSize. Counts the number of EDGEPT nodes in the cycle containing start.
    private static int CycleSize(EDGEPT start)
    {
        int count = 0;
        EDGEPT pt = start;
        do
        {
            pt = pt.next!;
            ++count;
        }
        while (pt != start);
        return count;
    }

    private static EDGEPT Square(short left, short bottom, short size)
    {
        return TestBlobs.MakeCycle(
            new TPOINT(left, bottom),
            new TPOINT(left, (short)(bottom + size)),
            new TPOINT((short)(left + size), (short)(bottom + size)),
            new TPOINT((short)(left + size), bottom));
    }

    // blobs_test.cc: EliminateDuplicateOutlinesTest.SameCycleIsEliminated. Two TESSLINEs walking the
    // same cycle are true duplicates: only one may remain, and the cycle's EDGEPTs must survive for
    // the survivor. The two outlines are deliberately rooted at different points of the cycle.
    [Fact]
    public void SameCycleIsEliminated()
    {
        EDGEPT cycle1 = TestBlobs.MakeCycle(new TPOINT(0, 0), new TPOINT(0, 20), new TPOINT(20, 20), new TPOINT(20, 0));

        TBLOB blob = new TBLOB();
        TESSLINE outline1 = new TESSLINE();
        outline1.topleft = new TPOINT(0, 20);
        outline1.botright = new TPOINT(20, 20);
        outline1.loop = cycle1;

        TESSLINE outline2 = new TESSLINE();
        outline2.topleft = new TPOINT(0, 20);
        outline2.botright = new TPOINT(20, 20);
        outline2.loop = cycle1.next; // same cycle as outline1, different root point
        outline1.next = outline2;
        blob.outlines = outline1;

        blob.EliminateDuplicateOutlines();

        // Exactly one outline remains ...
        Assert.Same(outline1, blob.outlines);
        Assert.Null(outline1.next);
        // ... and its cycle is intact and still traversable.
        Assert.Equal(4, CycleSize(outline1.loop!));
    }

    // blobs_test.cc: EliminateDuplicateOutlinesTest.SameBoxDifferentCycleIsKept. Two TESSLINEs with
    // the same bounding box but different cycles are not duplicates: both must remain.
    [Fact]
    public void SameBoxDifferentCycleIsKept()
    {
        EDGEPT cycle1 = TestBlobs.MakeCycle(new TPOINT(0, 0), new TPOINT(0, 20), new TPOINT(20, 20), new TPOINT(20, 0));
        EDGEPT cycle2 = TestBlobs.MakeCycle(new TPOINT(21, 0), new TPOINT(21, 20), new TPOINT(41, 20), new TPOINT(41, 0));

        TBLOB blob = new TBLOB();
        TESSLINE outline1 = new TESSLINE();
        outline1.topleft = new TPOINT(0, 20);
        outline1.botright = new TPOINT(20, 20);
        outline1.loop = cycle1;

        TESSLINE outline2 = new TESSLINE();
        outline2.topleft = new TPOINT(0, 20);
        outline2.botright = new TPOINT(20, 20);
        outline2.loop = cycle2; // different cycle, same box
        outline1.next = outline2;
        blob.outlines = outline1;

        blob.EliminateDuplicateOutlines();

        // Both outlines must survive.
        Assert.Same(outline1, blob.outlines);
        Assert.Same(outline2, outline1.next);
        Assert.Null(outline2.next);
        // Both cycles must remain intact.
        Assert.Equal(4, CycleSize(outline1.loop!));
        Assert.Equal(4, CycleSize(outline2.loop!));
    }

    [Fact]
    public void IsCrossedFindsCrossingSegments()
    {
        Assert.True(TPOINT.IsCrossed(new TPOINT(0, 0), new TPOINT(10, 10), new TPOINT(0, 10), new TPOINT(10, 0)));
        Assert.False(TPOINT.IsCrossed(new TPOINT(0, 0), new TPOINT(10, 0), new TPOINT(0, 5), new TPOINT(10, 5)));
        Assert.False(TPOINT.IsCrossed(new TPOINT(0, 0), new TPOINT(4, 4), new TPOINT(5, 0), new TPOINT(5, 10)));
    }

    [Fact]
    public void TpointOperatorsNarrowLikeCpp()
    {
        TPOINT a = new TPOINT(32767, -32768);
        a.AddAssign(new TPOINT(1, -1));
        Assert.Equal(new TPOINT(-32768, 32767), a);
        TPOINT b = new TPOINT(7, -7);
        b.DivideAssign(2);
        Assert.Equal(new TPOINT(3, -3), b);
        TPOINT d = default;
        d.diff(new TPOINT(5, 9), new TPOINT(2, 4));
        Assert.Equal(new TPOINT(3, 5), d);
        Assert.Equal(3 * 7 - 5 * 2, d.cross(new TPOINT(2, 7)));
        Assert.Equal(3 * 2 + 5 * 7, d.dot(new TPOINT(2, 7)));
        Assert.Equal(34, d.length2());
    }

    [Fact]
    public void TesslineMovesScalesAndRotates()
    {
        TESSLINE line = TESSLINE.BuildFromOutlineList(Square(10, 20, 40));
        Assert.Equal(new TBOX(10, 20, 50, 60), line.bounding_box());
        line.Move(new ICOORD(-10, -20));
        Assert.Equal(new TBOX(0, 0, 40, 40), line.bounding_box());
        line.Scale(0.5f);
        Assert.Equal(new TBOX(0, 0, 20, 20), line.bounding_box());
        // A rotation by 90 degrees anticlockwise: (x, y) -> (-y, x).
        line.Rotate(new FCOORD(0.0f, 1.0f));
        Assert.Equal(new TBOX(-20, 0, 0, 20), line.bounding_box());
        // The vectors follow the points.
        EDGEPT pt = line.loop!;
        do
        {
            Assert.Equal(pt.next!.pos.x - pt.pos.x, pt.vec.x);
            Assert.Equal(pt.next.pos.y - pt.pos.y, pt.vec.y);
            pt = pt.next;
        }
        while (pt != line.loop);
    }

    [Fact]
    public void HiddenPointsAreLeftOutOfTheBoundingBox()
    {
        EDGEPT cycle = TestBlobs.MakeCycle(new TPOINT(0, 0), new TPOINT(0, 10), new TPOINT(10, 10),
                                           new TPOINT(20, 3), new TPOINT(10, 0));
        TESSLINE line = TESSLINE.BuildFromOutlineList(cycle);
        Assert.Equal(new TBOX(0, 0, 20, 10), line.bounding_box());
        // A hidden point still counts when its predecessor is visible ...
        EDGEPT p2 = cycle.next!.next!;
        EDGEPT p3 = p2.next!;
        p2.Hide();
        line.ComputeBoundingBox();
        Assert.Equal(new TBOX(0, 0, 20, 10), line.bounding_box());
        // ... and is left out when the predecessor is hidden too.
        p3.Hide();
        line.ComputeBoundingBox();
        Assert.Equal(new TBOX(0, 0, 10, 10), line.bounding_box());
        Assert.True(p3.IsHidden());
        p3.Reveal();
        Assert.False(p3.IsHidden());
    }

    [Fact]
    public void BlobCopiesAreDeep()
    {
        TBLOB blob = TestBlobs.RectBlob(new TBOX(5, 6, 25, 46));
        TBLOB copy = new TBLOB(blob);
        Assert.NotSame(blob.outlines, copy.outlines);
        Assert.NotSame(blob.outlines!.loop, copy.outlines!.loop);
        Assert.Equal(blob.bounding_box(), copy.bounding_box());
        copy.Move(new ICOORD(100, 0));
        Assert.Equal(new TBOX(5, 6, 25, 46), blob.bounding_box());
        Assert.Equal(new TBOX(105, 6, 125, 46), copy.bounding_box());
        Assert.Equal(1, copy.NumOutlines());
        Assert.Equal(800, copy.BBArea());
        TBLOB shallow = TBLOB.ShallowCopy(blob);
        Assert.Null(shallow.outlines);
        Assert.Equal(new TBOX(0, 0, 0, 0), shallow.bounding_box());
    }

    [Fact]
    public void PolygonalCopyOfARectangle()
    {
        // A 20 x 10 rectangle, counter-clockwise from (3, 4).
        List<ICOORD> steps = new List<ICOORD>();
        for (int i = 0; i < 20; ++i)
        {
            steps.Add(new ICOORD(1, 0));
        }
        for (int i = 0; i < 10; ++i)
        {
            steps.Add(new ICOORD(0, 1));
        }
        for (int i = 0; i < 20; ++i)
        {
            steps.Add(new ICOORD(-1, 0));
        }
        for (int i = 0; i < 10; ++i)
        {
            steps.Add(new ICOORD(0, -1));
        }
        C_OUTLINE outline = new C_OUTLINE(new ICOORD(3, 4), steps);
        C_BLOB blob = new C_BLOB(outline);

        TBLOB plain = TBLOB.PolygonalCopy(false, blob);
        Assert.Equal(1, plain.NumOutlines());
        Assert.Equal(new TBOX(3, 4, 23, 14), plain.bounding_box());
        Assert.False(plain.outlines!.is_hole);
        EDGEPT pt = plain.outlines.loop!;
        int count = 0;
        do
        {
            Assert.Null(pt.src_outline);
            ++count;
            pt = pt.next!;
        }
        while (pt != plain.outlines.loop);
        Assert.Equal(4, count);

        TBLOB detailed = TBLOB.PolygonalCopy(true, blob);
        Assert.Equal(new TBOX(3, 4, 23, 14), detailed.bounding_box());
        int total_steps = 0;
        pt = detailed.outlines!.loop!;
        do
        {
            Assert.Same(outline, pt.src_outline);
            total_steps += pt.step_count;
            pt = pt.next!;
        }
        while (pt != detailed.outlines.loop);
        // The steps of the polygon edges cover the whole path.
        Assert.Equal(outline.pathlength(), total_steps);
    }

    // Returns the number of points of the polygonal approximation of an outline built from the
    // given runs of unit steps (direction, count), counter-clockwise from (0, 0).
    private static int PolygonSize(params (int dx, int dy, int count)[] runs)
    {
        List<ICOORD> steps = new List<ICOORD>();
        foreach (var (dx, dy, count) in runs)
        {
            for (int i = 0; i < count; ++i)
            {
                steps.Add(new ICOORD((short)dx, (short)dy));
            }
        }
        C_BLOB blob = new C_BLOB(new C_OUTLINE(new ICOORD(0, 0), steps));
        TBLOB tblob = TBLOB.PolygonalCopy(false, blob);
        return CycleSize(tblob.outlines!.loop!);
    }

    private static int PolygonSizeOfRectangleWithBump(int width, int height, int bump)
    {
        int below = (height - bump) / 2;
        return PolygonSize(
            (1, 0, width), (0, 1, below), (1, 0, bump), (0, 1, bump), (-1, 0, bump),
            (0, 1, height - bump - below), (-1, 0, width), (0, -1, height));
    }

    // Upstream fix eb309eef (blobs_test.cc: PolygonalCopyTest.LargeOutlineLosesSmallBump). The limit
    // for removing close fixed points is area * 400 / 44000 where area is height squared. The 32-bit
    // product overflows above 2317 pixels, and the limit became negative so no point was removed
    // (9 points instead of 4). With the 64-bit product the small bump is removed at both sizes.
    [Fact]
    public void PolygonalCopyLargeOutlineLosesSmallBump()
    {
        Assert.Equal(4, PolygonSizeOfRectangleWithBump(10, 2000, 4));
        Assert.Equal(4, PolygonSizeOfRectangleWithBump(10, 2400, 4));
    }

    // Upstream fix 1350d38e. cutline squares the deviation of each point from the straight line
    // between the ends of a chain. The deviation is a cross product, so for a chain of 120 x 1500
    // pixels it is 180 000 and its square 3.24e10, far above INT32_MAX. The 32-bit code wrapped
    // around and gave a small value, so the point was not marked (the chain is short enough that the
    // length test vlen >= 126 does not mark it either); with 64-bit arithmetic the middle point, which is
    // clearly off the line, must be marked as fixed. The same chain at a tenth of the size (12 x 150), where
    // nothing overflows, gives the same decision.
    [Theory]
    [InlineData(120, 1500)]
    [InlineData(12, 150)]
    public void CutlineMarksFarPointWithoutOverflow(int width, int height)
    {
        EDGEPT first = TestBlobs.MakeCycle(
            new TPOINT(0, 0), new TPOINT(0, (short)height), new TPOINT((short)width, 0));
        EDGEPT middle = first.next!;
        EDGEPT last = middle.next!;
        first.vec = new TPOINT(0, (short)height);
        middle.vec = new TPOINT((short)width, (short)-height);
        last.vec = new TPOINT((short)-width, 0);
        Assert.False(middle.@fixed);
        PolyAprx.cutline(first, last, width * height);
        Assert.True(middle.@fixed);
    }

    [Fact]
    public void DivisibleBlobSeparatesOutlinesAndDivideBlobsMovesThem()
    {
        TBLOB blob = new TBLOB();
        TESSLINE left = TESSLINE.BuildFromOutlineList(Square(0, 0, 10));
        TESSLINE right = TESSLINE.BuildFromOutlineList(Square(50, 0, 10));
        left.next = right;
        blob.outlines = left;
        TPOINT location = default;
        Assert.True(BlobsFunctions.divisible_blob(blob, false, ref location));
        Assert.Equal(30, location.x);
        TBLOB other = new TBLOB();
        BlobsFunctions.divide_blobs(blob, other, false, location);
        Assert.Same(left, blob.outlines);
        Assert.Null(left.next);
        Assert.Same(right, other.outlines);
        Assert.Null(right.next);

        // A blob with one outline, or with touching outlines, is not divisible.
        Assert.False(BlobsFunctions.divisible_blob(blob, false, ref location));
        TBLOB touching = new TBLOB();
        TESSLINE a = TESSLINE.BuildFromOutlineList(Square(0, 0, 10));
        TESSLINE b = TESSLINE.BuildFromOutlineList(Square(2, 0, 10));
        a.next = b;
        touching.outlines = a;
        Assert.False(BlobsFunctions.divisible_blob(touching, false, ref location));
    }

    [Fact]
    public void CorrectBlobOrderSwapsOutlinesWhenTheCentersAreReversed()
    {
        TBLOB first = TestBlobs.RectBlob(new TBOX(50, 0, 60, 10));
        TBLOB second = TestBlobs.RectBlob(new TBOX(0, 0, 10, 10));
        TESSLINE first_outline = first.outlines!;
        TESSLINE second_outline = second.outlines!;
        first.CorrectBlobOrder(second);
        Assert.Same(second_outline, first.outlines);
        Assert.Same(first_outline, second.outlines);
        // In the right order nothing changes.
        first.CorrectBlobOrder(second);
        Assert.Same(first_outline, second.outlines);
    }

    [Fact]
    public void TwerdMergesBlobsAndKeepsTheOthers()
    {
        TWERD word = TestBlobs.RectWord(new TBOX(0, 0, 10, 10), new TBOX(20, 0, 30, 10), new TBOX(40, 0, 50, 10),
                                        new TBOX(60, 0, 70, 10));
        Assert.Equal(4u, word.NumBlobs());
        Assert.Equal(new TBOX(0, 0, 70, 10), word.bounding_box());
        word.MergeBlobs(1, 3);
        Assert.Equal(3u, word.NumBlobs());
        Assert.Equal(2, word.blobs[1]!.NumOutlines());
        Assert.Equal(new TBOX(20, 0, 50, 10), word.blobs[1]!.bounding_box());
        Assert.Equal(new TBOX(60, 0, 70, 10), word.blobs[2]!.bounding_box());
        // An empty or reversed range does nothing, an end past the last blob is clipped.
        word.MergeBlobs(2, 2);
        word.MergeBlobs(3, 1);
        Assert.Equal(3u, word.NumBlobs());
        word.MergeBlobs(1, 100);
        Assert.Equal(2u, word.NumBlobs());
        Assert.Equal(3, word.blobs[1]!.NumOutlines());
        TWERD copy = new TWERD(word);
        word.Clear();
        Assert.Equal(0u, word.NumBlobs());
        Assert.Equal(2u, copy.NumBlobs());
    }

    [Fact]
    public void BlNormalizeWithoutRowPutsTheBoxAtTheOrigin()
    {
        TWERD word = TestBlobs.RectWord(new TBOX(100, 200, 120, 240));
        DENORM word_denorm = new DENORM();
        word.BLNormalize(null, null, null, false, 20.0f, 0.0f, false, null, word_denorm);
        // scale = 128 / 20 = 6.4; origin (100, 200), no final shift without a row.
        Assert.Equal(new TBOX(0, 0, 128, 256), word.blobs[0]!.bounding_box());
        DENORM blob_denorm = word.blobs[0]!.denorm();
        Assert.Equal(6.4f, blob_denorm.x_scale());
        Assert.Equal(6.4f, blob_denorm.y_scale());
        Assert.Equal(100.0f, blob_denorm.x_origin_);
        Assert.Equal(200.0f, blob_denorm.y_origin_);
        Assert.Equal(0.0f, blob_denorm.final_yshift_);
        Assert.Equal(6.4f, word_denorm.y_scale());
        Assert.Equal(200.0f, word_denorm.y_origin_);
        Assert.False(blob_denorm.inverse());
    }

    [Fact]
    public void ClassifyNormalizeNeedsABlockWithAClassifyRotation()
    {
        TBLOB blob = TestBlobs.RectBlob(new TBOX(0, 0, 20, 40));
        Assert.Null(blob.ClassifyNormalizeIfNeeded());
        BLOCK block = new BLOCK("b", true, 0, 0, 0, 0, 100, 100);
        blob.Normalize(block, null, null, 0.0f, 0.0f, 1.0f, 1.0f, 0.0f, 0.0f, false, null);
        Assert.Null(blob.ClassifyNormalizeIfNeeded());
        block.set_classify_rotation(new FCOORD(0.0f, 1.0f));
        TBLOB? rotated = blob.ClassifyNormalizeIfNeeded();
        Assert.NotNull(rotated);
        Assert.Same(blob.denorm(), rotated.denorm().predecessor());
        Assert.Same(blob.denorm(), rotated.denorm().RootDenorm());
        // The blob was turned by 90 degrees, so it is now 40 wide and 20 high.
        Assert.Equal(40, rotated.bounding_box().width());
        Assert.Equal(20, rotated.bounding_box().height());
    }
}
