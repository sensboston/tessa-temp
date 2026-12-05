// Unit tests for BLOBNBOX, TO_ROW, TO_BLOCK and the free functions of blobbox.cpp on hand-built
// outlines. The differential test (BlobboxDifferentialTests) compares the same code against the
// native build; these tests pin down values that are easy to verify by hand.

using System;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using C_OUTLINE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>;
using ICOORDELT_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>.Iterator;
using ICOORDELT_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>;
using TO_ROW_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>.Iterator;

namespace Tesseract.Tests.CCStruct;

public sealed class BlobboxTests
{
    // A counter-clockwise rectangular outline from (x0, y0) to (x1, y1).
    private static C_OUTLINE Rect(int x0, int y0, int x1, int y1)
    {
        int w = x1 - x0;
        int h = y1 - y0;
        DIR128[] steps = new DIR128[2 * (w + h)];
        int n = 0;
        for (int i = 0; i < h; ++i)
        {
            steps[n++] = new DIR128((short)(3 << 5));
        }
        for (int i = 0; i < w; ++i)
        {
            steps[n++] = new DIR128((short)(0 << 5));
        }
        for (int i = 0; i < h; ++i)
        {
            steps[n++] = new DIR128((short)(1 << 5));
        }
        for (int i = 0; i < w; ++i)
        {
            steps[n++] = new DIR128((short)(2 << 5));
        }
        return new C_OUTLINE(new ICOORD((short)x1, (short)y0), steps, (short)steps.Length);
    }

    private static C_BLOB Blob(int x0, int y0, int x1, int y1)
    {
        C_OUTLINE_LIST list = new C_OUTLINE_LIST();
        new C_OUTLINE_IT(list).AddToEnd(Rect(x0, y0, x1, y1));
        return new C_BLOB(list);
    }

    private static BLOBNBOX Box(int x0, int y0, int x1, int y1)
    {
        return new BLOBNBOX(Blob(x0, y0, x1, y1));
    }

    private static BLOBNBOX FakeBox(int x0, int y0, int x1, int y1)
    {
        BLOBNBOX box = new BLOBNBOX();
        box.set_bounding_box(new TBOX((short)x0, (short)y0, (short)x1, (short)y1));
        return box;
    }

    [Fact]
    public void BlobnboxFromBlobTakesBoxAreaAndDefaults()
    {
        BLOBNBOX box = Box(10, 20, 30, 50);
        Assert.Equal(new TBOX(10, 20, 30, 50), box.bounding_box());
        Assert.Equal(600, box.enclosed_area());
        Assert.NotNull(box.cblob());
        Assert.Equal(BlobRegionType.BRT_UNKNOWN, box.region_type());
        Assert.Equal(BlobTextFlowType.BTFT_NONE, box.flow());
        Assert.Equal(BlobSpecialTextType.BSTT_SKIP, box.special_text_type());
        Assert.Equal(TabType.TT_NONE, box.left_tab_type());
        Assert.Equal(TabType.TT_NONE, box.right_tab_type());
        Assert.Equal(50, box.base_char_top());
        Assert.Equal(20, box.base_char_bottom());
        Assert.Equal(20, box.baseline_position());
        Assert.False(box.IsDiacritic());
        Assert.False(box.red_box_set());
        Assert.False(box.joined_to_prev());
        Assert.Null(box.owner());
        for (int d = 0; d < (int)BlobNeighbourDir.BND_COUNT; ++d)
        {
            Assert.Null(box.neighbour((BlobNeighbourDir)d));
            Assert.False(box.good_stroke_neighbour((BlobNeighbourDir)d));
        }
        // The constructor calls ReInit before the area is stored: no area based stroke width yet.
        Assert.Equal(0.0f, box.area_stroke_width());
        // A later ReInit computes 2 * area / perimeter = 2 * 600 / 100.
        box.ReInit();
        Assert.Equal(12.0f, box.area_stroke_width());
        // ReInit keeps a stored stroke width.
        box.set_horz_stroke_width(3.5f);
        box.ReInit();
        Assert.Equal(3.5f, box.horz_stroke_width());
    }

    [Fact]
    public void DefaultBlobnboxHasAnEmptyBoxAndNoBlob()
    {
        BLOBNBOX box = new BLOBNBOX();
        Assert.True(box.bounding_box().null_box());
        Assert.Null(box.cblob());
        Assert.Equal(0, box.enclosed_area());
        Assert.False(box.owns_cblob_);
    }

