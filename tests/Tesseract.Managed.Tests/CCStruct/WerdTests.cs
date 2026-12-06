// Unit tests for C_BLOB, WERD, ROW, BLOCK, PARA and ParagraphModel on hand-built outlines.
// The differential test (WerdDifferentialTests) compares the same code against the native build;
// these tests pin down values that are easy to verify by hand.

using System;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>.Iterator;
using BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using C_OUTLINE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>;
using ROW_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ROW>.Iterator;
using WERD_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.WERD>.Iterator;

namespace Tesseract.Tests.CCStruct;

public sealed class WerdTests
{
    // A counter-clockwise rectangular outline from (x0, y0) to (x1, y1): up, left, down, right.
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

    private static WERD Word(string text, params C_BLOB[] blobs)
    {
        C_BLOB_LIST list = new C_BLOB_LIST();
        C_BLOB_IT it = new C_BLOB_IT(list);
        foreach (C_BLOB blob in blobs)
        {
            it.AddToEnd(blob);
        }
        return new WERD(list, 1, text);
    }

    [Fact]
    public void BlobFromNestedOutlinesPutsTheHoleBelowTheOuterOutline()
    {
        // The hole is given first and the order of the list is undefined: the blob nests it.
        C_OUTLINE hole = Rect(3, 3, 6, 6);
        hole.reverse();
        C_OUTLINE_LIST list = new C_OUTLINE_LIST();
        C_OUTLINE_IT it = new C_OUTLINE_IT(list);
        it.AddToEnd(hole);
        it.AddToEnd(Rect(0, 0, 10, 10));
        C_BLOB blob = new C_BLOB(list);
        Assert.True(list.Empty());
        Assert.Equal(1, blob.out_list().Length());
        C_OUTLINE outer = blob.out_list().First()!;
        Assert.Equal(1, outer.child().Length());
        Assert.Equal(100 - 9, blob.area());
        Assert.Equal(100, blob.outer_area());
        Assert.Equal(40 + 12, blob.perimeter());
        TBOX box = blob.bounding_box();
        Assert.Equal(new TBOX(0, 0, 10, 10), box);
        Assert.False(outer.flag(C_OUTLINE_FLAGS.COUT_INVERSE));
    }

    [Fact]
    public void ConstructBlobsFromOutlinesSendsIllegalNestingToTheBadList()
    {
        // A second outline of the same orientation inside the first is not a legal child.
        C_OUTLINE_LIST list = new C_OUTLINE_LIST();
        C_OUTLINE_IT it = new C_OUTLINE_IT(list);
        it.AddToEnd(Rect(0, 0, 20, 20));
        it.AddToEnd(Rect(5, 5, 10, 10));
        it.AddToEnd(Rect(30, 0, 40, 10));
        C_BLOB_LIST good = new C_BLOB_LIST();
        C_BLOB_LIST bad = new C_BLOB_LIST();
        C_BLOB.ConstructBlobsFromOutlines(true, list, new C_BLOB_IT(good), new C_BLOB_IT(bad));
        Assert.True(list.Empty());
        Assert.Equal(2, good.Length());
        Assert.Equal(1, bad.Length());
        Assert.Equal(new TBOX(0, 0, 20, 20), bad.First()!.bounding_box());
    }

    [Fact]
    public void ConstructBlobsFromOutlinesWithoutBadListKeepsEverythingInTheGoodList()
    {
        C_OUTLINE_LIST list = new C_OUTLINE_LIST();
        C_OUTLINE_IT it = new C_OUTLINE_IT(list);
        it.AddToEnd(Rect(0, 0, 20, 20));
        it.AddToEnd(Rect(5, 5, 10, 10));
        C_BLOB_LIST good = new C_BLOB_LIST();
        C_BLOB.ConstructBlobsFromOutlines(false, list, new C_BLOB_IT(good), null);
        Assert.Equal(2, good.Length());
    }

    [Fact]
    public void FakeBlobHasOneOutlineWithoutSteps()
    {
        C_BLOB blob = C_BLOB.FakeBlob(new TBOX(2, 3, 12, 8));
        Assert.Equal(1, blob.out_list().Length());
        Assert.Equal(0, blob.out_list().First()!.pathlength());
        Assert.Equal(0, blob.area());
    }

