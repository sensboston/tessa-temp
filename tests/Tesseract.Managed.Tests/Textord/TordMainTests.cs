// Unit tests for the textord driver of the single block path (tordmain, textord, edgblob, bbgrid,
// pagesegmain). The differential test (TordMainDifferentialTests) compares everything with the real
// upstream code; these tests state the behavior that is easy to read: the mode predicates, the stages
// that are ported later, SegmentPage and the filters on small hand-made pages.

using System;
using System.Collections.Generic;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;
using BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>.Iterator;
using BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>;
using CCStructBase = Tesseract.CCStruct.CCStruct;
using PageSegMode = Tesseract.PageSegMode;
using PageSegModes = Tesseract.PageSegModes;
using TesseractEngine = Tesseract.CCMain.Tesseract;
using TextordClass = Tesseract.Textord.Textord;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using WERD_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.WERD>.Iterator;
using TO_BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>.Iterator;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;

namespace Tesseract.Tests.Textord;

public sealed class TordMainTests
{
    // A page of text-like shapes: rows of rings of 8 x 12 pixels (solid boxes would count as small
    // blobs, see textord_noise_area_ratio) and two small dots.
    private static Pix MakePage(int w, int h)
    {
        Pix p = Pix.Create(w, h, 1);
        for (int row = 0; row < 3; ++row)
        {
            int y0 = 10 + row * 25;
            for (int i = 0; i < 6; ++i)
            {
                int x0 = 8 + i * 14;
                FillRect(p, x0, y0, x0 + 8, y0 + 12);
                ClearRect(p, x0 + 2, y0 + 2, x0 + 6, y0 + 10);
            }
        }
        // Dots of 2x2 pixels: noise.
        FillRect(p, 3, 3, 5, 5);
        FillRect(p, 95, 60, 97, 62);
        return p;
    }

    private static void FillRect(Pix p, int x0, int y0, int x1, int y1)
    {
        for (int y = y0; y < y1; ++y)
        {
            for (int x = x0; x < x1; ++x)
            {
                p.SetPixel(x, y, 1);
            }
        }
    }

    private static void ClearRect(Pix p, int x0, int y0, int x1, int y1)
    {
        for (int y = y0; y < y1; ++y)
        {
            for (int x = x0; x < x1; ++x)
            {
                p.SetPixel(x, y, 0);
            }
        }
    }

    private static TesseractEngine MakeEngine(Pix page, string psm)
    {
        LstmParams parameters = new LstmParams();
        Assert.True(parameters.SetVariable("tessedit_pageseg_mode", psm));
        TesseractEngine tess = new TesseractEngine(parameters);
        tess.pix_binary_ = new Image(page);
        return tess;
    }

    [Fact]
    public void PageSegModePredicatesFollowPublicTypes()
    {
        // Per mode 0..13: OSD_ENABLED, ORIENTATION_ENABLED, COL_FIND_ENABLED, SPARSE, BLOCK_FIND_ENABLED,
        // LINE_FIND_ENABLED, WORD_FIND_ENABLED, as publictypes.h defines them.
        string[] expected =
        {
            "1100000", "1110111", "0110111", "0110111", "0000111", "0000011", "0000011",
            "0000001", "0000000", "0000000", "0000000", "0001001", "1101001", "0000000",
        };
        Assert.Equal(14, expected.Length);
        for (int m = 0; m < 14; ++m)
        {
            PageSegMode mode = (PageSegMode)m;
            string got = (PageSegModes.PSM_OSD_ENABLED(mode) ? "1" : "0") +
                         (PageSegModes.PSM_ORIENTATION_ENABLED(mode) ? "1" : "0") +
                         (PageSegModes.PSM_COL_FIND_ENABLED(mode) ? "1" : "0") +
                         (PageSegModes.PSM_SPARSE(mode) ? "1" : "0") +
                         (PageSegModes.PSM_BLOCK_FIND_ENABLED(mode) ? "1" : "0") +
                         (PageSegModes.PSM_LINE_FIND_ENABLED(mode) ? "1" : "0") +
                         (PageSegModes.PSM_WORD_FIND_ENABLED(mode) ? "1" : "0");
            Assert.Equal(expected[m], got);
        }
    }