    [Fact]
    public void BoxOperationsMoveReflectAndRotate()
    {
        BLOBNBOX box = Box(10, 20, 30, 50);
        box.translate_box(new ICOORD(5, -3));
        Assert.Equal(new TBOX(15, 17, 35, 47), box.bounding_box());
        Assert.Equal(47, box.base_char_top());
        Assert.Equal(17, box.base_char_bottom());
        box.reflect_box_in_y_axis();
        Assert.Equal(new TBOX(-35, 17, -15, 47), box.bounding_box());

        BLOBNBOX turned = Box(10, 20, 30, 50);
        turned.rotate_box(new FCOORD(0.0f, 1.0f));
        Assert.Equal(new TBOX(-50, 10, -20, 30), turned.bounding_box());
        Assert.Equal(30, turned.base_char_top());
        Assert.Equal(10, turned.base_char_bottom());

        // A diacritic moves its base character range with the box.
        BLOBNBOX dia = Box(10, 20, 30, 50);
        dia.set_diacritic_box(new TBOX(10, 5, 30, 40));
        Assert.True(dia.IsDiacritic());
        dia.translate_box(new ICOORD(0, 10));
        Assert.Equal(new TBOX(10, 30, 30, 60), dia.bounding_box());
        Assert.Equal(50, dia.base_char_top());
        Assert.Equal(15, dia.base_char_bottom());
    }

    [Fact]
    public void RotatingADiacriticBoxAllowsOnlySmallAngles()
    {
        BLOBNBOX dia = Box(10, 20, 30, 50);
        dia.set_diacritic_box(new TBOX(10, 5, 30, 40));
        Assert.Throws<TessErrorException>(() => dia.rotate_box(new FCOORD(0.0f, 1.0f)));
        Assert.Throws<TessErrorException>(() => dia.rotate_box(new FCOORD(0.8f, 0.6f)));
        dia.rotate_box(new FCOORD(1.0f, 0.0f));
        Assert.Equal(new TBOX(10, 20, 30, 50), dia.bounding_box());
        Assert.Equal(40, dia.base_char_top());
        Assert.Equal(5, dia.base_char_bottom());
    }

    [Fact]
    public void RotateRebuildsTheBlobAndTheBox()
    {
        BLOBNBOX box = Box(10, 20, 30, 50);
        box.rotate(new FCOORD(0.0f, 1.0f));
        Assert.Equal(new TBOX(-50, 10, -20, 30), box.bounding_box());
        Assert.Equal(new TBOX(-50, 10, -20, 30), box.cblob()!.bounding_box());
        Assert.Equal(600, box.cblob()!.area());
        Assert.Equal(10, box.baseline_position());
    }

    [Fact]
    public void MergeJoinsTheBoxesAndReallyMergeMovesTheOutlines()
    {
        BLOBNBOX a = Box(0, 0, 10, 10);
        BLOBNBOX b = Box(20, 5, 30, 25);
        a.merge(b);
        Assert.Equal(new TBOX(0, 0, 30, 25), a.bounding_box());
        Assert.Equal(25, a.base_char_top());
        Assert.True(b.joined_to_prev());
        Assert.False(a.joined_to_prev());
        // The blob of a is untouched by merge.
        Assert.Equal(new TBOX(0, 0, 10, 10), a.cblob()!.bounding_box());

        BLOBNBOX c = Box(0, 0, 10, 10);
        BLOBNBOX d = Box(20, 5, 30, 25);
        c.really_merge(d);
        Assert.Equal(new TBOX(0, 0, 30, 25), c.bounding_box());
        Assert.Equal(2, c.cblob()!.out_list().Length());
        Assert.True(d.cblob()!.out_list().Empty());
    }

    [Fact]
    public void ChopInsertsFakeBlobsWithTheBoxesOfTheParts()
    {
        BLOBNBOX_LIST list = new BLOBNBOX_LIST();
        BLOBNBOX_IT it = new BLOBNBOX_IT(list);
        it.AddToEnd(Box(0, 0, 30, 10));
        BLOBNBOX_IT start = new BLOBNBOX_IT(list);
        BLOBNBOX_IT end = new BLOBNBOX_IT(list);
        end.MoveToLast();
        start.Data().chop(start, end, 10.0f);
        // floor(30 / 10) = 3 parts of 31 / 3 pixels each, cut from the right end: the part at the left
        // end changes the box of the real blob, the others are fake blobs inserted after it, the
        // second part from the right first.
        Assert.Equal(3, list.Length());
        BLOBNBOX_IT check = new BLOBNBOX_IT(list);
        TBOX[] boxes = new TBOX[3];
        for (int i = 0; i < 3; ++i)
        {
            boxes[i] = check.Data().bounding_box();
            if (i > 0)
            {
                Assert.Null(check.Data().cblob());
            }
            check.Forward();
        }
        Assert.Equal(new TBOX(0, 0, 10, 10), boxes[0]);
        Assert.Equal(new TBOX(9, 0, 20, 10), boxes[1]);
        Assert.Equal(new TBOX(19, 0, 30, 10), boxes[2]);
        // box_next walks over the chopped blobs as one box; box_next_pre_chopped does not.
        BLOBNBOX_IT walk = new BLOBNBOX_IT(list);
        Assert.Equal(new TBOX(0, 0, 30, 10), BlobBoxFunctions.box_next(walk));
        Assert.True(walk.AtFirst());
        BLOBNBOX_IT pre = new BLOBNBOX_IT(list);
        Assert.Equal(new TBOX(0, 0, 10, 10), BlobBoxFunctions.box_next_pre_chopped(pre));
        Assert.False(pre.AtFirst());
    }