    [Fact]
    public void BlobMoveRotateAndSort()
    {
        C_BLOB a = Blob(0, 0, 10, 4);
        C_BLOB b = Blob(40, 0, 50, 4);
        C_BLOB c = Blob(20, 0, 30, 4);
        a.move(new ICOORD(5, -2));
        Assert.Equal(new TBOX(5, -2, 15, 2), a.bounding_box());
        a.rotate(new FCOORD(0.0f, 1.0f));
        Assert.Equal(new TBOX(-2, 5, 2, 15), a.bounding_box());
        C_BLOB_LIST list = new C_BLOB_LIST();
        C_BLOB_IT it = new C_BLOB_IT(list);
        it.AddToEnd(b);
        it.AddToEnd(c);
        it.AddToEnd(a);
        list.Sort(C_BLOB.SortByXMiddle);
        Assert.Same(a, list.First());
        // x middles: a 0, c 25.
        Assert.Equal(-25, C_BLOB.SortByXMiddle(a, c));
        C_BLOB copy = C_BLOB.deep_copy(b);
        Assert.NotSame(b, copy);
        Assert.Equal(b.bounding_box(), copy.bounding_box());
        Assert.Equal(b.area(), copy.area());
    }

    [Fact]
    public void BlobBaselineEstimateIsTheBottomOfASimpleBlob()
    {
        Assert.Equal(7, Blob(3, 7, 13, 27).EstimateBaselinePosition());
    }

    [Fact]
    public void WordMovesRejectedInverseBlobs()
    {
        C_BLOB normal1 = Blob(0, 0, 4, 10);
        C_BLOB normal2 = Blob(6, 0, 10, 10);
        C_BLOB odd = Blob(12, 0, 16, 10);
        odd.out_list().First()!.set_flag(C_OUTLINE_FLAGS.COUT_INVERSE, true);
        WERD word = Word("ab", normal1, odd, normal2);
        Assert.False(word.flag(WERD_FLAGS.W_INVERSE));
        Assert.Equal(2, word.cblob_list().Length());
        Assert.Equal(1, word.rej_cblob_list().Length());
        Assert.Equal(1, word.space());
        Assert.Equal("ab", word.text());
        // The bounding box includes the rejected blob, the true one does not.
        Assert.Equal(new TBOX(0, 0, 16, 10), word.bounding_box());
        Assert.Equal(new TBOX(0, 0, 10, 10), word.true_bounding_box());
    }

    [Fact]
    public void WordFlagsAndScriptId()
    {
        WERD word = new WERD();
        Assert.False(word.flag(WERD_FLAGS.W_BOL));
        word.set_flag(WERD_FLAGS.W_BOL, true);
        word.set_flag(WERD_FLAGS.W_EOL, true);
        word.set_flag(WERD_FLAGS.W_BOL, false);
        Assert.False(word.flag(WERD_FLAGS.W_BOL));
        Assert.True(word.flag(WERD_FLAGS.W_EOL));
        word.set_display_flag((byte)DISPLAY_FLAGS.DF_BLAMER, true);
        Assert.True(word.display_flag((byte)DISPLAY_FLAGS.DF_BLAMER));
        Assert.False(word.display_flag((byte)DISPLAY_FLAGS.DF_TEXT));
        word.set_script_id(70000);
        Assert.Equal(70000 - 65536, word.script_id());
        WERD shallow = word.shallow_copy();
        Assert.True(shallow.flag(WERD_FLAGS.W_EOL));
        Assert.Equal(0, shallow.script_id());
    }

    [Fact]
    public void WordJoinAndCopyOn()
    {
        WERD left = Word("a", Blob(0, 0, 5, 5));
        WERD right = Word("b", Blob(10, 0, 15, 5), Blob(20, 0, 25, 5));
        left.copy_on(right);
        Assert.Equal(3, left.cblob_list().Length());
        Assert.Equal(2, right.cblob_list().Length());
        left.join_on(right);
        Assert.Equal(5, left.cblob_list().Length());
        Assert.True(right.cblob_list().Empty());
        Assert.Equal(new TBOX(0, 0, 25, 5), left.bounding_box());
    }

