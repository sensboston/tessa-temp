// Port of Tesseract 5.5.5 src/ccmain/pagesegmain.cpp, the part that does not belong to the column
// finder: Tesseract::SegmentPage (the dispatch on the page segmentation mode and the single block
// that the non-auto modes use), RemoveEnclosingCircle, and the page layout members of the
// Tesseract class that SegmentPage reads and writes. The rest of the Tesseract class is
// ported by the tasks that need it (M2.10 and later); this file is the partial class that those
// tasks extend.
//
// Not ported yet, and why:
// - Tesseract::AutoPageSeg: the call site in SegmentPage throws NotImplementedException (M4.17,
//   with the column finder, M4.12). It runs for PSM 0-4, 11 and 12. PSM_SINGLE_COLUMN (4) has
//   PSM_BLOCK_FIND_ENABLED in 5.5.5, so it takes the auto path and not the single block path.
// - Tesseract::SetupPageSegAndDetectOrientation and AddAllScriptsConverted: they exist only for
//   AutoPageSeg (line finding, photo mask, ColumnFinder, OSD); M4.
// - read_unlv_file (ccstruct/blread.cpp): UNLV zone files are not ported (docs/ARCHITECTURE.md
//   section 5). SegmentPage keeps the file test of upstream and throws NotImplementedException
//   when a zone file exists next to the input; without one it behaves as upstream does.
// - The OSResults argument of SegmentPage (osdetect.cpp is not part of the LSTM-only build).
//
// Notes on fidelity:
// - Upstream Tesseract derives from Wordrec, Classify, CCStruct and CCUtil; the port has one class
//   (docs/ARCHITECTURE.md section 5). Only the members SegmentPage touches are here.
// - tessedit_pageseg_mode, enable_noise_removal, pageseg_devanagari_split_strategy and
//   textord_use_cjk_fp_model are member parameters of Tesseract; they are created by LstmParams
//   and found by name.
// - pix_binary_ is an Image that SegmentPage may replace (PSM_CIRCLE_WORD).

using System;
using System.IO;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;
using BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>.Iterator;
using BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>;
using CCStructBase = Tesseract.CCStruct.CCStruct;
using Image = Tesseract.CCStruct.Image;
using TextordClass = Tesseract.Textord.Textord;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;

namespace Tesseract.CCMain;

/// <summary>The engine class (ccmain/tesseractclass.h: Tesseract), as far as page segmentation needs it.</summary>
internal sealed partial class Tesseract
{
    // pagesegmain.cpp: kMaxCircleErosions. Max erosions to perform in removing an enclosing circle.
    private const int kMaxCircleErosions = 8;

    // tesseractclass.h: ShiroRekhaSplitter::NO_SPLIT.
    private const int NO_SPLIT = 0;

    private readonly CCStructBase ccstruct_;

    // The member parameters SegmentPage reads.
    internal readonly IntParam tessedit_pageseg_mode;
    internal readonly BoolParam enable_noise_removal;
    internal readonly IntParam pageseg_devanagari_split_strategy;
    internal readonly BoolParam textord_use_cjk_fp_model;

    // tesseractclass.h: Tesseract::pix_binary_, pix_thresholds_, pix_grey_.
    internal Image? pix_binary_;
    internal Image? pix_thresholds_;
    internal Image? pix_grey_;

    // tesseractclass.h: Tesseract::deskew_, reskew_ and gradient_.
    internal FCOORD deskew_ = new FCOORD(1.0f, 0.0f);
    internal FCOORD reskew_ = new FCOORD(1.0f, 0.0f);
    internal float gradient_;

    // tesseractclass.h: Tesseract::right_to_left_. True if the primary language uses
    // right_to_left reading order.
    private bool right_to_left_;

    // tesseractclass.h: Tesseract::textord_.
    internal readonly TextordClass textord_;

    // tesseractclass.cpp: Tesseract::Tesseract (the part that creates the objects SegmentPage
    // uses: the parameters and textord_(this)).
    internal Tesseract(LstmParams parameters)
    {
        ccstruct_ = new CCStructBase(parameters);
        ParamsVectors m = parameters.MemberParams;
        tessedit_pageseg_mode = ParamsLookup.FindInt(m, "tessedit_pageseg_mode");
        enable_noise_removal = ParamsLookup.FindBool(m, "enable_noise_removal");
        pageseg_devanagari_split_strategy = ParamsLookup.FindInt(m, "pageseg_devanagari_split_strategy");
        textord_use_cjk_fp_model = ParamsLookup.FindBool(m, "textord_use_cjk_fp_model");
        textord_ = new TextordClass(ccstruct_);
    }

    // tesseractclass.h: Tesseract::right_to_left.
    internal bool right_to_left()
    {
        return right_to_left_;
    }

    // tesseractclass.h: Tesseract::set_right_to_left (the member is set when the language is loaded).
    internal void set_right_to_left(bool value)
    {
        right_to_left_ = value;
    }

