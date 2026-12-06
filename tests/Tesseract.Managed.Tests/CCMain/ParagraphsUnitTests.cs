// Port of Tesseract 5.5.5 unittest/paragraphs_test.cc.
// The synthetic paragraph cases and expected models below are the upstream test inputs.

using System;
using System.Collections.Generic;
using System.Text;
using Tesseract.CCMain;
using Tesseract.CCStruct;
using Xunit;
using PARA_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.PARA>;

namespace Tesseract.Tests.CCMain;

public sealed class ParagraphsUnitTests
{
    private enum TextModelInputType
    {
        PCONT,
        PSTART,
        PNONE
    }

    private readonly struct TextAndModel
    {
        internal readonly string ascii;
        internal readonly TextModelInputType model_type;
        internal readonly ParagraphModel model;
        internal readonly bool is_very_first_or_continuation;
        internal readonly bool is_list_item;

        // unittest/paragraphs_test.cc: TextAndModel.
        internal TextAndModel(string text, TextModelInputType type, ParagraphJustification justification,
                              int margin, int first_indent, int body_indent, int tolerance, bool crown, bool list_item)
        {
            ascii = text;
            model_type = type;
            model = new ParagraphModel(justification, margin, first_indent, body_indent, tolerance);
            is_very_first_or_continuation = crown;
            is_list_item = list_item;
        }
    }

    // unittest/paragraphs_test.cc: TextAndModel initializer.
    private static TextAndModel T(string text, TextModelInputType type, ParagraphJustification justification,
                                  int margin, int first_indent, int body_indent, int tolerance, bool crown, bool list_item)
    {
        return new TextAndModel(text, type, justification, margin, first_indent, body_indent, tolerance, crown, list_item);
    }

