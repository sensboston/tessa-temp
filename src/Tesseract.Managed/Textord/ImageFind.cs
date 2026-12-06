// Port of Tesseract 5.5.5 src/textord/imagefind.h and imagefind.cpp, pixel helpers only.
// Not ported: FindImagePartitions and TransferImagePartsToImageMask and their ColPartitionGrid
// helpers; these depend on M4.10 partition-grid work. FindImages' image-component pipeline remains
// to be completed. DebugPixa and image display helpers are intentionally omitted.

using System;
using System.Collections.Generic;
using Leptonica;
using Tesseract.CCStruct;

namespace Tesseract.Textord;

// imagefind.h: ImageFind. Static pixel-level image analysis helpers.
internal static class ImageFind
{
    // imagefind.cpp: ImageFind::FindImages.
    // Returns a binary mask for halftone image regions, with the upstream cascade of reductions,
    // halftone expansion, seed fill, line suppression and mask refinement.
    internal static Image FindImages(Image image)
    {
        Pix? source = image.Pix;
        if (source == null)
        {
            return new Image(null);
        }
        int width = source.Width;
        int height = source.Height;
        if (width / 2 < 100 || height / 2 < 100)
        {
            return new Image(Pix.Create(width, height, 1));
        }
        Pix pixr = source.ReduceRankBinaryCascade(1, 0, 0, 0);
        Pix pixht = pixr.GenerateHalftoneMask(out bool found, null);
        pixr = null!;
        if (!found)
        {
            return new Image(Pix.Create(width, height, 1));
        }
        Pix expanded = pixht.ExpandReplicate(2);
        Pix pixt = Pix.SeedfillBinary(null, expanded, source, 8);
        Pix.Or(expanded, expanded, pixt);
        Pix pixfine = expanded.ReduceRankBinaryCascade(1, 1, 3, 3);
        Pix.DilateBrick(pixfine, pixfine, 5, 5);
        Pix pixreduced = expanded.ReduceRankBinaryCascade(1, 1, 1, 1);
        Pix pixreduced2 = pixreduced.ReduceRankBinaryCascade(3, 3, 3, 0);
        Pix.DilateBrick(pixreduced2, pixreduced2, 5, 5);
        Pix pixcoarse = pixreduced2.ExpandReplicate(8);
        Pix.And(pixcoarse, pixcoarse, pixfine);
        Pix.DilateBrick(pixcoarse, pixcoarse, 3, 3);
        Pix mask = pixcoarse.ExpandReplicate(16);
        Pix.And(expanded, expanded, mask);
        Pix result = Pix.Create(width, height, 1);
        Pix.Or(result, result, expanded);
        return new Image(result);
    }