    // pagesegmain.cpp: RemoveEnclosingCircle.
    // Helper to remove an enclosing circle from an image.
    // If there isn't one, then the image will most likely get badly mangled.
    // The returned pix must be pixDestroyed after use. nullptr may be returned
    // if the image doesn't meet the trivial conditions that it uses to determine
    // success.
    internal static Image? RemoveEnclosingCircle(Image pixs)
    {
        Pix src = pixs.Pix!;
        Pix pixsi = Pix.Invert(null!, src);
        Pix pixc = Pix.CreateTemplate(src);
        pixc.SetOrClearBorder(1, 1, 1, 1, L.PIX_SET);
        Pix.SeedfillBinary(pixc, pixc, pixsi, 4);
        Pix.Invert(pixc, pixc);
        Pix pixt = Pix.And(null!, src, pixc);
        int max_count = pixt.CountConnComp(8);
        // The count has to go up before we start looking for the minimum.
        int min_count = int.MaxValue;
        Image? pixout = null;
        for (int i = 1; i < kMaxCircleErosions; i++)
        {
            Pix.ErodeBrick(pixc, pixc, 3, 3);
            pixt = Pix.And(null!, src, pixc);
            int count = pixt.CountConnComp(8);
            if (i == 1 || count > max_count)
            {
                max_count = count;
                min_count = count;
            }
            else if (count < min_count)
            {
                min_count = count;
                pixout = new Image(Pix.Copy(null!, pixt)); // Save the best.
            }
            else
            {
                break; // We have passed by the best.
            }
        }
        return pixout;
    }

    // pagesegmain.cpp: Tesseract::SegmentPage.
    // Segment the page according to the current value of tessedit_pageseg_mode.
    // pix_binary_ is used as the source image and should not be nullptr.
    // On return the blocks list owns all the constructed page layout.
    internal int SegmentPage(string? input_file, BLOCK_LIST blocks, Tesseract? osd_tess, object? osr)
    {
        if (pix_binary_?.Pix == null)
        {
            throw new TessErrorException("Tesseract.SegmentPage: ASSERT_HOST(pix_binary_ != nullptr) failed.");
        }
        int width = pix_binary_.Pix.Width;
        int height = pix_binary_.Pix.Height;
        // Get page segmentation mode.
        PageSegMode pageseg_mode = (PageSegMode)tessedit_pageseg_mode.Value;
        // If a UNLV zone file can be found, use that instead of segmentation.
        if (!PageSegModes.PSM_COL_FIND_ENABLED(pageseg_mode) && input_file != null && input_file.Length > 0)
        {
            string name = input_file;
            int lastdot = name.LastIndexOf('.');
            if (lastdot >= 0)
            {
                name = name.Substring(0, lastdot);
            }
            // read_unlv_file(name, width, height, blocks): ccstruct/blread.cpp is not ported.
            // Without a zone file it reads nothing, which is what is kept here.
            if (File.Exists(name + ".uzn"))
            {
                throw new NotImplementedException("read_unlv_file (ccstruct/blread.cpp): UNLV zone files are not ported");
            }
        }
        if (blocks.Empty())
        {
            // No UNLV file present. Work according to the PageSegMode.
            // First make a single block covering the whole image.
            BLOCK_IT block_it = new BLOCK_IT(blocks);
            BLOCK block = new BLOCK("", true, 0, 0, 0, 0, (short)width, (short)height);
            block.set_right_to_left(right_to_left());
            block_it.AddToEnd(block);
        }
        else
        {
            // UNLV file present. Use PSM_SINGLE_BLOCK.
            pageseg_mode = PageSegMode.PSM_SINGLE_BLOCK;
        }
        // The diacritic_blobs holds noise blobs that may be diacritics. They
        // are separated out on areas of the image that seem noisy and short-circuit
        // the layout process, going straight from the initial partition creation
        // right through to after word segmentation, where they are added to the
        // rej_cblobs list of the most appropriate word. From there classification
        // will determine whether they are used.
        BLOBNBOX_LIST diacritic_blobs = new BLOBNBOX_LIST();
        int auto_page_seg_ret_val = 0;
        TO_BLOCK_LIST to_blocks = new TO_BLOCK_LIST();
        if (PageSegModes.PSM_OSD_ENABLED(pageseg_mode) || PageSegModes.PSM_BLOCK_FIND_ENABLED(pageseg_mode) ||
            PageSegModes.PSM_SPARSE(pageseg_mode))
        {
            // auto_page_seg_ret_val = AutoPageSeg(pageseg_mode, blocks, &to_blocks,
            //     enable_noise_removal ? &diacritic_blobs : nullptr, osd_tess, osr);
            // if (pageseg_mode == PSM_OSD_ONLY) return auto_page_seg_ret_val;
            throw new NotImplementedException("AutoPageSeg (ccmain/pagesegmain.cpp, textord/colfind.cpp): milestone M4.17");
        }
        else
        {
            deskew_ = new FCOORD(1.0f, 0.0f);
            reskew_ = new FCOORD(1.0f, 0.0f);
            if (pageseg_mode == PageSegMode.PSM_CIRCLE_WORD)
            {
                Image? pixcleaned = RemoveEnclosingCircle(pix_binary_);
                if (pixcleaned != null)
                {
                    pix_binary_.Destroy();
                    pix_binary_ = pixcleaned;
                }
            }
        }

        if (auto_page_seg_ret_val < 0)
        {
            return -1;
        }

        if (blocks.Empty())
        {
            return 0; // AutoPageSeg found an empty page.
        }
        bool splitting = pageseg_devanagari_split_strategy != NO_SPLIT;
        bool cjk_mode = textord_use_cjk_fp_model;

        textord_.TextordPage(pageseg_mode, reskew_, width, height, pix_binary_, pix_thresholds_,
                             pix_grey_, splitting || cjk_mode, diacritic_blobs, blocks, to_blocks,
                             ref gradient_);
        return auto_page_seg_ret_val;
    }
}
