// The minimal TessBaseAPI for PSM 13 that the iterator tests use (M2.11). It is the driver of
// TessClassReferenceTests (RawLineApi: Init, SetPageSegMode, SetImage, Threshold, FindLines, Recognize for a line
// image) with the numbers that GetIterator needs (the scale, the scaled resolution and the rectangle of the
// thresholder) and GetIterator itself. M2.12 replaces it with the TessBaseApi.
//
// The page layout of PSM 13 is made by TextordPage, whose stages BaselineDetect (M3.10) and make_single_word
// (M3.13) are not ported yet: until they are, SegmentPage catches the NotImplementedException of the real
// SegmentPage and makes the same blocks from the stages that exist (find_components, make_single_row, a row with the
// baseline spline and the numbers that the native reference gives the row, one word with all the blobs as
// make_single_word makes it, cleanup_blocks, TransferDiacriticsToBlockGroups, compute_row_margins). When the real
// stages are ported the real SegmentPage runs and the substitute is not used.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Leptonica;
using Tesseract.CCMain;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;
using BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>.Iterator;
using BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using Image = Tesseract.CCStruct.Image;
using ROW_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ROW>.Iterator;
using TO_BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>.Iterator;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;
using TO_ROW_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>.Iterator;
using TessEngine = Tesseract.CCMain.Tesseract;
using WERD_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.WERD>.Iterator;

namespace Tesseract.Tests.CCMain;

internal sealed class IteratorsTestApi
{
    private const int kMinCredibleResolution = 70;
    private const int kMaxCredibleResolution = 2400;

    internal readonly LstmParams Params = new LstmParams();
    internal readonly TessEngine Tess;
    private ImageThresholder? thresholder_;
    internal BLOCK_LIST BlockList = new BLOCK_LIST();
    internal PAGE_RES? PageRes;
    internal bool RealSegmentation;

    // TessBaseAPI::rect_left_, rect_top_, rect_width_, rect_height_ (set by Threshold).
    internal int rect_left_;
    internal int rect_top_;
    internal int rect_width_;
    internal int rect_height_;

    // The ROW rows of the native reference of the run (see the header). Empty when the real SegmentPage runs.
    internal List<string> ExpectedRows = new List<string>();

    // The reference splits the Shirorekha of Devanagari for the page layout (ShiroRekhaSplitter), which the port
    // does not have: its real layout differs from the reference for such runs (for example the descenders of the
    // row, which decide how PAGE_RES merges words). For them the substitute layout, with the numbers of the rows
    // from the reference, is used even though the real stages are ported.
    internal bool UseSubstituteLayout;

    internal IteratorsTestApi()
    {
        Tess = new TessEngine(Params);
    }

    // TessBaseAPI::Init(datapath, language, OEM_LSTM_ONLY, nullptr, 0, vars, false) and SIMDDetect::Update() as
    // tesseract.cpp calls it after Init. The variables are dotproduct=generic and the extra ones.
    internal int Init(string datapath, string language, IReadOnlyList<(string Name, string Value)>? extra = null)
    {
        var names = new List<string> { "dotproduct" };
        var values = new List<string> { "generic" };
        if (extra != null)
        {
            foreach ((string name, string value) in extra)
            {
                names.Add(name);
                values.Add(value);
            }
        }
        var mgr = new TessdataManager();
        int rc = Tess.init_tesseract(datapath, string.Empty, language, OcrEngineMode.OEM_LSTM_ONLY, null,
                                     names.ToArray(), values.ToArray(), false, mgr);
        Params.UpdateDotProduct();
        return rc == 0 ? 0 : -1;
    }

    // Sets the Devanagari split strategies of the engine and its sub-languages to NO_SPLIT (the real splitter is
    // M3.14). Returns true if a strategy was set.
    internal bool DisableDevanagariSplit()
    {
        bool any = false;
        var engines = new List<TessEngine> { Tess };
        engines.AddRange(Tess.sub_langs_);
        foreach (TessEngine t in engines)
        {
            if (t.pageseg_devanagari_split_strategy.Value != 0 || t.ocr_devanagari_split_strategy.Value != 0)
            {
                t.pageseg_devanagari_split_strategy.SetValue(0);
                t.ocr_devanagari_split_strategy.SetValue(0);
                any = true;
            }
        }
        return any;
    }

    // TessBaseAPI::SetPageSegMode.
    internal void SetPageSegMode(PageSegMode mode)
    {
        Tess.tessedit_pageseg_mode.SetValue((int)mode);
    }

    // TessBaseAPI::SetImage(Pix *). The alpha channel branch of PNG input is not needed for the corpus.
    internal void SetImage(Pix pix)
    {
        thresholder_ = new ImageThresholder(Params);
        thresholder_.SetImage(pix);
        Tess.set_pix_original(new Image(thresholder_.GetPixRect()));
    }

