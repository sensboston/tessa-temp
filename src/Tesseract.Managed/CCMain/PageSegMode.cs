// Port of the PageSegMode part of Tesseract 5.5.5 include/tesseract/publictypes.h: the enum and the
// inline PSM_* predicates on it.
//
// Not ported: the other public enums of publictypes.h that no ported file uses yet.

namespace Tesseract.CCMain;

// publictypes.h: PageSegMode.
internal enum PageSegMode
{
    PSM_OSD_ONLY = 0,                // Orientation and script detection only.
    PSM_AUTO_OSD = 1,                // Automatic page segmentation with orientation and script detection. (OSD)
    PSM_AUTO_ONLY = 2,               // Automatic page segmentation, but no OSD, or OCR.
    PSM_AUTO = 3,                    // Fully automatic page segmentation, but no OSD.
    PSM_SINGLE_COLUMN = 4,           // Assume a single column of text of variable sizes.
    PSM_SINGLE_BLOCK_VERT_TEXT = 5,  // Assume a single uniform block of vertically aligned text.
    PSM_SINGLE_BLOCK = 6,            // Assume a single uniform block of text. (Default.)
    PSM_SINGLE_LINE = 7,             // Treat the image as a single text line.
    PSM_SINGLE_WORD = 8,             // Treat the image as a single word.
    PSM_CIRCLE_WORD = 9,             // Treat the image as a single word in a circle.
    PSM_SINGLE_CHAR = 10,            // Treat the image as a single character.
    PSM_SPARSE_TEXT = 11,            // Find as much text as possible in no particular order.
    PSM_SPARSE_TEXT_OSD = 12,        // Sparse text with orientation and script det.
    PSM_RAW_LINE = 13,               // Treat the image as a single text line, bypassing hacks that are Tesseract-specific.
    PSM_COUNT,                       // Number of enum entries.
}

// publictypes.h: the PSM_* inline functions.
internal static class PageSegModes
{
    // publictypes.h: PSM_OSD_ENABLED.
    internal static bool PSM_OSD_ENABLED(PageSegMode pageseg_mode)
    {
        return pageseg_mode <= PageSegMode.PSM_AUTO_OSD || pageseg_mode == PageSegMode.PSM_SPARSE_TEXT_OSD;
    }

    // publictypes.h: PSM_ORIENTATION_ENABLED.
    internal static bool PSM_ORIENTATION_ENABLED(PageSegMode pageseg_mode)
    {
        return pageseg_mode <= PageSegMode.PSM_AUTO || pageseg_mode == PageSegMode.PSM_SPARSE_TEXT_OSD;
    }

    // publictypes.h: PSM_COL_FIND_ENABLED.
    internal static bool PSM_COL_FIND_ENABLED(PageSegMode pageseg_mode)
    {
        return pageseg_mode >= PageSegMode.PSM_AUTO_OSD && pageseg_mode <= PageSegMode.PSM_AUTO;
    }

    // publictypes.h: PSM_SPARSE.
    internal static bool PSM_SPARSE(PageSegMode pageseg_mode)
    {
        return pageseg_mode == PageSegMode.PSM_SPARSE_TEXT || pageseg_mode == PageSegMode.PSM_SPARSE_TEXT_OSD;
    }

    // publictypes.h: PSM_BLOCK_FIND_ENABLED.
    internal static bool PSM_BLOCK_FIND_ENABLED(PageSegMode pageseg_mode)
    {
        return pageseg_mode >= PageSegMode.PSM_AUTO_OSD && pageseg_mode <= PageSegMode.PSM_SINGLE_COLUMN;
    }

    // publictypes.h: PSM_LINE_FIND_ENABLED.
    internal static bool PSM_LINE_FIND_ENABLED(PageSegMode pageseg_mode)
    {
        return pageseg_mode >= PageSegMode.PSM_AUTO_OSD && pageseg_mode <= PageSegMode.PSM_SINGLE_BLOCK;
    }

    // publictypes.h: PSM_WORD_FIND_ENABLED.
    internal static bool PSM_WORD_FIND_ENABLED(PageSegMode pageseg_mode)
    {
        return (pageseg_mode >= PageSegMode.PSM_AUTO_OSD && pageseg_mode <= PageSegMode.PSM_SINGLE_LINE) ||
               pageseg_mode == PageSegMode.PSM_SPARSE_TEXT || pageseg_mode == PageSegMode.PSM_SPARSE_TEXT_OSD;
    }
}
