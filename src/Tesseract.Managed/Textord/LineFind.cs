// Port of Tesseract 5.5.5 src/textord/linefind.cpp and linefind.h, in progress.
// Debug output and debug image handling are not ported.
// Functions that depend on unported line-finding data structures are added below as their dependencies are ported.

using System;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;

namespace Tesseract.Textord;

/// <summary>Finds and removes ruling lines from a page image.</summary>
internal static class LineFind
{
    // linefind.cpp: kThinLineFraction.
    private const int kThinLineFraction = 20;
    // linefind.cpp: kMinLineLengthFraction.
    private const int kMinLineLengthFraction = 4;
    // linefind.cpp: kCrackSpacing.
    private const int kCrackSpacing = 100;
    // linefind.cpp: kLineFindGridSize.
    private const int kLineFindGridSize = 50;
    // linefind.cpp: kMinThickLineWidth.
    private const int kMinThickLineWidth = 12;
    // linefind.cpp: kMaxLineResidue.
    private const int kMaxLineResidue = 6;
    // linefind.cpp: kThickLengthMultiple.
    private const double kThickLengthMultiple = 0.75;
    // linefind.cpp: kMaxNonLineDensity.
    private const double kMaxNonLineDensity = 0.25;
    // linefind.cpp: kMaxStaveHeight.
    private const double kMaxStaveHeight = 1.0;
    // linefind.cpp: kMinMusicPixelFraction.
    private const double kMinMusicPixelFraction = 0.75;

    // linefind.cpp: RemoveUnusedLineSegments.
    private static void RemoveUnusedLineSegments(bool horizontal_lines, BLOBNBOX_LIST line_bblobs, Image line_pix)
    {
        int height = line_pix.Pix!.Height;
        BLOBNBOX_LIST.Iterator bbox_it = new BLOBNBOX_LIST.Iterator(line_bblobs);
        for (bbox_it.MarkCyclePt(); !bbox_it.CycledList(); bbox_it.Forward())
        {
            BLOBNBOX blob = bbox_it.Data();
            if (blob.left_tab_type() != TabType.TT_VLINE)
            {
                TBOX box = blob.bounding_box();
                Box pixbox;
                if (horizontal_lines)
                {
                    pixbox = Box.Create(box.bottom(), height - box.right(), box.height(), box.width());
                }
                else
                {
                    pixbox = Box.Create(box.left(), height - box.top(), box.width(), box.height());
                }
                line_pix.Pix!.ClearInRect(pixbox);
            }
        }
    }

    // linefind.cpp: SubtractLinesAndResidue.
    private static void SubtractLinesAndResidue(Image line_pix, Image non_line_pix, Image src_pix)
    {
        Pix.Subtract(src_pix.Pix!, src_pix.Pix!, line_pix.Pix!);
        Image residue_pix = new Image(Pix.Subtract(null, src_pix.Pix!, non_line_pix.Pix!));
        Image fat_line_pix = new Image(Pix.DilateBrick(null, line_pix.Pix!, 3, 3));
        Pix.SeedfillBinary(fat_line_pix.Pix!, fat_line_pix.Pix!, residue_pix.Pix!, 8);
        Pix.Subtract(src_pix.Pix!, src_pix.Pix!, fat_line_pix.Pix!);
        fat_line_pix.Destroy();
        residue_pix.Destroy();
    }

    // linefind.cpp: MaxStrokeWidth.
    private static int MaxStrokeWidth(Image image)
    {
        Pix dist_pix = image.Pix!.DistanceFunction(4, 8, L.L_BOUNDARY_BG);
        int width = dist_pix.Width;
        int height = dist_pix.Height;
        int wpl = dist_pix.Wpl;
        uint[] data = dist_pix.Data;
        int max_dist = 0;
        for (int y = 0; y < height; ++y)
        {
            for (int x = 0; x < width; ++x)
            {
                int pixel = ArrayAccess.GetDataByte(data.AsSpan(y * wpl, wpl), x);
                if (pixel > max_dist)
                {
                    max_dist = pixel;
                }
            }
        }
        return max_dist * 2;
    }

    // linefind.cpp: NumTouchingIntersections.
    private static int NumTouchingIntersections(Box line_box, Image intersection_pix)
    {
        if (intersection_pix.Pix == null)
        {
            return 0;
        }
        Pix? rect_pix = intersection_pix.Pix.ClipRectangle(line_box, out _);
        if (rect_pix == null)
        {
            return 0;
        }
        Boxa boxa = rect_pix.ConnComp(8);
        return boxa.Count;
    }

    // linefind.cpp: CountPixelsAdjacentToLine.
    private static int CountPixelsAdjacentToLine(int line_width, Box line_box, Image nonline_pix)
    {
        int x = line_box.X;
        int y = line_box.Y;
        int box_width = line_box.Width;
        int box_height = line_box.Height;
        if (box_width > box_height)
        {
            int bottom = Math.Min(nonline_pix.Pix!.Height, y + box_height + line_width);
            y = Math.Max(0, y - line_width);
            box_height = bottom - y;
        }
        else
        {
            int right = Math.Min(nonline_pix.Pix!.Width, x + box_width + line_width);
            x = Math.Max(0, x - line_width);
            box_width = right - x;
        }
        Box box = Box.Create(x, y, box_width, box_height);
        Pix? rect_pix = nonline_pix.Pix!.ClipRectangle(box, out _);
        if (rect_pix == null)
        {
            return 0;
        }
        return rect_pix.CountPixels(null);
    }

    // linefind.cpp: FilterFalsePositives.
    private static int FilterFalsePositives(int resolution, Image nonline_pix, Image intersection_pix, Image line_pix)
    {
        int min_thick_length = (int)(resolution * kThickLengthMultiple);
        Boxa boxa = line_pix.Pix!.ConnComp(out Pixa pixa, 8);
        int nboxes = boxa.Count;
        int remaining_boxes = nboxes;
        for (int i = 0; i < nboxes; ++i)
        {
            Box box = boxa.GetBox(i, L.L_CLONE);
            int box_width = box.Width;
            int box_height = box.Height;
            Pix comp_pix = pixa.GetPix(i, L.L_CLONE);
            int max_width = MaxStrokeWidth(new Image(comp_pix));
            bool bad_line = false;
            if (box_width >= kMinThickLineWidth && box_height >= kMinThickLineWidth &&
                box_width < min_thick_length && box_height < min_thick_length && max_width > kMinThickLineWidth)
            {
                bad_line = true;
            }
            if (!bad_line && NumTouchingIntersections(box, intersection_pix) < 2)
            {
                int nonline_count = CountPixelsAdjacentToLine(max_width, box, nonline_pix);
                if (nonline_count > box_height * box_width * kMaxNonLineDensity)
                {
                    bad_line = true;
                }
            }
            if (bad_line)
            {
                line_pix.Pix!.ClearInRect(box);
                --remaining_boxes;
            }
        }
        return remaining_boxes;
    }
}
