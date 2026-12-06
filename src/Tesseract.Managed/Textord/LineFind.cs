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

    // linefind.cpp: FilterMusic.
    private static Image? FilterMusic(int resolution, Image pix_closed, Image pix_vline, Image pix_hline,
                                      ref bool v_empty, ref bool h_empty)
    {
        int max_stave_height = (int)(resolution * kMaxStaveHeight);
        Image intersection_pix = new Image(Pix.And(null, pix_vline.Pix!, pix_hline.Pix!));
        Boxa boxa = pix_vline.Pix!.ConnComp(8);
        int nboxes = boxa.Count;
        Image? music_mask = null;
        for (int i = 0; i < nboxes; ++i)
        {
            Box box = boxa.GetBox(i, L.L_CLONE);
            int box_height = box.Height;
            int joins = NumTouchingIntersections(box, intersection_pix);
            if (joins >= 5 && (joins - 1) * max_stave_height >= 4 * box_height)
            {
                if (music_mask == null)
                {
                    music_mask = new Image(Pix.Create(pix_vline.Pix.Width, pix_vline.Pix.Height, 1));
                }
                music_mask.Pix!.SetInRect(box);
            }
        }
        intersection_pix.Destroy();
        if (music_mask != null)
        {
            Pix.SeedfillBinary(music_mask.Pix!, music_mask.Pix!, pix_closed.Pix!, 8);
            boxa = music_mask.Pix!.ConnComp(8);
            nboxes = boxa.Count;
            for (int i = 0; i < nboxes; ++i)
            {
                Box box = boxa.GetBox(i, L.L_CLONE);
                Pix? rect_pix = music_mask.Pix.ClipRectangle(box, out _);
                int music_pixels = rect_pix!.CountPixels(null);
                rect_pix = pix_closed.Pix!.ClipRectangle(box, out _);
                int all_pixels = rect_pix!.CountPixels(null);
                if (music_pixels < kMinMusicPixelFraction * all_pixels)
                {
                    music_mask.Pix.ClearInRect(box);
                }
            }
            if (music_mask.IsZero())
            {
                music_mask.Destroy();
                music_mask = null;
            }
            else
            {
                Pix.Subtract(pix_vline.Pix!, pix_vline.Pix!, music_mask.Pix!);
                Pix.Subtract(pix_hline.Pix!, pix_hline.Pix!, music_mask.Pix!);
                v_empty = pix_vline.IsZero();
                h_empty = pix_hline.IsZero();
            }
        }
        return music_mask;
    }

    // linefind.cpp: FindLineVectors.
    private static void FindLineVectors(ICOORD bleft, ICOORD tright, BLOBNBOX_LIST line_bblobs,
                                        ref int vertical_x, ref int vertical_y,
                                        ConsList<TabVector> vectors)
    {
        BLOBNBOX_LIST.Iterator bbox_it = new BLOBNBOX_LIST.Iterator(line_bblobs);
        int b_count = 0;
        AlignedBlob blob_grid = new AlignedBlob(kLineFindGridSize, bleft, tright);
        for (bbox_it.MarkCyclePt(); !bbox_it.CycledList(); bbox_it.Forward())
        {
            BLOBNBOX bblob = bbox_it.Data();
            bblob.set_left_tab_type(TabType.TT_MAYBE_ALIGNED);
            bblob.set_left_rule(bleft.x());
            bblob.set_right_rule(tright.x());
            bblob.set_left_crossing_rule(bleft.x());
            bblob.set_right_crossing_rule(tright.x());
            blob_grid.InsertBBox(false, true, bblob);
            ++b_count;
        }
        if (b_count == 0)
        {
            return;
        }
        GridSearch<BLOBNBOX> lsearch = new GridSearch<BLOBNBOX>(blob_grid);
        ConsList<TabVector>.Iterator vector_it = new ConsList<TabVector>.Iterator(vectors);
        vertical_x = 0;
        vertical_y = 1;
        lsearch.StartFullSearch();
        BLOBNBOX? bbox;
        while ((bbox = lsearch.NextFullSearch()) != null)
        {
            if (bbox.left_tab_type() == TabType.TT_MAYBE_ALIGNED)
            {
                TBOX box = bbox.bounding_box();
                AlignedBlobParams align_params = new AlignedBlobParams(vertical_x, vertical_y, box.width());
                TabVector? vector = blob_grid.FindVerticalAlignment(align_params, bbox, ref vertical_x, ref vertical_y);
                if (vector != null)
                {
                    vector.Freeze();
                    vector_it.AddToEnd(vector);
                }
            }
        }
    }

    // linefind.cpp: GetLineMasks.
    private static void GetLineMasks(int resolution, Image src_pix, bool detect_music,
                                     out Image? pix_vline, out Image? pix_non_vline,
                                     out Image? pix_hline, out Image? pix_non_hline,
                                     out Image? pix_intersections, out Image? pix_music_mask)
    {
        int max_line_width = resolution / kThinLineFraction;
        int min_line_length = resolution / kMinLineLengthFraction;
        int closing_brick = max_line_width / 3;
        Image pix_closed = new Image(Pix.CloseBrick(null, src_pix.Pix!, closing_brick, closing_brick));
        Image pix_solid = new Image(Pix.OpenBrick(null, pix_closed.Pix!, max_line_width, max_line_width));
        Image pix_hollow = new Image(Pix.Subtract(null, pix_closed.Pix!, pix_solid.Pix!));
        pix_solid.Destroy();
        pix_vline = new Image(Pix.OpenBrick(null, pix_hollow.Pix!, 1, min_line_length));
        pix_hline = new Image(Pix.OpenBrick(null, pix_hollow.Pix!, min_line_length, 1));
        pix_hollow.Destroy();
        bool v_empty = pix_vline.IsZero();
        bool h_empty = pix_hline.IsZero();
        pix_music_mask = detect_music && !v_empty && !h_empty
            ? FilterMusic(resolution, pix_closed, pix_vline, pix_hline, ref v_empty, ref h_empty)
            : null;
        pix_closed.Destroy();
        Image? pix_nonlines = null;
        pix_intersections = null;
        Image? extra_non_hlines = null;
        if (!v_empty)
        {
            pix_nonlines = new Image(Pix.Subtract(null, src_pix.Pix!, pix_vline.Pix!));
            if (!h_empty)
            {
                Pix.Subtract(pix_nonlines.Pix!, pix_nonlines.Pix!, pix_hline.Pix!);
                pix_intersections = new Image(Pix.And(null, pix_vline.Pix!, pix_hline.Pix!));
                extra_non_hlines = new Image(Pix.Subtract(null, pix_vline.Pix!, pix_intersections.Pix!));
            }
            pix_non_vline = new Image(Pix.ErodeBrick(null, pix_nonlines.Pix!, kMaxLineResidue, 1));
            Pix.SeedfillBinary(pix_non_vline.Pix!, pix_non_vline.Pix!, pix_nonlines.Pix!, 8);
            if (!h_empty)
            {
                Pix.Or(pix_non_vline.Pix!, pix_non_vline.Pix!, pix_hline.Pix!);
                Pix.Subtract(pix_non_vline.Pix!, pix_non_vline.Pix!, pix_intersections!.Pix!);
            }
            if (FilterFalsePositives(resolution, pix_non_vline!, pix_intersections ?? new Image(null), pix_vline!) == 0)
            {
                pix_vline.Destroy();
                pix_vline = null;
            }
        }
        else
        {
            pix_vline.Destroy();
            pix_vline = null;
            pix_non_vline = null;
            if (!h_empty)
            {
                pix_nonlines = new Image(Pix.Subtract(null, src_pix.Pix!, pix_hline.Pix!));
            }
        }
        if (h_empty)
        {
            pix_hline.Destroy();
            pix_hline = null;
            pix_non_hline = null;
            if (v_empty)
            {
                pix_nonlines?.Destroy();
                return;
            }
        }
        else
        {
            pix_non_hline = new Image(Pix.ErodeBrick(null, pix_nonlines!.Pix!, 1, kMaxLineResidue));
            Pix.SeedfillBinary(pix_non_hline.Pix!, pix_non_hline.Pix!, pix_nonlines.Pix!, 8);
            if (extra_non_hlines != null)
            {
                Pix.Or(pix_non_hline.Pix!, pix_non_hline.Pix!, extra_non_hlines.Pix!);
                extra_non_hlines.Destroy();
            }
            if (FilterFalsePositives(resolution, pix_non_hline, pix_intersections ?? new Image(null), pix_hline!) == 0)
            {
                pix_hline.Destroy();
                pix_hline = null;
            }
        }
        pix_nonlines?.Destroy();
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