    private static readonly TextAndModel[] kTwoSimpleParagraphs =
    {
        T("  Look here, I have a paragraph.", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("This paragraph starts at the top", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("of the page and takes 3 lines.  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  Here I have a second paragraph", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("which indicates that the first  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("paragraph is not a continuation ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("from a previous page, as it is  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("indented just like this second  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("paragraph.                      ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false)
    };

    private static readonly TextAndModel[] kFewCluesWithCrown =
    {
        T("This paragraph starts at the top", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, true, false),
        T("of the page and takes two lines.", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  Here I have a second paragraph", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("which indicates that the first  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("paragraph is a continuation from", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("a previous page, as it is       ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("indented just like this second  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("paragraph.                      ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false)
    };

    private static readonly TextAndModel[] kCrownedParagraph =
    {
        T("The first paragraph on a page is", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, true, false),
        T("often not indented as the rest  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("of the paragraphs are.  Nonethe-", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("less it should be counted as the", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("same type of paragraph.         ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  The second and third para-    ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("graphs are both indented two    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("spaces.                         ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  The first paragraph has what  ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("fmt refers to as a 'crown.'     ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false)
    };

    private static readonly TextAndModel[] kFlushLeftParagraphs =
    {
        T("It  is sometimes  the case  that", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 0, 0, false, false),
        T("flush  left   paragraphs  (those", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("with  no  body  indent)  are not", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("actually crowns.                ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("Instead,  further paragraphs are", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 0, 0, false, false),
        T("also flush left aligned.  Usual-", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("ly,  these  paragraphs  are  set", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("apart vertically  by some white-", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("space,  but you can also  detect", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("them by observing  the big empty", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("space at the  ends  of the para-", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("graphs.                         ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false)
    };

    private static readonly TextAndModel[] kSingleFullPageContinuation =
    {
        T("sometimes a page is one giant", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, true, false),
        T("continuation.  It flows  from", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("line to  line, using the full", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("column  width  with  no clear", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("paragraph  break,  because it", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("actually doesn't have one. It", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("is the  middle of one monster", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("paragraph continued  from the", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("previous page and  continuing", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("onto the  next  page.  There-", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("fore,  it  ends  up   getting", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("marked  as a  crown  and then", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("getting re-marked as any  ex-", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("isting model.  Not great, but", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false)
    };

    private static readonly TextAndModel[] kRightAligned =
    {
        T("Right-aligned paragraphs are", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_RIGHT, 0, 0, 0, 0, false, false),
        T("   uncommon in Left-to-Right", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("      languages, but they do", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("                      exist.", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("    Mostly, however, they're", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_RIGHT, 0, 0, 0, 0, false, false),
        T(" horribly tiny paragraphs in", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  tables on which we have no", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("             chance anyways.", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false)
    };

    private static readonly TextAndModel[] kTinyParagraphs =
    {
        T("  Occasionally, interspersed with", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("obvious paragraph text, you might", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("find short exchanges of dialogue ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("between characters.              ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  'Oh?'                          ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("  'Don't be confused!'           ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("  'Not me!'                      ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("  One naive approach would be to ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("mark a new paragraph whenever one", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("of the statistics (left, right or", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("center)  changes  from  one text-", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("line  to  the  next.    Such   an", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("approach  would  misclassify  the", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("tiny paragraphs above as a single", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("paragraph.                       ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false)
    };

    private static readonly TextAndModel[] kComplexPage1 =
    {
        T("       Awesome                  ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_CENTER, 0, 0, 0, 0, false, false),
        T("   Centered Title               ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T(" Paragraph Detection            ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("      OCR TEAM                  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  10 November 2010              ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("                                ", TextModelInputType.PNONE, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  Look here, I have a paragraph.", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("This paragraph starts at the top", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("of the page and takes 3 lines.  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  Here I have a second paragraph", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("which indicates that the first  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("paragraph is not a continuation ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("from a previous page, as it is  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("indented just like this second  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("paragraph.                      ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("   Here is a block quote. It    ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 30, 0, 0, 0, true, false),
        T("   looks like the prior text    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("   but it  is indented  more    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("   and is fully justified.      ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  So how does one deal with     ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("centered text, block quotes,    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("normal paragraphs, and lists    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("like what follows?              ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("1. Make a plan.                 ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, true),
        T("2. Use a heuristic, for example,", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, true),
        T("   looking for lines where the  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("   first word of the next line  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("   would fit on the previous    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("   line.                        ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("8. Try to implement the plan in ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, true),
        T("   Python and try it out.       ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("4. Determine how to fix the     ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, true),
        T("   mistakes.                    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("5. Repeat.                      ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, true),
        T("  For extra painful penalty work", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("you can try to identify source  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("code.  Ouch!                    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false)
    };

    private static readonly TextAndModel[] kComplexPage2 =
    {
        T("       Awesome                     ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_CENTER, 0, 0, 0, 0, false, false),
        T("   Centered Title                  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T(" Paragraph Detection               ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("      OCR TEAM                     ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  10 November 2010                 ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("                                   ", TextModelInputType.PNONE, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  Look here, I have a paragraph.   ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("This paragraph starts at the top of", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("the page and takes 3 lines.        ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  Here I have a second paragraph   ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("which indicates that the first     ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("paragraph is not a continuation    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("from a previous page, as it is in- ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("dented just like this second para- ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("graph.                             ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("   Here is a block quote. It       ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 30, 0, 0, 0, true, false),
        T("   looks like the prior text       ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("   but it  is indented  more       ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("   and is fully justified.         ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  So how does one deal with center-", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("ed text, block quotes, normal para-", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("graphs, and lists like what follow?", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("1. Make a plan.                    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("2. Use a heuristic, for example,   ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, true),
        T("   looking for lines where the     ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("   first word of the next line     ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("   would fit on the previous line. ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("8. Try to implement the plan in    ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, true),
        T("   Python and try it out.          ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("4. Determine how to fix the        ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, true),
        T("   mistakes.                       ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("5. Repeat.                         ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, true),
        T("  For extra painful penalty work   ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("you can try to identify source     ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("code.  Ouch!                       ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false)
    };

    private static readonly TextAndModel[] kSubtleCrown =
    {
        T("The first paragraph on a page is", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, true, false),
        T("often not indented as the rest  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("of the paragraphs are.  Nonethe-", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("less it should be counted as the", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("same type of paragraph.         ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  Even a short second paragraph ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("should suffice.                 ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("             1235               ", TextModelInputType.PNONE, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false)
    };

    private static readonly TextAndModel[] kUnlvRep3AO =
    {
        T("    Defined contribution plans cover employees in Australia, New", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("Zealand, Spain, the United Kingdom and some U.S. subsidiaries.  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("In addition, employees in the U.S. are eligible to participate in    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("deﬁned contribution plans (Employee Savings Plans) by contribut-", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("ing a portion of their compensation. The Company matches com- ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("pensation, depending on Company proﬁt levels. Contributions    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("charged to income for deﬁned contribution plans were $92 in    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("1993, $98 in 1992 and $89 in 1991.                             ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("     In addition to providing pension beneﬁts, the Company pro- ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("vides certain health care and life insurance beneﬁts to retired     ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("employees. As discussed in Note A, the Company adopted FASB   ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("Statement No. 106 effective January 1, 1992. Previously, the     ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("Company recognized the cost of providing these beneﬁts as the     ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("beneﬁts were paid. These pretax costs amounted to $53 in 1991.   ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("The Company continues to fund most of the cost of these medical ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("and life insurance beneﬁts in the year incurred.                ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("     The U.S. plan covering the parent company is the largest plan.", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("It provides medical and life insurance beneﬁts including hospital,  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("physicians’ services and major medical expense beneﬁts and life   ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("insurance beneﬁts. The plan provides beneﬁts supplemental to    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("Medicare after retirees are eligible for these beneﬁts. The cost of  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("these beneﬁts are shared by the Company and the retiree, with the  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("Company portion increasing as the retiree has increased years of   ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("credited service. The Company has the ability to change these    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("beneﬁts at any time.                                            ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("     Effective October 1993, the Company amended its health   ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("beneﬁts plan in the U.S. to cap the cost absorbed by the Company ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("at approximately twice the 1993 cost per person for employees who", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("retire after December 31, 1993. The effect of this amendment was ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("to reduce the December 31, 1993 accumulated postretirement   ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("beneﬁt obligation by $327. It also reduced the net periodic postre- ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("tirement cost by $21 for 1993 and is estimated to reduce this cost  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("for 1994 by approximately $83.                                     ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false)
    };

    private static readonly TextAndModel[] kTableOfContents =
    {
        T("1 Hmong People ........... 1", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("   Hmong Origins . . . . . 1", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("    Language . . . . . . . 1", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("     Proverbs . . . . . .  2", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("        Discussion . . . . 2", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("     Riddles . . . . . . . 2", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("        Discussion . . . . 3", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("     Appearance . . . . .  3", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("   Hmong History . . . . . 4", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("    Hmong in SE Asia . . . 4", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("    Hmong in the West . . .5", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("    Hmong in the USA . . . 5", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("        Discussion . . . . 6", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false)
    };

    private static readonly TextAndModel[] kTextWithSourceCode =
    {
        T("  A typical page of a programming book may contain", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("examples of source code to exemplify an algorithm ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("being described in prose.  Such examples should be", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("rendered as lineated text, meaning text with      ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("explicit line breaks but without extra inter-line ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("spacing.  Accidentally finding stray paragraphs in", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("source code would lead to a bad reading experience", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("when the text is re-flowed.                       ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  Let's show this by describing the function fact-", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("orial.  Factorial is a simple recursive function  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("which grows very quickly.  So quickly, in fact,   ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("that the typical C implementation will only work  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("for values less than about 12:                    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("                                                  ", TextModelInputType.PNONE, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  # Naive implementation in C                     ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  int factorial(int n) {                          ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("    if (n < 2)                                    ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("      return 1;                                   ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("    return  n * factorial(n - 1);                 ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  }                                               ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("                                                  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("  The C programming language does not have built- ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0, false, false),
        T("in support for detecting integer overflow, so this", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("naive implementation simply returns random values ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("if even a moderate sized n is provided.           ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false)
    };

    private static readonly TextAndModel[] kOldManAndSea =
    {
        T("royal  palm  which  are called  guano  and  in it  there was a bed,  a", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("table, one chair, and a place on the dirt floor to cook with charcoal.", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("On  the  brown  walls  of  the ﬂattened,  overlapping  leaves  of  the", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("sturdy  fibered guano  there  was  a  picture in  color of  the Sacred", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("Heart  of  Jesus  and  another  of  the  Virgin  of Cobre.  These were", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("relics of  his wife.   Once there had been  a tinted photograph of his", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("wife on  the wall  but he  had taken  it  down because it made him too", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("lonely to see it and it was on the shelf in the corner under his clean", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("shirt.                                                                ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("     \"What  do  you  have  to  eat?\"     the  boy   asked.          ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("     \"A pot of yellow rice with fish. Do you want some?\"            ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("     \"No. I will eat at home. Do you want me to make the fire?\"   ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("     \"No. I will make it later on. Or I may eat the rice cold.\"     ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("     \"May I take the cast net?\"                                     ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("     \"Of course.\"                                                   ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("     There was  no  cast net  and  the boy  remembered  when  they had", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("sold it.   But they went through  this fiction every day. There was no", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("pot of yellow rice and fish and the boy knew this too.                  ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("     \"Eighty-five  is a lucky number,\"  the  old  man  said.   \"How", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("would  you  like to see  me  bring one  in that dressed out over a thou-", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("sand pounds?                                                            ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("     \"I'll get the cast net and go for sardines.  Will you sit in the sun", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("in the doorway?\"                                                         ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("     \"Yes.  I have yesterday's paper and I will read the baseball.\"   ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("     The boy  did not  know  whether  yesterday's paper  was a fiction", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("too.  But the old man brought it out from under the bed.              ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("     \"Pedrico gave it to me at the bodega,\" he explained.              ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("     \"I'll be back when I have the sardines.  I'll keep yours and mine", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("together  on ice  and  we  can  share  them  in the  morning.   When I", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("come back you can tell me about the baseball.\"                       ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("     \"The Yankees cannot lose.\"                                     ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("     \"But I fear the Indians of Cleveland.\"                         ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("     \"Have faith  in  the Yankees  my son.   Think of  the great  Di-", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("Maggio.\"                                                             ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("     \"I  fear both  the Tigers of Detroit  and the  Indians of Cleve-", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 50, 0, 0, false, false),
        T("land.\"                                                               ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false)
    };

    private static readonly TextAndModel[] kNewZealandIndex =
    {
        T("Oats, 51                      ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("O'Brien, Gregory, 175         ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Occupational composition, 110,", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("   138                        ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("OECD rankings, 155, 172       ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Okiato (original capital), 47 ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Oil shock: 1974, xxx, 143; 1979,", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("   145                        ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("Old Age Pensions, xxii, 89-90 ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Old World evils, 77           ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Oliver, W. H., 39, 77, 89     ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Olssen, Erik, 45, 64, 84      ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Olympic Games, 1924, 111, 144 ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Once on Chunuk Bair, 149      ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Once Were Warriors, xxxiii, 170", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("On—shore whaling, xvi         ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Opotiki, xix                  ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Orakau battle of, xviii, 57   ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("O’Regan, Tipene, 170, 198-99  ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Organic agriculture, 177      ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Orwell, George, 151           ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Otago, xvii, 45, 49-50, 70    ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Otago block, xvii             ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Otago Daily Times, 67         ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Otago Girls’ High School, xix, 61,", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("   85                         ", TextModelInputType.PCONT, ParagraphJustification.JUSTIFICATION_UNKNOWN, 0, 0, 0, 0, false, false),
        T("Otago gold rushes, 61-63      ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Otago Peninsula, xx           ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Otago Provincial Council, 68  ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Otaki, 33                     ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false),
        T("Owls Do Cry, 139              ", TextModelInputType.PSTART, ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 30, 0, false, false)
    };

    // unittest/paragraphs_test.cc: AsciiToRowInfo.
    private static RowInfo AsciiToRowInfo(string text, int row_number)
    {
        const int kCharWidth = 10;
        const int kLineSpace = 30;
        var info = new RowInfo();
        info.text = text;
        info.has_leaders = text.Contains("...", StringComparison.Ordinal) ||
                           text.Contains(". . .", StringComparison.Ordinal);
        info.has_drop_cap = false;
        info.pix_ldistance = 0;
        info.pix_rdistance = 0;
        info.average_interword_space = kCharWidth;
        info.pix_xheight = kCharWidth;
        info.lword_text = string.Empty;
        info.rword_text = string.Empty;
        info.ltr = true;
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        info.num_words = words.Length;
        if (info.num_words < 1)
        {
            return info;
        }
        info.lword_text = words[0];
        info.rword_text = words[words.Length - 1];
        int left_spaces = 0;
        while (left_spaces < text.Length && text[left_spaces] == ' ')
        {
            ++left_spaces;
        }
        int right_spaces = 0;
        while (right_spaces < text.Length && text[text.Length - right_spaces - 1] == ' ')
        {
            ++right_spaces;
        }
        int top = -kLineSpace * row_number;
        int bottom = top - kLineSpace;
        int row_right = kCharWidth * Encoding.UTF8.GetByteCount(text);
        int left_word_width = kCharWidth * Encoding.UTF8.GetByteCount(info.lword_text);
        int right_word_width = kCharWidth * Encoding.UTF8.GetByteCount(info.rword_text);
        info.pix_ldistance = left_spaces * kCharWidth;
        info.pix_rdistance = right_spaces * kCharWidth;
        info.lword_box = new TBOX((short)info.pix_ldistance, (short)bottom,
                                  (short)(info.pix_ldistance + left_word_width), (short)top);
        info.rword_box = new TBOX((short)(row_right - info.pix_rdistance - right_word_width), (short)bottom,
                                  (short)(row_right - info.pix_rdistance), (short)top);
        Paragraphs.LeftWordAttributes(null, null, info.lword_text, out info.lword_indicates_list_item,
                                      out info.lword_likely_starts_idea, out info.lword_likely_ends_idea);
        Paragraphs.RightWordAttributes(null, null, info.rword_text, out info.rword_indicates_list_item,
                                       out info.rword_likely_starts_idea, out info.rword_likely_ends_idea);
        return info;
    }

    // unittest/paragraphs_test.cc: MakeAsciiRowInfos.
    private static List<RowInfo> MakeAsciiRowInfos(TextAndModel[] correct, int count)
    {
        var rows = new List<RowInfo>(count);
        for (int i = 0; i < count; ++i)
        {
            rows.Add(AsciiToRowInfo(correct[i].ascii, i));
        }
        return rows;
    }

    // unittest/paragraphs_test.cc: EvaluateParagraphDetection.
    private static void EvaluateParagraphDetection(TextAndModel[] correct, int count, List<PARA?> detected)
    {
        int incorrect_breaks = 0;
        int missed_breaks = 0;
        int poorly_matched_models = 0;
        int bad_crowns = 0;
        int bad_list_items = 0;
        Assert.Equal(count, detected.Count);
        for (int i = 1; i < count; ++i)
        {
            bool has_break = correct[i].model_type != TextModelInputType.PCONT;
            bool detected_break = !ReferenceEquals(detected[i - 1], detected[i]);
            if (has_break && !detected_break)
            {
                ++missed_breaks;
            }
            if (detected_break && !has_break)
            {
                ++incorrect_breaks;
            }
            PARA paragraph = detected[i]!;
            if (has_break)
            {
                if (correct[i].model_type == TextModelInputType.PNONE)
                {
                    if (paragraph.model != null)
                    {
                        ++poorly_matched_models;
                    }
                }
                else if (correct[i].model.justification() != ParagraphJustification.JUSTIFICATION_UNKNOWN &&
                         (paragraph.model == null || !correct[i].model.Comparable(paragraph.model)))
                {
                    ++poorly_matched_models;
                }
                if (correct[i].is_very_first_or_continuation ^ paragraph.is_very_first_or_continuation)
                {
                    ++bad_crowns;
                }
                if (correct[i].is_list_item ^ paragraph.is_list_item)
                {
                    ++bad_list_items;
                }
            }
        }
        Assert.True(incorrect_breaks == 0, "Incorrect paragraph breaks: " + incorrect_breaks);
        Assert.True(missed_breaks == 0, "Missed paragraph breaks: " + missed_breaks);
        Assert.True(poorly_matched_models == 0, "Poorly matched paragraph models: " + poorly_matched_models);
        Assert.True(bad_list_items == 0, "Incorrect list item flags: " + bad_list_items);
        Assert.True(bad_crowns == 0, "Incorrect crown flags: " + bad_crowns);
    }

    // unittest/paragraphs_test.cc: TestParagraphDetection.
    private static void TestParagraphDetection(TextAndModel[] correct, int count, bool seed_model = false)
    {
        List<RowInfo> row_infos = MakeAsciiRowInfos(correct, count);
        var row_owners = new List<PARA?>();
        var paragraphs = new PARA_LIST();
        var models = new List<ParagraphModel>();
        if (seed_model)
        {
            models.Add(new ParagraphModel(ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 10));
        }
        Paragraphs.DetectParagraphs(3, row_infos, row_owners, paragraphs, models);
        EvaluateParagraphDetection(correct, count, row_owners);
    }

    // unittest/paragraphs_test.cc: ParagraphsTest.ListItemsIdentified.
    [Fact]
    public void ListItemsIdentified()
    {
        Assert.True(Paragraphs.AsciiLikelyListItem("iii"));
        Assert.True(Paragraphs.AsciiLikelyListItem("A."));
        Assert.True(Paragraphs.AsciiLikelyListItem("B."));
        Assert.True(Paragraphs.AsciiLikelyListItem("C."));
        Assert.True(Paragraphs.AsciiLikelyListItem("1."));
        Assert.True(Paragraphs.AsciiLikelyListItem("2."));
        Assert.True(Paragraphs.AsciiLikelyListItem("3."));
        Assert.True(Paragraphs.AsciiLikelyListItem("1"));
        Assert.True(Paragraphs.AsciiLikelyListItem("2"));
        Assert.True(Paragraphs.AsciiLikelyListItem("3"));
        Assert.True(Paragraphs.AsciiLikelyListItem("[[1]]"));
        Assert.True(Paragraphs.AsciiLikelyListItem("A-1."));
        Assert.True(Paragraphs.AsciiLikelyListItem("A-2"));
        Assert.True(Paragraphs.AsciiLikelyListItem("(A)(i)"));
        Assert.False(Paragraphs.AsciiLikelyListItem("The"));
        Assert.False(Paragraphs.AsciiLikelyListItem("first"));
        Assert.False(Paragraphs.AsciiLikelyListItem("house"));
        Assert.False(Paragraphs.AsciiLikelyListItem("Oregonian."));
        Assert.False(Paragraphs.AsciiLikelyListItem("on."));
    }

    // unittest/paragraphs_test.cc: TestSimpleParagraphDetection.
    [Fact]
    public void TestSimpleParagraphDetection()
    {
        TestParagraphDetection(kTwoSimpleParagraphs, kTwoSimpleParagraphs.Length);
    }

    // unittest/paragraphs_test.cc: TestFewCluesWithCrown.
    [Fact]
    public void TestFewCluesWithCrown()
    {
        TestParagraphDetection(kFewCluesWithCrown, kFewCluesWithCrown.Length);
    }

    // unittest/paragraphs_test.cc: TestCrownParagraphDetection.
    [Fact]
    public void TestCrownParagraphDetection()
    {
        TestParagraphDetection(kCrownedParagraph, kCrownedParagraph.Length);
    }

    // unittest/paragraphs_test.cc: TestRealFlushLeftParagraphs.
    [Fact]
    public void TestRealFlushLeftParagraphs()
    {
        TestParagraphDetection(kFlushLeftParagraphs, kFlushLeftParagraphs.Length);
    }

    // unittest/paragraphs_test.cc: ParagraphsTest.TestSingleFullPageContinuation.
    [Fact]
    public void TestSingleFullPageContinuation()
    {
        TestParagraphDetection(kSingleFullPageContinuation, kSingleFullPageContinuation.Length, true);
    }

    // unittest/paragraphs_test.cc: TestRightAlignedParagraph.
    [Fact]
    public void TestRightAlignedParagraph()
    {
        TestParagraphDetection(kRightAligned, kRightAligned.Length);
    }

    // unittest/paragraphs_test.cc: TestTinyParagraphs.
    [Fact]
    public void TestTinyParagraphs()
    {
        TestParagraphDetection(kTinyParagraphs, kTinyParagraphs.Length);
    }

    // unittest/paragraphs_test.cc: TestComplexPage1.
    [Fact]
    public void TestComplexPage1()
    {
        TestParagraphDetection(kComplexPage1, kComplexPage1.Length);
    }

    // unittest/paragraphs_test.cc: TestComplexPage2.
    [Fact]
    public void TestComplexPage2()
    {
        TestParagraphDetection(kComplexPage2, kComplexPage2.Length);
    }

    // unittest/paragraphs_test.cc: TestSubtleCrown.
    [Fact]
    public void TestSubtleCrown()
    {
        TestParagraphDetection(kSubtleCrown, kSubtleCrown.Length - 1);
    }

    // unittest/paragraphs_test.cc: TestStrayLineInBlock.
    [Fact]
    public void TestStrayLineInBlock()
    {
        TestParagraphDetection(kSubtleCrown, kSubtleCrown.Length);
    }

    // unittest/paragraphs_test.cc: TestUnlvInsurance.
    [Fact]
    public void TestUnlvInsurance()
    {
        TestParagraphDetection(kUnlvRep3AO, kUnlvRep3AO.Length);
    }

    // unittest/paragraphs_test.cc: TestSplitsOutLeaderLines.
    [Fact]
    public void TestSplitsOutLeaderLines()
    {
        TestParagraphDetection(kTableOfContents, kTableOfContents.Length);
    }

    // unittest/paragraphs_test.cc: NotDistractedBySourceCode.
    [Fact]
    public void NotDistractedBySourceCode()
    {
        TestParagraphDetection(kTextWithSourceCode, kTextWithSourceCode.Length);
    }

    // unittest/paragraphs_test.cc: NotOverlyAggressiveWithBlockQuotes.
    [Fact]
    public void NotOverlyAggressiveWithBlockQuotes()
    {
        TestParagraphDetection(kOldManAndSea, kOldManAndSea.Length);
    }

    // unittest/paragraphs_test.cc: IndexPageTest.
    [Fact]
    public void IndexPageTest()
    {
        TestParagraphDetection(kNewZealandIndex, kNewZealandIndex.Length);
    }

}
