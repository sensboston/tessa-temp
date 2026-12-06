// Port of Tesseract 5.5.5 src/textord/imagefind.cpp and imagefind.h, pixel operations only.
// Not ported: FindImagePartitions, TransferImagePartsToImageMask, and their ColPartitionGrid
// helpers; these depend on the M4.10 partition-grid work. Debug output is not ported.

using System;
using Leptonica;
using Tesseract.CCStruct;

namespace Tesseract.Textord;

/// <summary>Finds image regions in a binary page image.</summary>
internal static class ImageFind
{
    private const double kMinRectangularFraction = 0.125;
    private const double kMaxRectangularFraction = 0.75;
    private const double kMaxRectangularGradient = 0.1;
    private const int kMinImageFindSize = 100;

    // imagefind.cpp: HScanForEdge.
    internal static bool HScanForEdge(uint[] data, int wpl, int x_start, int x_end, int min_count,
                                     int mid_width, int max_count, int y_end, int y_step, ref int y_start)
    {
        int mid_rows = 0;
        for (int y = y_start; y != y_end; y += y_step)
        {
            int pix_count = 0;
            int line = wpl * y;
            for (int x = x_start; x < x_end; ++x)
            {
                if ((data[line + (x >> 5)] & (0x80000000u >> (x & 31))) != 0)
                {
                    ++pix_count;
                }
            }
            if (mid_rows == 0 && pix_count < min_count)
            {
                continue;
            }
            if (mid_rows == 0)
            {
                y_start = y;
            }
            if (pix_count > max_count)
            {
                return true;
            }
            ++mid_rows;
            if (mid_rows > mid_width)
            {
                break;
            }
        }
        return false;
    }

    // imagefind.cpp: VScanForEdge.
    internal static bool VScanForEdge(uint[] data, int wpl, int y_start, int y_end, int min_count,
                                     int mid_width, int max_count, int x_end, int x_step, ref int x_start)
    {
        int mid_cols = 0;
        for (int x = x_start; x != x_end; x += x_step)
        {
            int pix_count = 0;
            int line = y_start * wpl;
            for (int y = y_start; y < y_end; ++y, line += wpl)
            {
                if ((data[line + (x >> 5)] & (0x80000000u >> (x & 31))) != 0)
                {
                    ++pix_count;
                }
            }
            if (mid_cols == 0 && pix_count < min_count)
            {
                continue;
            }
            if (mid_cols == 0)
            {
                x_start = x;
            }
            if (pix_count > max_count)
            {
                return true;
            }
            ++mid_cols;
            if (mid_cols > mid_width)
            {
                break;
            }
        }
        return false;
    }

    // imagefind.cpp: pixNearlyRectangular.
    internal static bool pixNearlyRectangular(Image pix, double min_fraction, double max_fraction,
                                             double max_skew_gradient, out int x_start, out int y_start,
                                             out int x_end, out int y_end)
    {
        x_start = 0;
        Pix source = pix.Pix!;
        x_end = source.Width;
        y_start = 0;
        y_end = source.Height;
        uint[] data = source.Data;
        int wpl = source.Wpl;
        bool any_cut;
        bool left_done = false;
        bool right_done = false;
        bool top_done = false;
        bool bottom_done = false;
        do
        {
            any_cut = false;
            int width = x_end - x_start;
            int min_count = (int)(width * min_fraction);
            int max_count = (int)(width * max_fraction);
            int edge_width = (int)(width * max_skew_gradient);
            if (HScanForEdge(data, wpl, x_start, x_end, min_count, edge_width, max_count, y_end, 1, ref y_start) &&
                !top_done)
            {
                top_done = true;
                any_cut = true;
            }
            --y_end;
            if (HScanForEdge(data, wpl, x_start, x_end, min_count, edge_width, max_count, y_start, -1, ref y_end) &&
                !bottom_done)
            {
                bottom_done = true;
                any_cut = true;
            }
            ++y_end;
            int height = y_end - y_start;
            min_count = (int)(height * min_fraction);
            max_count = (int)(height * max_fraction);
            edge_width = (int)(height * max_skew_gradient);
            if (VScanForEdge(data, wpl, y_start, y_end, min_count, edge_width, max_count, x_end, 1, ref x_start) &&
                !left_done)
            {
                left_done = true;
                any_cut = true;
            }
            --x_end;
            if (VScanForEdge(data, wpl, y_start, y_end, min_count, edge_width, max_count, x_start, -1, ref x_end) &&
                !right_done)
            {
                right_done = true;
                any_cut = true;
            }
            ++x_end;
        } while (any_cut);
        return left_done && right_done && top_done && bottom_done;
    }

    // imagefind.cpp: ConnCompAndRectangularize.
    internal static void ConnCompAndRectangularize(Image pix, out Boxa boxa, out Pixa pixa,
                                                  out Boxa mask_boxa, out Pixa mask_pixa)
    {
        boxa = pix.Pix!.ConnComp(out Pixa components, 8);
        pixa = components;
        mask_boxa = boxa.Copy(L.L_COPY);
        mask_pixa = pixa.Copy(L.L_COPY_CLONE);
        int npixes = pixa.Count;
        for (int i = 0; i < npixes; ++i)
        {
            Pix img_pix = pixa!.GetPix(i, L.L_CLONE);
            if (pixNearlyRectangular(new Image(img_pix), kMinRectangularFraction, kMaxRectangularFraction,
                                     kMaxRectangularGradient, out int x_start, out int y_start,
                                     out int x_end, out int y_end))
            {
                Pix simple_pix = Pix.Create(x_end - x_start, y_end - y_start, 1);
                simple_pix.SetAll();
                pixa.ReplacePix(i, simple_pix, null);
                Box old_box = boxa.GetBox(i, L.L_CLONE);
                Box simple_box = Box.Create(old_box.X + x_start, old_box.Y + y_start,
                                            x_end - x_start, y_end - y_start);
                boxa.ReplaceBox(i, simple_box);
            }
        }
    }