    // imagefind.cpp: HScanForEdge.
    private static bool HScanForEdge(Pix pix, int x_start, int x_end, int min_count,
                                     int mid_width, int max_count, int y_end, int y_step,
                                     ref int y_start)
    {
        int mid_rows = 0;
        for (int y = y_start; y != y_end; y += y_step)
        {
            int count = 0;
            for (int x = x_start; x < x_end; ++x)
            {
                pix.GetPixel(x, y, out uint pixel);
                if (pixel != 0)
                {
                    ++count;
                }
            }
            if (mid_rows == 0 && count < min_count)
            {
                continue;
            }
            if (mid_rows == 0)
            {
                y_start = y;
            }
            if (count > max_count)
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
    private static bool VScanForEdge(Pix pix, int y_start, int y_end, int min_count,
                                     int mid_width, int max_count, int x_end, int x_step,
                                     ref int x_start)
    {
        int mid_cols = 0;
        for (int x = x_start; x != x_end; x += x_step)
        {
            int count = 0;
            for (int y = y_start; y < y_end; ++y)
            {
                pix.GetPixel(x, y, out uint pixel);
                if (pixel != 0)
                {
                    ++count;
                }
            }
            if (mid_cols == 0 && count < min_count)
            {
                continue;
            }
            if (mid_cols == 0)
            {
                x_start = x;
            }
            if (count > max_count)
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
    internal static bool PixNearlyRectangular(Pix pix, double min_fraction, double max_fraction,
                                              double max_skew_gradient, ref int x_start,
                                              ref int y_start, ref int x_end, ref int y_end)
    {
        x_start = 0;
        y_start = 0;
        x_end = pix.Width;
        y_end = pix.Height;
        bool left_done = false;
        bool right_done = false;
        bool top_done = false;
        bool bottom_done = false;
        bool any_cut;
        do
        {
            any_cut = false;
            int width = x_end - x_start;
            int min_count = (int)(width * min_fraction);
            int max_count = (int)(width * max_fraction);
            int edge_width = (int)(width * max_skew_gradient);
            if (HScanForEdge(pix, x_start, x_end, min_count, edge_width, max_count, y_end, 1,
                             ref y_start) && !top_done)
            {
                top_done = true;
                any_cut = true;
            }
            --y_end;
            if (HScanForEdge(pix, x_start, x_end, min_count, edge_width, max_count, y_start, -1,
                             ref y_end) && !bottom_done)
            {
                bottom_done = true;
                any_cut = true;
            }
            ++y_end;
            int height = y_end - y_start;
            min_count = (int)(height * min_fraction);
            max_count = (int)(height * max_fraction);
            edge_width = (int)(height * max_skew_gradient);
            if (VScanForEdge(pix, y_start, y_end, min_count, edge_width, max_count, x_end, 1,
                             ref x_start) && !left_done)
            {
                left_done = true;
                any_cut = true;
            }
            --x_end;
            if (VScanForEdge(pix, y_start, y_end, min_count, edge_width, max_count, x_start, -1,
                             ref x_end) && !right_done)
            {
                right_done = true;
                any_cut = true;
            }
            ++x_end;
        }
        while (any_cut);
        return left_done && right_done && top_done && bottom_done;
    }

    // imagefind.cpp: ConnCompAndRectangularize.
    // Extracts connected components and replaces components with a strong rectangular occupancy
    // edge by a solid rectangle at the detected bounds.
    internal static List<(Box box, Pix pix)> ConnCompAndRectangularize(Pix mask)
    {
        List<(Box box, Pix pix)> components = new List<(Box box, Pix pix)>();
        Boxa boxes = mask.ConnComp(out Pixa component_images, 8);
        for (int i = 0; i < boxes.Count; ++i)
        {
            boxes.GetBoxGeometry(i, out int x, out int y, out int width, out int height);
            Pix component = component_images.GetPix(i, Leptonica.L.L_CLONE);
            int left = 0;
            int top = 0;
            int right = component.Width;
            int bottom = component.Height;
            if (PixNearlyRectangular(component, 0.125, 0.75, 0.1,
                                    ref left, ref top, ref right, ref bottom))
            {
                component = Pix.Create(right - left, bottom - top, 1);
                component.SetAll();
                x += left;
                y += top;
                width = right - left;
                height = bottom - top;
            }
            components.Add((Box.Create(x, y, width, height), component));
        }
        return components;
    }

    // imagefind.cpp: ImageFind::BoundsWithinRect.
    // Shrinks the rectangle to the bounds of its foreground pixels.
    internal static bool BoundsWithinRect(Image image, ref int x_start, ref int y_start,
                                          ref int x_end, ref int y_end)
    {
        Pix? pix = image.Pix;
        if (pix == null)
        {
            return false;
        }
        int left = Math.Max(0, x_start);
        int top = Math.Max(0, y_start);
        int right = Math.Min(pix.Width, x_end);
        int bottom = Math.Min(pix.Height, y_end);
        int min_x = right;
        int min_y = bottom;
        int max_x = left - 1;
        int max_y = top - 1;
        for (int y = top; y < bottom; ++y)
        {
            for (int x = left; x < right; ++x)
            {
                pix.GetPixel(x, y, out uint pixel);
                if (pixel != 0)
                {
                    min_x = Math.Min(min_x, x);
                    min_y = Math.Min(min_y, y);
                    max_x = Math.Max(max_x, x);
                    max_y = Math.Max(max_y, y);
                }
            }
        }
        if (max_x < min_x || max_y < min_y)
        {
            return false;
        }
        x_start = min_x;
        y_start = min_y;
        x_end = max_x + 1;
        y_end = max_y + 1;
        return true;
    }

    // imagefind.cpp: ImageFind::ColorDistanceFromLine.
    // Returns the squared Euclidean distance from an RGB point to an RGB line.
    internal static double ColorDistanceFromLine(byte[] line1, byte[] line2, byte[] point)
    {
        int[] line_vector = new int[4];
        int[] point_vector = new int[4];
        for (int i = 0; i < 4; ++i)
        {
            line_vector[i] = (int)line2[i] - (int)line1[i];
            point_vector[i] = (int)point[i] - (int)line1[i];
        }
        line_vector[3] = 0;
        int[] cross = new int[4];
        cross[0] = line_vector[1] * point_vector[2] - line_vector[2] * point_vector[1];
        cross[1] = line_vector[2] * point_vector[0] - line_vector[0] * point_vector[2];
        cross[2] = line_vector[0] * point_vector[1] - line_vector[1] * point_vector[0];
        cross[3] = 0;
        double cross_sq = 0.0;
        double line_sq = 0.0;
        for (int i = 0; i < 4; ++i)
        {
            cross_sq += (double)cross[i] * cross[i];
            line_sq += (double)line_vector[i] * line_vector[i];
        }
        if (line_sq == 0.0)
        {
            return 0.0;
        }
        return cross_sq / line_sq;
    }

    // imagefind.cpp: ImageFind::CountPixelsInRotatedBox.
    // Counts foreground pixels in a box after mapping it from page coordinates to pix coordinates.
    internal static int CountPixelsInRotatedBox(TBOX box, TBOX image_box, FCOORD rotation, Image image)
    {
        Pix? pix = image.Pix;
        if (pix == null)
        {
            return 0;
        }
        box &= image_box;
        if (box.null_box())
        {
            return 0;
        }
        box.rotate(rotation);
        image_box.rotate(rotation);
        int count = 0;
        int x0 = box.left() - image_box.left();
        int y0 = image_box.top() - box.top();
        for (int y = 0; y < box.height(); ++y)
        {
            for (int x = 0; x < box.width(); ++x)
            {
                int px = x0 + x;
                int py = y0 + y;
                if (px >= 0 && px < pix.Width && py >= 0 && py < pix.Height)
                {
                    pix.GetPixel(px, py, out uint pixel);
                    if (pixel != 0)
                    {
                        ++count;
                    }
                }
            }
        }
        return count;
    }

    // imagefind.cpp: ImageFind::BlankImageInBetween.
    // Returns true if the intervening region contains no foreground pixels.
    internal static bool BlankImageInBetween(TBOX box1, TBOX box2, TBOX image_box,
                                             FCOORD rotation, Image image)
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
        return CountPixelsInRotatedBox(search_box, image_box, rotation, image) == 0;
    }
}