    [Fact]
    public void WordCleanNoiseMovesSmallOutlinesToTheRejectList()
    {
        C_OUTLINE_LIST list = new C_OUTLINE_LIST();
        C_OUTLINE_IT it = new C_OUTLINE_IT(list);
        it.AddToEnd(Rect(0, 0, 20, 20));
        it.AddToEnd(Rect(5, 5, 7, 7));
        C_BLOB_LIST good = new C_BLOB_LIST();
        C_BLOB.ConstructBlobsFromOutlines(false, list, new C_BLOB_IT(good), null);
        WERD word = new WERD(good, 0, "x");
        word.CleanNoise(5.0f);
        Assert.Equal(1, word.cblob_list().Length());
        Assert.Equal(1, word.rej_cblob_list().Length());
        System.Collections.Generic.List<C_OUTLINE> noise = new System.Collections.Generic.List<C_OUTLINE>();
        word.GetNoiseOutlines(noise);
        Assert.Single(noise);
        Assert.True(word.rej_cblob_list().Empty());
        bool fuzzy = true;
        System.Runtime.CompilerServices.StrongBox<bool> box = new System.Runtime.CompilerServices.StrongBox<bool>(fuzzy);
        bool atStart = word.AddSelectedOutlines(new[] { true }, new C_BLOB?[] { null }, new C_OUTLINE?[] { noise[0] }, box);
        // The outline is inside the only blob, to its right: appended at the end.
        Assert.False(atStart);
        Assert.True(box.Value);
        Assert.Equal(2, word.cblob_list().Length());
    }

    [Fact]
    public void RowKeepsItsWordsInOrderAndSetsLineFlags()
    {
        WERD w1 = Word("one", Blob(30, 0, 40, 10));
        WERD w2 = Word("two", Blob(0, 0, 10, 10));
        WERD w3 = Word("three", Blob(15, 0, 25, 10));
        ROW row = new ROW(1, new[] { 0, 100 }, new[] { 0.0, 0.5, 4.0 }, 8.0f, 3.0f, -2.0f, 1, 6);
        WERD_IT it = new WERD_IT(row.word_list());
        it.AddToEnd(w1);
        it.AddToEnd(w2);
        it.AddToEnd(w3);
        row.recalc_bounding_box();
        Assert.Equal(new TBOX(0, 0, 40, 10), row.bounding_box());
        WERD first = row.word_list().First()!;
        Assert.Same(w2, first);
        Assert.True(first.flag(WERD_FLAGS.W_BOL));
        Assert.False(first.flag(WERD_FLAGS.W_EOL));
        Assert.True(w1.flag(WERD_FLAGS.W_EOL));
        Assert.Equal(4.5f, row.base_line(1.0f));
        row.move(new ICOORD(10, 5));
        Assert.Equal(new TBOX(10, 5, 50, 15), row.bounding_box());
        // The line y = 0.5 x + 4 shifted by (10, 5) is y = 0.5 (x - 10) + 4 + 5.
        Assert.Equal(14.0f, row.base_line(20.0f));
        Assert.Equal(8.0f, row.x_height());
        Assert.Equal(6, row.space());
        Assert.Equal(1, row.kern());
    }

    [Fact]
    public void RowFromTextordRowCopiesTheLineStatistics()
    {
        TO_ROW to_row = new TO_ROW();
        to_row.xheight = 12.5f;
        to_row.body_size = 20.0f;
        to_row.ascrise = 6.5f;
        to_row.descdrop = -4.0f;
        to_row.baseline = new QSPLINE(1, new[] { 0, 100 }, new[] { 0.0, 0.5, 4.0 });
        ROW row = new ROW(to_row, 3, 11);
        Assert.Equal(3, row.kern());
        Assert.Equal(11, row.space());
        Assert.Equal(12.5f, row.x_height());
        Assert.Equal(20.0f, row.body_size());
        Assert.Equal(6.5f, row.ascenders());
        Assert.Equal(-4.0f, row.descenders());
        Assert.Equal(24.0f, row.base_line(40.0f));
        Assert.Null(row.para());
        Assert.False(row.has_drop_cap());
        Assert.Equal(0, row.lmargin());
        Assert.Equal(0, row.rmargin());
        Assert.True(row.word_list().Empty());
        // The spline is copied, not shared.
        to_row.baseline.move(new ICOORD(10, 10));
        Assert.Equal(24.0f, row.base_line(40.0f));
    }

