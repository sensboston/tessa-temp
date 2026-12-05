// Port of the iterator related enums of Tesseract 5.5.5 include/tesseract/publictypes.h:
// PageIteratorLevel, Orientation, WritingDirection, TextlineOrder and kPointsPerInch.
//
// Not ported here: the other enums of publictypes.h that no iterator uses (they are ported where
// they are needed: PageSegMode, OcrEngineMode, PolyBlockType and ParagraphJustification).

namespace Tesseract.CCMain;

/// <summary>Possible levels of the page hierarchy (publictypes.h: PageIteratorLevel).</summary>
internal enum PageIteratorLevel
{
    RIL_BLOCK,    // Block of text/image/separator line.
    RIL_PARA,     // Paragraph within a block.
    RIL_TEXTLINE, // Line within a paragraph.
    RIL_WORD,     // Word within a textline.
    RIL_SYMBOL,   // Symbol/character within a word.
}

/// <summary>Orientation of a block (publictypes.h: Orientation).</summary>
internal enum Orientation
{
    ORIENTATION_PAGE_UP = 0,
    ORIENTATION_PAGE_RIGHT = 1,
    ORIENTATION_PAGE_DOWN = 2,
    ORIENTATION_PAGE_LEFT = 3,
}

/// <summary>Direction of the glyphs within a line (publictypes.h: WritingDirection).</summary>
internal enum WritingDirection
{
    WRITING_DIRECTION_LEFT_TO_RIGHT = 0,
    WRITING_DIRECTION_RIGHT_TO_LEFT = 1,
    WRITING_DIRECTION_TOP_TO_BOTTOM = 2,
}

/// <summary>The sequence in which text lines are read (publictypes.h: TextlineOrder).</summary>
internal enum TextlineOrder
{
    TEXTLINE_ORDER_LEFT_TO_RIGHT = 0,
    TEXTLINE_ORDER_RIGHT_TO_LEFT = 1,
    TEXTLINE_ORDER_TOP_TO_BOTTOM = 2,
}

/// <summary>Constants of publictypes.h.</summary>
internal static class PublicTypes
{
    // publictypes.h: kPointsPerInch.
    internal const int kPointsPerInch = 72;
}