    // imagefind.cpp: FindImages.
    internal static Image FindImages(Image pix)
    {
        int width = pix.Pix!.Width;
        int height = pix.Pix!.Height;
        if (width / 2 < kMinImageFindSize || height / 2 < kMinImageFindSize)
        {
            return new Image(Pix.Create(width, height, 1));
        }
        Pix pixr = pix.Pix!.ReduceRankBinaryCascade(1, 0, 0, 0);
        Pix pixht2 = pixr.GenerateHalftoneMask(out _, out bool ht_found, null);
        if (!ht_found)
        {
            return new Image(Pix.Create(width, height, 1));
        }
        Pix pixht = pixht2.ExpandReplicate(2);
        Pix pixt = Pix.SeedfillBinary(null, pixht, pix.Pix!, 8);
        Pix.Or(pixht, pixht, pixt);
        Pix pixfinemask = pixht.ReduceRankBinaryCascade(1, 1, 3, 3);
        Pix.DilateBrick(pixfinemask, pixfinemask, 5, 5);
        Pix pixreduced = pixht.ReduceRankBinaryCascade(1, 1, 1, 1);
        Pix pixreduced2 = pixreduced.ReduceRankBinaryCascade(3, 3, 3, 0);
        Pix pixcoarsemask = pixreduced2.ExpandReplicate(8);
        Pix.And(pixcoarsemask, pixcoarsemask, pixfinemask);
        Pix.DilateBrick(pixcoarsemask, pixcoarsemask, 3, 3);
        Pix pixmask = pixcoarsemask.ExpandReplicate(16);
        Pix.And(pixht, pixht, pixmask);
        Pix result = Pix.Create(width, height, 1);
        Pix.Or(result, result, pixht);
        return new Image(result);
    }

    // imagefind.cpp: BoundsWithinRect.
    internal static bool BoundsWithinRect(Image pix, ref int x_start, ref int y_start,
                                          ref int x_end, ref int y_end)
    {
        Box input_box = Box.Create(x_start, y_start, x_end - x_start, y_end - y_start);
        pix.Pix!.ClipBoxToForeground(input_box, out _, out Box? output_box);
        if (output_box == null)
        {
            return false;
        }
        x_start = output_box.X;
        y_start = output_box.Y;
        x_end = output_box.X + output_box.Width;
        y_end = output_box.Y + output_box.Height;
        return true;
    }

    // imagefind.cpp: ColorDistanceFromLine.
    internal static double ColorDistanceFromLine(ReadOnlySpan<byte> line1, ReadOnlySpan<byte> line2,
                                                 ReadOnlySpan<byte> point)
    {
        int[] line_vector = new int[4];
        int[] point_vector = new int[4];
        for (int i = 0; i < 4; ++i)
        {
            line_vector[i] = (int)line2[i] - line1[i];
            point_vector[i] = (int)point[i] - line1[i];
        }
        line_vector[3] = 0;
        int[] cross = new int[4];
        cross[0] = line_vector[1] * point_vector[2] - line_vector[2] * point_vector[1];
        cross[1] = line_vector[2] * point_vector[0] - line_vector[0] * point_vector[2];
        cross[2] = line_vector[0] * point_vector[1] - line_vector[1] * point_vector[0];
        cross[3] = 0;
        double cross_sq = 0.0;
        double line_sq = 0.0;
        for (int j = 0; j < 4; ++j)
        {
            cross_sq += (double)cross[j] * cross[j];
            line_sq += (double)line_vector[j] * line_vector[j];
        }
        if (line_sq == 0.0)
        {
            return 0.0;
        }
        return cross_sq / line_sq;
    }

    // imagefind.cpp: BlankImageInBetween.
    internal static bool BlankImageInBetween(TBOX box1, TBOX box2, TBOX im_box,
                                             FCOORD rotation, Image pix)
    {
        TBOX search_box = box1;
        search_box += box2;
        if (box1.x_gap(box2) >= box1.y_gap(box2))
        {
            if (box1.x_gap(box2) <= 0)
            {
                return true;
            }
            search_box.set_left(Math.Min(box1.right(), box2.right()));
            search_box.set_right(Math.Max(box1.left(), box2.left()));
        }
        else
        {
            if (box1.y_gap(box2) <= 0)
            {
                return true;
            }
            search_box.set_top(Math.Max(box1.bottom(), box2.bottom()));
            search_box.set_bottom(Math.Min(box1.top(), box2.top()));
        }
        return CountPixelsInRotatedBox(search_box, im_box, rotation, pix) == 0;
    }

    // imagefind.cpp: CountPixelsInRotatedBox.
    internal static int CountPixelsInRotatedBox(TBOX box, TBOX im_box, FCOORD rotation, Image pix)
    {
        box &= im_box;
        if (box.null_box())
        {
            return 0;
        }
        box.rotate(rotation);
        TBOX rotated_im_box = im_box;
        rotated_im_box.rotate(rotation);
        Pix rect_pix = Pix.Create(box.width(), box.height(), 1);
        rect_pix.Rasterop(0, 0, box.width(), box.height(), L.PIX_SRC, pix.Pix!,
                          box.left() - rotated_im_box.left(), rotated_im_box.top() - box.top());
        return rect_pix.CountPixels(null);
    }
}