    [Fact]
    public void BlockConstructorMakesARectangleAndCompressStacksTheRows()
    {
        BLOCK block = new BLOCK("page", true, 2, 9, 0, 0, 100, 100);
        Assert.Equal("page", block.name());
        Assert.Equal(-1, block.font());
        Assert.Equal(2.0f, block.cell_over_xheight());
        // The PDBLK constructor and the BLOCK constructor both add the default box: four points.
        Assert.Equal(4, block.pdblk.leftside.Length());
        Assert.Equal(new TBOX(0, 0, 100, 100), block.pdblk.bounding_box());
        for (int i = 0; i < 3; ++i)
        {
            ROW row = new ROW(1, new[] { 0, 100 }, new[] { 0.0, 0.0, 10.0 }, 8.0f, 3.0f, -2.0f, 1, 6);
            WERD word = Word("w" + i, Blob(10, 10 + 30 * i, 30, 20 + 30 * i));
            new WERD_IT(row.word_list()).AddToEnd(word);
            row.recalc_bounding_box();
            new ROW_IT(block.row_list()).AddToEnd(row);
        }
        block.sort_rows();
        // Decreasing top order: the row at y 70..80 first.
        Assert.Equal(80, block.row_list().First()!.bounding_box().top());
        block.compress();
        Assert.Equal(0, block.pdblk.box.left());
        Assert.Equal(2, block.pdblk.rightside.Length());
        BLOCK copy = new BLOCK();
        copy.operator_assign(block);
        Assert.Equal("page", copy.name());
        Assert.True(copy.row_list().Empty());
        Assert.Equal(block.pdblk.box, copy.pdblk.box);
    }

    [Fact]
    public void RefreshWordBlobsReplacesBlobsOfTextBlocksOnly()
    {
        BLOCK block = new BLOCK("text", true, 2, 9, 0, 0, 100, 100);
        block.pdblk.set_poly_block(new POLY_BLOCK(new TBOX(0, 0, 100, 100), PolyBlockType.PT_FLOWING_TEXT));
        ROW row = new ROW(1, new[] { 0, 100 }, new[] { 0.0, 0.0, 10.0 }, 8.0f, 3.0f, -2.0f, 1, 6);
        new WERD_IT(row.word_list()).AddToEnd(Word("w", Blob(10, 10, 30, 20)));
        row.recalc_bounding_box();
        new ROW_IT(block.row_list()).AddToEnd(row);
        BLOCK_LIST blocks = new BLOCK_LIST();
        new BLOCK_IT(blocks).AddToEnd(block);

        C_BLOB_LIST fresh = new C_BLOB_LIST();
        C_BLOB_IT fit = new C_BLOB_IT(fresh);
        fit.AddToEnd(Blob(11, 11, 19, 19));
        fit.AddToEnd(Blob(21, 11, 29, 19));
        fit.AddToEnd(Blob(60, 60, 70, 70));
        C_BLOB_LIST notFound = new C_BLOB_LIST();
        OcrBlock.RefreshWordBlobsFromNewBlobs(blocks, fresh, notFound);
        WERD word = row.word_list().First()!;
        Assert.Equal(2, word.cblob_list().Length());
        Assert.Equal(1, fresh.Length());
        Assert.True(notFound.Empty());

        C_BLOB_LIST all = new C_BLOB_LIST();
        OcrBlock.ExtractBlobsFromSegmentation(blocks, all);
        Assert.Equal(2, all.Length());
        Assert.True(word.cblob_list().Empty());
    }

    // A word without a matching new blob keeps its blobs when the list of not found blobs is null (as upstream
    // passes nullptr), and loses them to the list when one is passed (the blobs are appended to it).
    [Fact]
    public void RefreshWordBlobsWithoutAMatchKeepsTheBlobsWhenNoListIsGiven()
    {
        foreach (bool withList in new[] { false, true })
        {
            BLOCK block = new BLOCK("text", true, 2, 9, 0, 0, 100, 100);
            ROW row = new ROW(1, new[] { 0, 100 }, new[] { 0.0, 0.0, 10.0 }, 8.0f, 3.0f, -2.0f, 1, 6);
            new WERD_IT(row.word_list()).AddToEnd(Word("w", Blob(10, 10, 30, 20)));
            row.recalc_bounding_box();
            new ROW_IT(block.row_list()).AddToEnd(row);
            BLOCK_LIST blocks = new BLOCK_LIST();
            new BLOCK_IT(blocks).AddToEnd(block);

            C_BLOB_LIST fresh = new C_BLOB_LIST();
            new C_BLOB_IT(fresh).AddToEnd(Blob(60, 60, 70, 70));
            C_BLOB_LIST notFound = new C_BLOB_LIST();
            OcrBlock.RefreshWordBlobsFromNewBlobs(blocks, fresh, withList ? notFound : null);
            WERD word = row.word_list().First()!;
            Assert.Equal(withList ? 0 : 1, word.cblob_list().Length());
            Assert.Equal(withList ? 1 : 0, notFound.Length());
        }
    }