    // TessBaseAPI::Threshold (the Otsu path, thresholding_method 0).
    private bool Threshold(out Pix? pix)
    {
        pix = null;
        thresholder_!.GetImageSizes(out rect_left_, out rect_top_, out rect_width_, out rect_height_, out _, out _);
        if (rect_width_ <= 0 || rect_height_ <= 0)
        {
            return false;
        }
        // Zero resolution messes up the algorithms, so make sure it is credible.
        int user_dpi = 0;
        Params.GetIntVariable("user_defined_dpi", out user_dpi);
        int y_res = thresholder_.GetScaledYResolution();
        if (user_dpi != 0)
        {
            thresholder_.SetSourceYResolution(user_dpi);
        }
        else if (y_res < kMinCredibleResolution || y_res > kMaxCredibleResolution)
        {
            thresholder_.SetSourceYResolution(kMinCredibleResolution);
        }
        Xunit.Assert.Equal(0, Params.MemberParams.IntParams.First(p => p.NameStr() == "thresholding_method").Value);
        if (!thresholder_.ThresholdToPix(out pix))
        {
            return false;
        }
        if (!thresholder_.IsBinary())
        {
            Tess.set_pix_thresholds(new Image(thresholder_.GetPixRectThresholds()));
            Tess.set_pix_grey(new Image(thresholder_.GetPixRectGrey()));
        }
        else
        {
            Tess.set_pix_thresholds(null);
            Tess.set_pix_grey(null);
        }
        // Set the internal resolution that is used for layout parameters from the estimated resolution.
        int estimated_res = Math.Clamp(thresholder_.GetScaledEstimatedResolution(), kMinCredibleResolution,
                                       kMaxCredibleResolution);
        Tess.set_source_resolution(estimated_res);
        return true;
    }

    // TessBaseAPI::FindLines.
    private int FindLines()
    {
        if (thresholder_ == null || thresholder_.IsEmpty())
        {
            return -1;
        }
        if (!BlockList.Empty())
        {
            return 0;
        }
        if (Tess.pix_binary() == null)
        {
            if (!Threshold(out Pix? binary))
            {
                return -1;
            }
            Tess.ClearPixBinary();
            Tess.pix_binary_ = new Image(binary);
        }

        Tess.PrepareForPageseg();

        if (SegmentPage() < 0)
        {
            return -1;
        }

        // If Devanagari is being recognized, we use different images for page seg and for OCR.
        Tess.PrepareForTessOCR(BlockList);
        return 0;
    }

    // Tesseract::SegmentPage, and for the stages that are not ported yet (see the header) the same blocks from the
    // stages that are.
    private int SegmentPage()
    {
        if (UseSubstituteLayout)
        {
            BlockList = new BLOCK_LIST();
            return SubstituteSegmentPage();
        }
        try
        {
            int rc = Tess.SegmentPage(string.Empty, BlockList, null, null);
            RealSegmentation = true;
            return rc;
        }
        catch (NotImplementedException e) when (e.Message.Contains("M3.10") || e.Message.Contains("M3.13"))
        {
            BlockList = new BLOCK_LIST();
            return SubstituteSegmentPage();
        }
    }

    private int SubstituteSegmentPage() => LineLayoutStandIn.Substitute(Tess, BlockList, ExpectedRows);

    // TessBaseAPI::Recognize, the part that PSM 13 takes.
    internal int Recognize()
    {
        if (Tess.unicharset.size() <= 3)
        {
            return -1;
        }
        Tess.set_auto_columns_used(0);
        if (FindLines() != 0)
        {
            return -1;
        }
        if (BlockList.Empty())
        {
            PageRes = new PAGE_RES(false, BlockList, Tess.prev_word_best_choice_);
            return 0; // Empty page.
        }

        Tess.SetBlackAndWhitelist();
        PageRes = new PAGE_RES(Tess.AnyLSTMLang(), BlockList, Tess.prev_word_best_choice_);

        // Now run the main recognition. (DetectParagraphs(true) follows upstream: paragraph detection is not part
        // of this milestone and changes no WERD_RES; the rows have no PARA, see IteratorsReferenceTests.)
        return Tess.recog_all_words(PageRes, null, null, null, 0) ? 0 : -1;
    }

    // TessBaseAPI::GetIterator. A reading-order iterator to the results of Recognize.
    internal ResultIterator? GetIterator()
    {
        if (PageRes == null)
        {
            return null;
        }
        return ResultIterator.StartOfParagraph(new LTRResultIterator(
            PageRes, Tess, thresholder_!.GetScaleFactor(), thresholder_.GetScaledYResolution(), rect_left_,
            rect_top_, rect_width_, rect_height_));
    }

    // The numbers of the thresholder that GetIterator passes (for the comparison with the reference).
    internal (int Scale, int ScaledYres) ThresholderNumbers()
    {
        return (thresholder_!.GetScaleFactor(), thresholder_.GetScaledYResolution());
    }
}