    [Fact]
    public void NeighbourGapsAndClippedMinMax()
    {
        BLOBNBOX box = FakeBox(0, 0, 10, 10);
        BLOBNBOX left = FakeBox(-15, 0, -5, 10);
        BLOBNBOX right = FakeBox(40, 0, 50, 10);
        box.set_neighbour(BlobNeighbourDir.BND_LEFT, left, true);
        box.set_neighbour(BlobNeighbourDir.BND_RIGHT, right, false);
        int[] gaps = new int[(int)BlobNeighbourDir.BND_COUNT];
        box.NeighbourGaps(gaps);
        Assert.Equal(5, gaps[(int)BlobNeighbourDir.BND_LEFT]);
        Assert.Equal(30, gaps[(int)BlobNeighbourDir.BND_RIGHT]);
        Assert.Equal(short.MaxValue, gaps[(int)BlobNeighbourDir.BND_ABOVE]);
        Assert.Equal(short.MaxValue, gaps[(int)BlobNeighbourDir.BND_BELOW]);
        box.MinMaxGapsClipped(out int h_min, out int h_max, out int v_min, out int v_max);
        // The max gap 30 exceeds the box size 10 while the min gap 5 does not: max becomes min.
        Assert.Equal(5, h_min);
        Assert.Equal(5, h_max);
        Assert.Equal(short.MaxValue, v_min);
        Assert.Equal(short.MaxValue, v_max);
        Assert.Equal(1, box.GoodTextBlob());
        left.set_region_type(BlobRegionType.BRT_NOISE);
        Assert.Equal(1, box.NoisyNeighbours());
        Assert.True(left.DeletableNoise());
        box.CleanNeighbours();
        Assert.Null(box.neighbour(BlobNeighbourDir.BND_LEFT));
        Assert.False(box.good_stroke_neighbour(BlobNeighbourDir.BND_LEFT));
        Assert.Same(right, box.neighbour(BlobNeighbourDir.BND_RIGHT));
        // An owned noise blob is not deletable.
        left.set_owner(new ColPartition());
        Assert.False(left.DeletableNoise());
    }

    [Fact]
    public void RegionTypePredicatesAndEnumHelpers()
    {
        Assert.True(BLOBNBOX.IsTextType(BlobRegionType.BRT_TEXT));
        Assert.True(BLOBNBOX.IsTextType(BlobRegionType.BRT_VERT_TEXT));
        Assert.False(BLOBNBOX.IsTextType(BlobRegionType.BRT_UNKNOWN));
        Assert.True(BLOBNBOX.IsImageType(BlobRegionType.BRT_RECTIMAGE));
        Assert.True(BLOBNBOX.IsLineType(BlobRegionType.BRT_VLINE));
        Assert.True(BLOBNBOX.UnMergeableType(BlobRegionType.BRT_POLYIMAGE));
        Assert.False(BLOBNBOX.UnMergeableType(BlobRegionType.BRT_NOISE));
        Assert.Equal(BlobNeighbourDir.BND_RIGHT, BlobBoxFunctions.DirOtherWay(BlobNeighbourDir.BND_LEFT));
        Assert.Equal(BlobNeighbourDir.BND_ABOVE, BlobBoxFunctions.DirOtherWay(BlobNeighbourDir.BND_BELOW));
        Assert.False(BlobBoxFunctions.DominatesInMerge(BlobTextFlowType.BTFT_LEADER, BlobTextFlowType.BTFT_NONE));
        Assert.True(BlobBoxFunctions.DominatesInMerge(BlobTextFlowType.BTFT_NONE, BlobTextFlowType.BTFT_LEADER));
        Assert.True(BlobBoxFunctions.DominatesInMerge(BlobTextFlowType.BTFT_CHAIN, BlobTextFlowType.BTFT_NEIGHBOURS));
        Assert.False(BlobBoxFunctions.DominatesInMerge(BlobTextFlowType.BTFT_NEIGHBOURS, BlobTextFlowType.BTFT_CHAIN));
    }