    [Fact]
    public void ParagraphModelMovesTheSmallerIndentIntoTheMargin()
    {
        ParagraphModel model = new ParagraphModel(ParagraphJustification.JUSTIFICATION_LEFT, 3, 10, 2, 1);
        Assert.Equal(5, model.margin());
        Assert.Equal(8, model.first_indent());
        Assert.Equal(0, model.body_indent());
        Assert.Equal(1, model.tolerance());
        Assert.False(model.is_flush());
        // First line: margin + first indent = 13; body line: 5.
        Assert.True(model.ValidFirstLine(10, 3, 0, 0));
        Assert.True(model.ValidFirstLine(10, 4, 0, 0));
        Assert.False(model.ValidFirstLine(10, 5, 0, 0));
        Assert.True(model.ValidBodyLine(5, 1, 0, 0));
        Assert.False(model.ValidBodyLine(5, 3, 0, 0));
        ParagraphModel centered = new ParagraphModel(ParagraphJustification.JUSTIFICATION_CENTER, 0, 0, 0, 2);
        Assert.True(centered.ValidFirstLine(0, 10, 13, 0));
        Assert.False(centered.ValidFirstLine(0, 10, 15, 0));
        Assert.True(centered.Comparable(new ParagraphModel(ParagraphJustification.JUSTIFICATION_CENTER, 9, 9, 9, 9)));
        Assert.False(centered.Comparable(model));
        Assert.False(new ParagraphModel().ValidBodyLine(0, 0, 0, 0));
        PARA para = new PARA();
        Assert.Null(para.model);
        Assert.False(para.is_list_item);
    }

    [Fact]
    public void SplineEvaluatesTheQuadraticOfItsSegment()
    {
        QSPLINE spline = new QSPLINE(2, new[] { 0, 10, 20 }, new[] { 1.0, 0.0, 0.0, 0.0, 0.0, 7.0 });
        Assert.Equal(4.0, spline.y(2.0));
        Assert.Equal(7.0, spline.y(15.0));
        Assert.Equal(7.0 - 100.0, spline.step(5.0, 15.0), 3);
        spline.move(new ICOORD(10, 3));
        Assert.Equal(7.0 + 3.0, spline.y(25.0));
    }

    // Returns the value at x of a spline for points whose last segment starts after the last point.
    // The segment boundaries and the points are those of upstream unittest/quspline_test.cc (OSS-Fuzz
    // issue 591595917). The arrays with the points have one more element than there are points.
    private static double LastSegmentY(int unused, double x)
    {
        int[] xstarts = { -310, -279, -246, -237, -208, -155, -113, -70, -21, -21 };
        int[] xpts = { -309, -251, -242, -234, -184, -128, -100, -61, -22, -22, unused };
        int[] ypts = { -159, -156, -159, -156, -159, -155, -159, -155, -143, -155, unused };
        QSPLINE spline = new QSPLINE(xstarts, 9, xpts, ypts, 10, 2);
        return spline.y(x);
    }

    // Upstream fix de9252bb. The constructor read the element after the last point for a segment
    // which starts after the last point (the managed code threw IndexOutOfRangeException when the
    // arrays had no more elements). In the fixed code such a segment has no points, so its fit gets
    // the coefficients 0, like a segment before the first point. The last point has x = -22, so the
    // segment starting at -21 gets no point and no interpolated boundary point: y is 0 there.
    [Fact]
    public void SplineSegmentAfterLastPointHasZeroCoefficients()
    {
        Assert.Equal(LastSegmentY(1000, -21), LastSegmentY(-1000, -21));
        Assert.Equal(LastSegmentY(1000, -22), LastSegmentY(-1000, -22));
        Assert.Equal(0.0, LastSegmentY(1000, -21));

        // Arrays with exactly point_count elements must work as well.
        int[] xstarts = { -310, -279, -246, -237, -208, -155, -113, -70, -21, -21 };
        int[] xpts = { -309, -251, -242, -234, -184, -128, -100, -61, -22, -22 };
        int[] ypts = { -159, -156, -159, -156, -159, -155, -159, -155, -143, -155 };
        QSPLINE spline = new QSPLINE(xstarts, 9, xpts, ypts, 10, 2);
        Assert.Equal(0.0, spline.y(-21));
    }
}