    [Fact]
    public void FindComponentsSortsBlobsByHeight()
    {
        Pix page = MakePage(120, 90);
        TextordClass tx = new TextordClass(new CCStructBase(new LstmParams()));
        BLOCK_LIST blocks = new BLOCK_LIST();
        new BLOCK_IT(blocks).AddToEnd(new BLOCK("", true, 0, 0, 0, 0, 120, 90));
        TO_BLOCK_LIST tbs = new TO_BLOCK_LIST();
        tx.find_components(new Image(page), blocks, tbs);
        Assert.Equal(1, tbs.Length());
        TO_BLOCK tb = tbs.First()!;
        // The 18 rings of 12 pixels are the good blobs, the two dots are noise (height < 7).
        Assert.Equal(18, tb.blobs.Length());
        Assert.Equal(2, tb.noise_blobs.Length());
        Assert.Empty(ToList(tb.small_blobs));
        Assert.Empty(ToList(tb.large_blobs));
        // The block gives up its blobs.
        Assert.True(blocks.First()!.blob_list().Empty());
        // line_size is 1.25 times the typical height (12), line_spacing is that estimate of the height
        // times 1.25 / 0.5, and the blobs of a row may be 1.3 times line_size high.
        Assert.InRange(tb.line_size, 15.0f, 16.25f);
        Assert.Equal(tb.line_size / 1.25f * 2.5f, tb.line_spacing, 2);
        Assert.Equal(tb.line_size * 1.3f, tb.max_blob_size, 2);
        // A solid box has a stroke width that SetBlobStrokeWidth could measure, or zero.
        BLOBNBOX_IT it = new BLOBNBOX_IT(tb.blobs);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            Assert.True(it.Data().horz_stroke_width() >= 0.0f);
        }
    }

    private static List<BLOBNBOX> ToList(BLOBNBOX_LIST list)
    {
        List<BLOBNBOX> v = new List<BLOBNBOX>();
        BLOBNBOX_IT it = new BLOBNBOX_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            v.Add(it.Data());
        }
        return v;
    }

    [Fact]
    public void FindComponentsSkipsImageBlocks()
    {
        Pix page = MakePage(120, 90);
        TextordClass tx = new TextordClass(new CCStructBase(new LstmParams()));
        BLOCK_LIST blocks = new BLOCK_LIST();
        BLOCK block = new BLOCK("", true, 0, 0, 0, 0, 120, 90);
        block.pdblk.set_poly_block(new POLY_BLOCK(new TBOX(0, 0, 120, 90), PolyBlockType.PT_FLOWING_IMAGE));
        new BLOCK_IT(blocks).AddToEnd(block);
        TO_BLOCK_LIST tbs = new TO_BLOCK_LIST();
        tx.find_components(new Image(page), blocks, tbs);
        TO_BLOCK tb = tbs.First()!;
        Assert.True(tb.blobs.Empty());
        Assert.True(tb.noise_blobs.Empty());
        // No blobs: the size estimate is 0, which becomes 1.
        Assert.Equal(1.25f, tb.line_size);
    }

    [Fact]
    public void FindComponentsIgnoresImagesThatAreTooLarge()
    {
        TextordClass tx = new TextordClass(new CCStructBase(new LstmParams()));
        BLOCK_LIST blocks = new BLOCK_LIST();
        new BLOCK_IT(blocks).AddToEnd(new BLOCK("", true, 0, 0, 0, 0, 100, 3));
        TO_BLOCK_LIST tbs = new TO_BLOCK_LIST();
        string? message = null;
        TessLog.Sink = m => message = m;
        try
        {
            tx.find_components(new Image(Pix.Create(32768, 3, 1)), blocks, tbs);
        }
        finally
        {
            TessLog.Sink = null;
        }
        Assert.True(tbs.Empty());
        Assert.Equal("Input image too large! (32768, 3)\n", message);
    }

    [Theory]
    [InlineData(5, "")]
    [InlineData(6, "fixed_pitch_words")]
    [InlineData(7, "")]
    [InlineData(8, "")]
    [InlineData(10, "")]
    [InlineData(13, "")]
    public void SegmentPageStopsAtTheFirstStageThatIsPortedLater(int psm, string stage)
    {
        Pix page = MakePage(120, 90);
        TesseractEngine tess = MakeEngine(page, psm.ToString());
        BLOCK_LIST blocks = new BLOCK_LIST();
        if (stage.Length == 0)
        {
            // PSM 5, 7, 8, 10 and 13 reach the end (PSM 8, 10 and 13 make a single word; PSM 5 and 7 take the
            // proportional path of make_words).
            tess.SegmentPage(null, blocks, null, null);
        }
        else
        {
            NotImplementedException ex = Assert.Throws<NotImplementedException>(
                () => tess.SegmentPage(null, blocks, null, null));
            Assert.StartsWith(stage + " ", ex.Message);
        }
        if (psm == 7)
        {
            // The page is empty: CleanupSingleRowResult of a single line page drops the block without rows.
            Assert.Equal(0, blocks.Length());
            return;
        }
        // One block over the whole image was made, and the page was thresholded into one TO_BLOCK.
        Assert.Equal(1, blocks.Length());
        BLOCK block = blocks.First()!;
        TBOX box = block.pdblk.bounding_box();
        if (psm == 5)
        {
            // Vertical text: the block was rotated a quarter turn anticlockwise.
            Assert.Equal(-90, box.left());
            Assert.Equal(0, box.bottom());
            Assert.Equal(0, box.right());
            Assert.Equal(120, box.top());
            Assert.Equal(-1.0f, block.re_rotation().y());
        }
        else
        {
            Assert.Equal(0, box.left());
            Assert.Equal(0, box.bottom());
            Assert.Equal(120, box.right());
            Assert.Equal(90, box.top());
        }
        Assert.False(block.right_to_left());
        Assert.Equal(1.0f, tess.deskew_.x());
        Assert.Equal(0.0f, tess.reskew_.y());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(11)]
    [InlineData(12)]
    public void SegmentPageHasNoAutoPath(int psm)
    {
        Pix page = MakePage(120, 90);
        TesseractEngine tess = MakeEngine(page, psm.ToString());
        NotImplementedException ex = Assert.Throws<NotImplementedException>(
            () => tess.SegmentPage(null, new BLOCK_LIST(), null, null));
        Assert.StartsWith("AutoPageSeg", ex.Message);
    }

    [Fact]
    public void SegmentPageTakesTheDirectionFromTheEngine()
    {
        Pix page = MakePage(120, 90);
        TesseractEngine tess = MakeEngine(page, "6");
        tess.set_right_to_left(true);
        BLOCK_LIST blocks = new BLOCK_LIST();
        Assert.Throws<NotImplementedException>(() => tess.SegmentPage(null, blocks, null, null));
        Assert.True(blocks.First()!.right_to_left());
    }

    [Fact]
    public void SegmentPageCircleWordRemovesTheEnclosingCircle()
    {
        // A ring with two boxes inside: the ring goes away (the erosions of RemoveEnclosingCircle
        // count the components that the image has without it), the boxes stay.
        Pix page = Pix.Create(80, 80, 1);
        for (int y = 0; y < 80; ++y)
        {
            for (int x = 0; x < 80; ++x)
            {
                int d2 = (x - 40) * (x - 40) + (y - 40) * (y - 40);
                if (d2 >= 33 * 33 && d2 <= 36 * 36)
                {
                    page.SetPixel(x, y, 1);
                }
            }
        }
        FillRect(page, 30, 34, 36, 46);
        FillRect(page, 44, 34, 50, 46);
        TesseractEngine tess = MakeEngine(page, "9");
        Image before = tess.pix_binary_!;
        Image? cleaned = TesseractEngine.RemoveEnclosingCircle(before);
        Assert.NotNull(cleaned);
        Assert.Equal(80, cleaned!.Pix!.Width);
        // The ring (at x = 40 - 35) is gone, the boxes are still there.
        cleaned.Pix.GetPixel(5, 40, out uint ring);
        Assert.Equal(0u, ring);
        cleaned.Pix.GetPixel(32, 40, out uint box);
        Assert.Equal(1u, box);
        // SegmentPage replaces its image by the cleaned one.
        // (PSM 9 makes a single word, a stage that is ported, so the page layout runs to its end.)
        tess.SegmentPage(null, new BLOCK_LIST(), null, null);
        Assert.NotSame(before, tess.pix_binary_);
    }

    [Fact]
    public void SegmentPageStopsOnAZoneFile()
    {
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tess_uzn_" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        try
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "page.uzn"), "0 0 10 10 Text\n");
            TesseractEngine tess = MakeEngine(MakePage(120, 90), "6");
            NotImplementedException ex = Assert.Throws<NotImplementedException>(
                () => tess.SegmentPage(System.IO.Path.Combine(dir, "page.tif"), new BLOCK_LIST(), null, null));
            Assert.StartsWith("read_unlv_file", ex.Message);
            // No zone file next to the image: the page is segmented as usual.
            BLOCK_LIST blocks = new BLOCK_LIST();
            ex = Assert.Throws<NotImplementedException>(
                () => tess.SegmentPage(System.IO.Path.Combine(dir, "other.tif"), blocks, null, null));
            Assert.StartsWith("fixed_pitch_words", ex.Message);
        }
        finally
        {
            System.IO.Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void TweakRowBaselineSnapsToBlobBottoms()
    {
        // A flat baseline at y = 10 over x = 0..100 and a word with one blob whose bottom is at 12.
        ROW row = new ROW(1, new[] { 0, 100 }, new[] { 0.0, 0.0, 10.0 }, 20.0f, 5.0f, 5.0f, 1, 2);
        C_BLOB_LIST blobs = new C_BLOB_LIST();
        new C_BLOB_IT(blobs).AddToEnd(C_BLOB.FakeBlob(new TBOX(20, 12, 30, 40)));
        new WERD_IT(row.word_list()).AddToEnd(new WERD(blobs, 0, null));
        TextordClass.tweak_row_baseline(row, 0.3, 0.2);
        // The blob is close to the baseline (2 / 20 < 0.3) and tall enough (28 / 20 > 0.2): the
        // spline follows its bottom up to its right edge and the old baseline after it.
        Assert.Equal(2, row.baseline.segments);
        Assert.Equal(new[] { 0, 31, 100 }, row.baseline.xcoords);
        Assert.Equal(12.0f, row.baseline.quadratics![0].c);
        Assert.Equal(10.0f, row.baseline.quadratics[1].c);
    }

    // A baseline far from the blob is kept.
    [Fact]
    public void TweakRowBaselineKeepsFarBaselines()
    {
        ROW row = new ROW(1, new[] { 0, 100 }, new[] { 0.0, 0.0, 10.0 }, 20.0f, 5.0f, 5.0f, 1, 2);
        C_BLOB_LIST blobs = new C_BLOB_LIST();
        new C_BLOB_IT(blobs).AddToEnd(C_BLOB.FakeBlob(new TBOX(20, 30, 30, 60)));
        new WERD_IT(row.word_list()).AddToEnd(new WERD(blobs, 0, null));
        TextordClass.tweak_row_baseline(row, 0.3, 0.2);
        Assert.Equal(1, row.baseline.segments);
        Assert.Equal(new[] { 0, 100 }, row.baseline.xcoords);
        Assert.Equal(10.0f, row.baseline.quadratics![0].c);
    }

    // The textord parameters have the names and defaults of upstream.
    [Fact]
    public void TextordParametersHaveUpstreamDefaults()
    {
        TextordClass tx = new TextordClass(new CCStructBase(new LstmParams()));
        Assert.Equal(7, tx.textord_max_noise_size.Value);
        Assert.Equal(0.7, tx.textord_noise_area_ratio.Value);
        Assert.Equal(0.75, tx.textord_initialx_ile.Value);
        Assert.Equal(0.90, tx.textord_initialasc_ile.Value);
        Assert.Equal(10, tx.textord_noise_sizefraction.Value);
        Assert.Equal(16, tx.textord_noise_translimit.Value);
        Assert.Equal(1.0 / 64, tx.textord_noise_hfract.Value);
        Assert.Equal(0.0, tx.textord_blshift_maxshift.Value);
        Assert.Equal(9.99, tx.textord_blshift_xfraction.Value);
        Assert.True(tx.textord_noise_rejrows.Value);
        Assert.True(tx.textord_noise_rejwords.Value);
        Assert.False(tx.textord_no_rejects.Value);
        Assert.Equal(0.83, tx.tosp_gap_factor.Value);
        Assert.Equal(3.5, tx.tosp_ignore_very_big_gaps.Value);
        Assert.True(tx.tosp_only_use_prop_rows.Value);
        Assert.Equal(40, tx.tosp_few_samples.Value);
        Assert.Equal(1.25, CCStructBase.kDescenderFraction + CCStructBase.kXHeightFraction +
                           2 * CCStructBase.kAscenderFraction);
        Assert.Equal(2.0 / 3.0, CCStructBase.kXHeightCapRatio);
    }
}