    [Fact]
    public void MatchingStrokeWidthUsesTheToleranceAndTheZeroRules()
    {
        BLOBNBOX a = FakeBox(0, 0, 10, 10);
        BLOBNBOX b = FakeBox(0, 0, 10, 10);
        a.set_horz_stroke_width(4.0f);
        a.set_vert_stroke_width(4.0f);
        b.set_horz_stroke_width(4.5f);
        b.set_vert_stroke_width(4.5f);
        // Tolerance 4 * 0.25 = 1.
        Assert.True(a.MatchingStrokeWidth(b, 0.25, 0.0));
        Assert.False(a.MatchingStrokeWidth(b, 0.05, 0.0));
        b.set_horz_stroke_width(6.0f);
        b.set_vert_stroke_width(6.0f);
        Assert.False(a.MatchingStrokeWidth(b, 0.25, 0.0));
        Assert.True(a.MatchingStrokeWidth(b, 0.25, 1.0));
        // One direction matching and the other one unknown (zero) is a match.
        b.set_horz_stroke_width(4.0f);
        b.set_vert_stroke_width(0.0f);
        Assert.True(a.MatchingStrokeWidth(b, 0.0, 0.0));
        // Both unknown: only the area based width counts, and it is zero on both sides.
        a.set_horz_stroke_width(0.0f);
        a.set_vert_stroke_width(0.0f);
        b.set_horz_stroke_width(0.0f);
        Assert.True(a.MatchingStrokeWidth(b, 0.0, 0.0));
    }

    [Fact]
    public void ConfirmNoTabViolationComparesTheEdgesWithTheRules()
    {
        BLOBNBOX a = FakeBox(10, 0, 50, 10);
        BLOBNBOX b = FakeBox(20, 0, 60, 10);
        a.set_left_rule(0);
        a.set_right_rule(100);
        b.set_left_rule(0);
        b.set_right_rule(100);
        Assert.True(a.ConfirmNoTabViolation(b));
        // a starts left of b, and the left rule of b lies right of the left edge of a: a violation.
        b.set_left_rule(15);
        Assert.False(a.ConfirmNoTabViolation(b));
        Assert.False(b.ConfirmNoTabViolation(a));
        b.set_left_rule(0);
        // b ends right of a, and the right rule of a lies left of the right edge of b: a violation.
        a.set_right_rule(55);
        Assert.False(a.ConfirmNoTabViolation(b));
        a.set_right_rule(100);
        Assert.True(a.ConfirmNoTabViolation(b));
    }

    [Fact]
    public void DefiniteIndividualFlowRejectsADashAndNeedsABlob()
    {
        BLOBNBOX noblob = FakeBox(0, 0, 40, 4);
        Assert.False(noblob.DefiniteIndividualFlow());
        BLOBNBOX dash = Box(0, 0, 40, 4);
        Assert.False(dash.DefiniteIndividualFlow());
        Assert.False(dash.vert_possible());
        Assert.False(dash.horz_possible());
        BLOBNBOX bar = Box(0, 0, 4, 40);
        bar.set_horz_stroke_width(2.0f);
        Assert.False(bar.DefiniteIndividualFlow());
    }

    [Fact]
    public void BoundsWithinLimitsShrinksTheBoxToTheOutlinePoints()
    {
        // An L shape: a 10 x 30 stem and a 30 x 10 foot.
        DIR128[] steps = new DIR128[120];
        C_OUTLINE_LIST list = new C_OUTLINE_LIST();
        C_OUTLINE_IT it = new C_OUTLINE_IT(list);
        int n = 0;
        // Step codes as in Rect: 3 is up, 0 is left, 1 is down and 2 is right.
        void Add(int code, int count)
        {
            for (int i = 0; i < count; ++i)
            {
                steps[n++] = new DIR128((short)(code << 5));
            }
        }
        Add(3, 10); // up to (30, 10)
        Add(0, 20); // left to (10, 10)
        Add(3, 20); // up to (10, 30)
        Add(0, 10); // left to (0, 30)
        Add(1, 30); // down to (0, 0)
        Add(2, 30); // right to (30, 0)
        C_OUTLINE outline = new C_OUTLINE(new ICOORD(30, 0), steps, (short)n);
        it.AddToEnd(outline);
        BLOBNBOX box = new BLOBNBOX(new C_BLOB(list));
        Assert.Equal(new TBOX(0, 0, 30, 30), box.bounding_box());
        // Within x in [20, 30] only the foot exists: y from 0 to 10.
        Assert.Equal(new TBOX(20, 0, 30, 10), box.BoundsWithinLimits(20, 30));
        // Within x in [0, 5] the whole stem: y from 0 to 30.
        Assert.Equal(new TBOX(0, 0, 5, 30), box.BoundsWithinLimits(0, 5));
        // No outline point inside the range: the box limits are used.
        Assert.Equal(new TBOX(31, 0, 32, 30), box.BoundsWithinLimits(31, 32));
    }

