// A [Fact] that runs only when the real page layout (Tesseract::SegmentPage) works. While one of the layout stages that
// are not ported yet (compute_fixed_pitch M3.11) throws NotImplementedException, the test is
// skipped with a clear message; when those stages land the probe passes and the test runs by itself.
using System;
using System.Collections.Generic;
using Leptonica;
using Tesseract.CCMain;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>;
using Image = Tesseract.CCStruct.Image;
using TessEngine = Tesseract.CCMain.Tesseract;

namespace Tesseract.Tests.Api;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class RealPageLayoutFactAttribute : FactAttribute
{
    public RealPageLayoutFactAttribute()
    {
        string? reason = RealPageLayoutProbe.SkipReason;
        if (reason != null)
        {
            Skip = reason;
        }
    }
}

internal static class RealPageLayoutProbe
{
    // The reason to skip, or null when the real SegmentPage works for a PSM 13 line image.
    internal static readonly string? SkipReason = Probe();

    // The layout of PSM 13 (one word), PSM 7 and PSM 6 (words made by make_words, which needs compute_fixed_pitch,
    // M3.11) must all work: the tests that use the real layout run variants of those modes.
    private static string? Probe()
    {
        foreach (PageSegMode mode in new[] { PageSegMode.PSM_RAW_LINE, PageSegMode.PSM_SINGLE_LINE, PageSegMode.PSM_SINGLE_BLOCK })
        {
            string? reason = Probe(mode);
            if (reason != null)
            {
                return reason;
            }
        }
        return null;
    }

    private static string? Probe(PageSegMode mode)
    {
        try
        {
            // A binary line image with a few blobs, as PSM 13 sees it after the thresholding.
            Pix pix = Pix.Create(240, 48, 1);
            for (int x = 20; x < 220; x += 24)
            {
                for (int y = 12; y < 36; ++y)
                {
                    for (int dx = 0; dx < 12; ++dx)
                    {
                        pix.SetPixel(x + dx, y, 1);
                    }
                }
            }
            pix.XRes = 300;
            pix.YRes = 300;
            var tess = new TessEngine(new LstmParams());
            tess.tessedit_pageseg_mode.SetValue((int)mode);
            tess.pix_binary_ = new Image(pix);
            tess.set_source_resolution(300);
            tess.PrepareForPageseg();
            var blocks = new BLOCK_LIST();
            tess.SegmentPage(string.Empty, blocks, null, null);
            return null;
        }
        catch (NotImplementedException e)
        {
            return "The real page layout is not complete yet (" + e.Message + "); this test runs when the stages are ported.";
        }
        catch (Exception)
        {
            // Any other failure is not a missing stage: let the test run and report it.
            return null;
        }
    }
}
