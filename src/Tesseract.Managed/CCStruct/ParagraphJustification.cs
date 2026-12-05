// Port of the ParagraphJustification part of Tesseract 5.5.5 include/tesseract/publictypes.h.
//
// Not ported: the other public enums of publictypes.h; they are not used by ocrpara.

namespace Tesseract.CCStruct;

// publictypes.h: ParagraphJustification.
// How to determine the justification of a paragraph:
//   JUSTIFICATION_UNKNOWN: no clue.
//   JUSTIFICATION_LEFT:    Each line, except possibly the first, is flush to the same left tab stop.
//   JUSTIFICATION_CENTER:  The lines are centered.
//   JUSTIFICATION_RIGHT:   Each line, except possibly the first, is flush to the same right tab stop.
internal enum ParagraphJustification
{
    JUSTIFICATION_UNKNOWN,
    JUSTIFICATION_LEFT,
    JUSTIFICATION_CENTER,
    JUSTIFICATION_RIGHT,
}