    [Fact]
    public void ListHelpersCleanNeighboursAndDeleteNoise()
    {
        BLOBNBOX_LIST list = new BLOBNBOX_LIST();
        BLOBNBOX_IT it = new BLOBNBOX_IT(list);
        BLOBNBOX keep = Box(0, 0, 10, 10);
        BLOBNBOX noise = Box(20, 0, 30, 10);
        BLOBNBOX owned = Box(40, 0, 50, 10);
        keep.set_region_type(BlobRegionType.BRT_TEXT);
        noise.set_region_type(BlobRegionType.BRT_NOISE);
        owned.set_region_type(BlobRegionType.BRT_NOISE);
        owned.set_owner(new ColPartition());
        keep.set_neighbour(BlobNeighbourDir.BND_RIGHT, noise, true);
        keep.set_neighbour(BlobNeighbourDir.BND_ABOVE, owned, true);
        it.AddToEnd(keep);
        it.AddToEnd(noise);
        it.AddToEnd(owned);
        BLOBNBOX.CleanNeighbours(list);
        Assert.Null(keep.neighbour(BlobNeighbourDir.BND_RIGHT));
        Assert.Same(owned, keep.neighbour(BlobNeighbourDir.BND_ABOVE));
        BLOBNBOX.DeleteNoiseBlobs(list);
        Assert.Equal(2, list.Length());
        Assert.Null(noise.cblob());
        BLOBNBOX.clear_blobnboxes(list);
        Assert.Null(keep.cblob());
        Assert.Null(owned.cblob());
    }

    [Fact]
    public void RemoveCblobHandsTheBlobOverAndClearsOwnership()
    {
        BLOBNBOX box = Box(0, 0, 10, 10);
        C_BLOB blob = box.cblob()!;
        box.set_owns_cblob(true);
        Assert.Same(blob, box.remove_cblob());
        Assert.Null(box.cblob());
        Assert.False(box.owns_cblob_);
        Assert.Null(box.remove_cblob());
    }

    [Fact]
    public void RealBlobWrapsAnOutline()
    {
        BLOBNBOX box = BLOBNBOX.RealBlob(Rect(3, 4, 13, 24));
        Assert.Equal(new TBOX(3, 4, 13, 24), box.bounding_box());
        Assert.Equal(200, box.enclosed_area());
    }

    [Fact]
    public void FindLimitsScanTheOutlinePoints()
    {
        C_BLOB blob = Blob(10, 20, 30, 50);
        BlobBoxFunctions.find_cblob_vlimits(blob, 12.0f, 18.0f, out float ymin, out float ymax);
        Assert.Equal(20.0f, ymin);
        Assert.Equal(50.0f, ymax);
        BlobBoxFunctions.find_cblob_hlimits(blob, 25.0f, 30.0f, out float xmin, out float xmax);
        Assert.Equal(10.0f, xmin);
        Assert.Equal(30.0f, xmax);
        BlobBoxFunctions.find_cblob_limits(blob, -100.0f, 0.0f, new FCOORD(0.0f, 1.0f), out ymin, out ymax);
        // Rotated by 90 degrees: x is the old -y (-50..-20, inside the range), y is the old x.
        Assert.Equal(10.0f, ymin);
        Assert.Equal(30.0f, ymax);
        // No point inside the range: the initial limits stay.
        BlobBoxFunctions.find_cblob_vlimits(blob, 100.0f, 200.0f, out ymin, out ymax);
        Assert.Equal((float)int.MaxValue, ymin);
        Assert.Equal((float)-int.MaxValue, ymax);
        C_BLOB rotated = BlobBoxFunctions.crotate_cblob(blob, new FCOORD(0.0f, 1.0f));
        Assert.Equal(new TBOX(-50, 10, -20, 30), rotated.bounding_box());
        // The source blob is not changed.
        Assert.Equal(new TBOX(10, 20, 30, 50), blob.bounding_box());
    }

    [Fact]
    public void VerticalProjectionCountsTheHeights()
    {
        C_BLOB blob = Blob(10, 20, 14, 23);
        STATS stats = new STATS(5, 20);
        BlobBoxFunctions.vertical_cblob_projection(blob, stats);
        // Every horizontal step adds the y coordinate with a sign: a leftwards step at the top (y 23)
        // adds 23 at x - 1, a rightwards step at the bottom (y 20) adds -20 at x. Each of the four
        // columns 10..13 therefore gets 3, the height of the blob, and the total is 12.
        Assert.Equal(12, stats.get_total());
        for (int x = 5; x <= 20; ++x)
        {
            Assert.Equal(x >= 10 && x <= 13 ? 3 : 0, stats.pile_count(x));
        }
    }

    [Fact]
    public void ToRowConstructorFitsTheRowToTheBlob()
    {
        // Large blob: the row shrinks to the target height around the middle.
        TO_ROW big = new TO_ROW(FakeBox(0, 10, 5, 40), 40.0f, 10.0f, 12.0f);
        Assert.Equal(19.0f, big.min_y());
        Assert.Equal(31.0f, big.max_y());
        Assert.Equal(10.0f, big.initial_min_y());
        Assert.Equal(25.0f, big.mean_y());
        Assert.Equal(1, big.blob_list().Length());
        // Very small blob: the row grows to a third of the row size.
        TO_ROW small = new TO_ROW(FakeBox(0, 10, 5, 12), 12.0f, 10.0f, 12.0f);
        Assert.Equal(9.0f, small.min_y());
        Assert.Equal(13.0f, small.max_y());
        // Anything else keeps its own limits.
        TO_ROW normal = new TO_ROW(FakeBox(0, 10, 5, 20), 20.0f, 10.0f, 12.0f);
        Assert.Equal(10.0f, normal.min_y());
        Assert.Equal(20.0f, normal.max_y());
        Assert.Equal(-1, normal.num_repeated_sets());
        Assert.False(normal.rep_chars_marked());
        Assert.Equal(PITCH_TYPE.PITCH_DUNNO, normal.pitch_decision);
    }

    [Fact]
    public void ToRowAddBlobExpandsTheRowGradually()
    {
        TO_ROW row = new TO_ROW(FakeBox(0, 10, 5, 12), 12.0f, 10.0f, 12.0f);
        // y range 9..13, allowed expansion 12 + 9 - 13 = 8.
        row.add_blob(FakeBox(6, 5, 9, 20), 20.0f, 5.0f, 12.0f);
        // available = (20 - 13) + (9 - 5) = 11, doubled to 22.
        Assert.Equal(9.0f - 4.0f * 8.0f / 22.0f, row.min_y());
        Assert.Equal(13.0f + 7.0f * 8.0f / 22.0f, row.max_y());
        Assert.Equal(2, row.blob_list().Length());
        // A blob inside the row changes nothing.
        float min = row.min_y();
        float max = row.max_y();
        row.add_blob(FakeBox(10, 11, 12, 12), 12.0f, 11.0f, 12.0f);
        Assert.Equal(min, row.min_y());
        Assert.Equal(max, row.max_y());
        // A row that is already as tall as the row size does not grow.
        TO_ROW full = new TO_ROW(FakeBox(0, 0, 5, 12), 12.0f, 0.0f, 12.0f);
        full.add_blob(FakeBox(6, -20, 9, 40), 40.0f, -20.0f, 12.0f);
        Assert.Equal(0.0f, full.min_y());
        Assert.Equal(12.0f, full.max_y());
    }

    [Fact]
    public void ToRowInsertBlobKeepsTheListSortedByLeftEdge()
    {
        TO_ROW row = new TO_ROW();
        int[] lefts = { 30, 10, 50, 20, 10, 40 };
        foreach (int left in lefts)
        {
            row.insert_blob(FakeBox(left, 0, left + 5, 5));
        }
        BLOBNBOX_IT it = new BLOBNBOX_IT(row.blob_list());
        int previous = int.MinValue;
        int count = 0;
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            int left = it.Data().bounding_box().left();
            Assert.True(left >= previous);
            previous = left;
            ++count;
        }
        Assert.Equal(6, count);
        // Equal left edges keep the insertion order: the second 10 comes after the first.
        BLOBNBOX_IT first = new BLOBNBOX_IT(row.blob_list());
        BLOBNBOX one = first.Data();
        first.Forward();
        BLOBNBOX two = first.Data();
        Assert.Equal(10, one.bounding_box().left());
        Assert.Equal(10, two.bounding_box().left());
        Assert.NotSame(one, two);
    }

    [Fact]
    public void ToRowLinesAndParallelLine()
    {
        TO_ROW row = new TO_ROW();
        row.set_line(0.5f, 12.0f, 1.5f);
        Assert.Equal(0.5f, row.line_m());
        Assert.Equal(12.0f, row.line_c());
        Assert.Equal(1.5f, row.line_error());
        row.insert_blob(FakeBox(0, 0, 5, 5));
        row.insert_blob(FakeBox(6, 0, 9, 5));
        row.set_parallel_line(0.75f, 10.0f, 0.5f);
        Assert.Equal(10.0f, row.parallel_c());
        Assert.Equal(0.5f, row.parallel_error());
        // credibility = blob count - 3 * error; y_origin = c / sqrt(1 + gradient^2) = 10 / 1.25.
        Assert.Equal(0.5f, row.believability());
        Assert.Equal(8.0f, row.intercept());
        row.set_limits(3.0f, 9.0f);
        Assert.Equal(3.0f, row.min_y());
        Assert.Equal(9.0f, row.max_y());
        Assert.Equal(6.0f, row.mean_y());
        row.set_num_repeated_sets(2);
        Assert.True(row.rep_chars_marked());
        row.clear_rep_chars_marked();
        Assert.False(row.rep_chars_marked());
    }

    [Fact]
    public void ToRowVerticalProjectionCoversTheRowWithAMargin()
    {
        TO_ROW row = new TO_ROW();
        Assert.Equal(0, row.projection_left);
        row.compute_vertical_projection(); // an empty row does nothing
        Assert.Equal(0, row.projection_right);
        row.insert_blob(Box(20, 0, 24, 3));
        row.insert_blob(FakeBox(40, 0, 50, 5)); // no blob: not projected
        row.compute_vertical_projection();
        Assert.Equal(10, row.projection_left);
        Assert.Equal(60, row.projection_right);
        // The blob is 4 wide and 3 high: four columns of 3 (see VerticalProjectionCountsTheHeights).
        Assert.Equal(12, row.projection.get_total());
        Assert.Equal(3, row.projection.pile_count(20));
        Assert.Equal(3, row.projection.pile_count(23));
    }

    [Fact]
    public void ToRowIsAnElist2Link()
    {
        IntrusiveList<TO_ROW> rows = new IntrusiveList<TO_ROW>();
        TO_ROW_IT it = new TO_ROW_IT(rows);
        TO_ROW a = new TO_ROW();
        TO_ROW b = new TO_ROW();
        it.AddToEnd(a);
        it.AddToEnd(b);
        Assert.Equal(2, rows.Length());
        it.MoveToLast();
        it.Backward();
        Assert.Same(a, it.Data());
    }

    [Fact]
    public void ToBlockStartsEmptyAndKeepsItsBlock()
    {
        TO_BLOCK empty = new TO_BLOCK();
        Assert.Null(empty.block);
        Assert.Equal(PITCH_TYPE.PITCH_DUNNO, empty.pitch_decision);
        Assert.Equal(0.0f, empty.line_size);
        Assert.Null(empty.key_row);
        Assert.True(empty.get_rows().Empty());
        BLOCK block = new BLOCK("b", true, 1, 8, 0, 0, 100, 100);
        TO_BLOCK to_block = new TO_BLOCK(block);
        Assert.Same(block, to_block.block);
        Assert.Equal(0, to_block.min_space);
    }

    [Fact]
    public void ReSetAndReFilterBlobsSortsBlobsBySizeAndResetsThem()
    {
        TO_BLOCK to_block = new TO_BLOCK();
        to_block.line_size = 20.0f;
        // min height 0.25 * 20 = 5, max height 4 * 20 = 80.
        BLOBNBOX_IT it = new BLOBNBOX_IT(to_block.blobs);
        BLOBNBOX medium = Box(0, 0, 10, 20);
        BLOBNBOX dot = Box(0, 0, 3, 3);       // small in height and width: noise
        BLOBNBOX wide = Box(0, 0, 100, 3);    // small in height, wider than max: noise
        BLOBNBOX dash = Box(0, 0, 12, 3);     // small in height, medium width: small
        BLOBNBOX large = Box(0, 0, 10, 90);   // taller than max: large
        medium.set_region_type(BlobRegionType.BRT_TEXT);
        it.AddToEnd(medium);
        it.AddToEnd(dot);
        it.AddToEnd(wide);
        it.AddToEnd(dash);
        it.AddToEnd(large);
        to_block.ReSetAndReFilterBlobs();
        Assert.Equal(1, to_block.blobs.Length());
        Assert.Same(medium, new BLOBNBOX_IT(to_block.blobs).Data());
        Assert.Equal(1, to_block.large_blobs.Length());
        Assert.Same(large, new BLOBNBOX_IT(to_block.large_blobs).Data());
        Assert.Equal(1, to_block.small_blobs.Length());
        Assert.Same(dash, new BLOBNBOX_IT(to_block.small_blobs).Data());
        Assert.Equal(2, to_block.noise_blobs.Length());
        // ReInit resets the region type, and recomputes the area based stroke width.
        Assert.Equal(BlobRegionType.BRT_UNKNOWN, medium.region_type());
        Assert.Equal(2.0f * 200 / 60, medium.area_stroke_width());
    }

    [Fact]
    public void DeleteUnownedNoiseKeepsOwnedBlobsAndTheUnderlines()
    {
        TO_BLOCK to_block = new TO_BLOCK();
        BLOBNBOX noise = Box(0, 0, 3, 3);
        BLOBNBOX owned = Box(10, 0, 13, 3);
        BLOBNBOX underline = Box(20, 0, 23, 3);
        noise.set_region_type(BlobRegionType.BRT_NOISE);
        owned.set_region_type(BlobRegionType.BRT_NOISE);
        owned.set_owner(new ColPartition());
        underline.set_region_type(BlobRegionType.BRT_NOISE);
        new BLOBNBOX_IT(to_block.noise_blobs).AddToEnd(noise);
        new BLOBNBOX_IT(to_block.small_blobs).AddToEnd(owned);
        new BLOBNBOX_IT(to_block.underlines).AddToEnd(underline);
        to_block.DeleteUnownedNoise();
        Assert.True(to_block.noise_blobs.Empty());
        Assert.Equal(1, to_block.small_blobs.Length());
        Assert.Equal(1, to_block.underlines.Length());
    }

    [Fact]
    public void ToBlockRotateRotatesTheListsTheBlockAndTheMedianSize()
    {
        BLOCK block = new BLOCK("b", true, 1, 8, 0, 0, 100, 60);
        ICOORDELT_LIST points = new ICOORDELT_LIST();
        ICOORDELT_IT pit = new ICOORDELT_IT(points);
        pit.AddToEnd(new ICOORDELT(0, 0));
        pit.AddToEnd(new ICOORDELT(0, 60));
        pit.AddToEnd(new ICOORDELT(100, 60));
        pit.AddToEnd(new ICOORDELT(100, 0));
        block.pdblk.set_poly_block(new POLY_BLOCK(points, PolyBlockType.PT_FLOWING_TEXT));
        TO_BLOCK to_block = new TO_BLOCK(block);
        BLOBNBOX a = Box(10, 10, 20, 30);
        BLOBNBOX b = Box(30, 10, 36, 30);
        BLOBNBOX inWordList = Box(50, 10, 60, 20);
        new BLOBNBOX_IT(to_block.blobs).AddToEnd(a);
        new BLOBNBOX_IT(to_block.blobs).AddToEnd(b);
        new BLOBNBOX_IT(to_block.small_word_blobs).AddToEnd(inWordList);
        to_block.rotate(new FCOORD(0.0f, 1.0f));
        Assert.Equal(new TBOX(-30, 10, -10, 20), a.bounding_box());
        Assert.Equal(new TBOX(-30, 30, -10, 36), b.bounding_box());
        // small_word_blobs is not rotated, as upstream.
        Assert.Equal(new TBOX(50, 10, 60, 20), inWordList.bounding_box());
        Assert.Equal(new TBOX(-60, 0, 0, 100), block.pdblk.bounding_box());
        // Widths 20 and 20: STATS::ile(0.5) is 21 - 1 / 2 = 20.5, plus 0.5, truncated: 21.
        // Heights 10 and 6: the median pile 7 is empty, so the median is (6 + 10) / 2 = 8.
        Assert.Equal(21, block.median_size().x());
        Assert.Equal(8, block.median_size().y());
    }

    [Fact]
    public void ToBlockRotateNeedsAPolygon()
    {
        BLOCK block = new BLOCK("b", true, 1, 8, 0, 0, 100, 60);
        TO_BLOCK to_block = new TO_BLOCK(block);
        Assert.Throws<TessErrorException>(() => to_block.rotate(new FCOORD(0.0f, 1.0f)));
    }

    [Fact]
    public void ComputeEdgeOffsetsUsesTheThresholdOfTheBlobCentre()
    {
        // Without images the binary edge offsets are used; with a grey image the threshold under the
        // centre of each blob is read (the image is not changed).
        BLOBNBOX_LIST list = new BLOBNBOX_LIST();
        BLOBNBOX_IT it = new BLOBNBOX_IT(list);
        it.AddToEnd(Box(2, 2, 6, 6));
        BLOBNBOX.ComputeEdgeOffsets(null, null, list);
        BLOBNBOX_LIST list2 = new BLOBNBOX_LIST();
        new BLOBNBOX_IT(list2).AddToEnd(Box(2, 2, 6, 6));
        Leptonica.Pix grey = Leptonica.Pix.Create(10, 10, 8);
        Leptonica.Pix thr = Leptonica.Pix.Create(5, 5, 8);
        for (int y = 0; y < 10; ++y)
        {
            for (int x = 0; x < 10; ++x)
            {
                grey.SetPixel(x, y, x < 4 ? 40u : 200u);
            }
        }
        BLOBNBOX.ComputeEdgeOffsets(new Image(thr), new Image(grey), list2);
        // Both lists were processed without throwing and kept their blobs.
        Assert.Equal(1, list.Length());
        Assert.Equal(1, list2.Length());
    }
}
