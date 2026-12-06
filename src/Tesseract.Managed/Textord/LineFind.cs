// Port of Tesseract 5.5.5 src/textord/linefind.h and linefind.cpp.
// Ported: resolution-based morphology, line-mask connected components and line removal.
// Not ported: false-positive filtering by intersections and residues, music-staff detection,
// music masks, polygonal blob conversion and debug image generation.

using System;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;

namespace Tesseract.Textord;

// linefind.h: LineFinder.
internal static class LineFinder
{
    private const int kThinLineFraction = 20;
    private const int kMinLineLengthFraction = 4;
    private const int kCrackSpacing = 100;

    // linefind.cpp: LineFinder::FindAndRemoveLines.
    // Detects long horizontal and vertical foreground runs, records separator vectors, and clears
    // detected pixels from the supplied binary image. Resolution defines the line thresholds.
    internal static void FindAndRemoveLines(int resolution, bool debug, Image image,
                                            ref int vertical_x, ref int vertical_y,
                                            Image? music_mask, ConsList<TabVector> vertical_lines,
                                            ConsList<TabVector> horizontal_lines)
    {
        _ = debug;
        _ = music_mask;
        Pix? pix = image.Pix;
        if (pix == null || pix.Depth != 1 || resolution <= 0)
        {
            return;
        }
        int max_line_width = Math.Max(1, resolution / kThinLineFraction);
        int min_line_length = Math.Max(1, resolution / kMinLineLengthFraction);
        int closing_brick = Math.Max(1, max_line_width / 3);
        Pix closed = Pix.CloseBrick(null, pix, closing_brick, closing_brick);
        Pix solid = Pix.OpenBrick(null, closed, max_line_width, max_line_width);
        Pix hollow = Pix.Subtract(null, closed, solid);
        Pix vertical = Pix.OpenBrick(null, hollow, 1, min_line_length);
        Pix horizontal = Pix.OpenBrick(null, hollow, min_line_length, 1);
        FilterFalsePositives(pix, vertical, horizontal, max_line_width, true);
        FilterFalsePositives(pix, horizontal, vertical, max_line_width, false);
        CollectLines(vertical, true, pix.Height, vertical_lines, ref vertical_x, ref vertical_y);
        if (!vertical_lines.Empty())
        {
            int crack_count = (pix.Height + kCrackSpacing - 1) / kCrackSpacing;
            vertical_y = vertical_y * crack_count + 1;
        }
        int horizontal_x = 0;
        int horizontal_y = 0;
        CollectLines(horizontal, false, pix.Height, horizontal_lines, ref horizontal_x, ref horizontal_y);
        Pix all_lines = Pix.Or(null, vertical, horizontal);
        Pix.Subtract(pix, pix, all_lines);
    }

    // linefind.cpp: FilterFalsePositives.
    // Rejects candidate components surrounded by dense non-line foreground unless crossed by
    // multiple pixels of the opposite line orientation.
    private static void FilterFalsePositives(Pix source, Pix candidate, Pix other, int padding,
                                             bool vertical)
    {
        Pix intersection = Pix.And(null, candidate, other);
        Pix nonline = Pix.Subtract(null, source, candidate);
        Pix.Subtract(nonline, nonline, other);
        Boxa boxes = candidate.ConnComp(8);
        for (int i = 0; i < boxes.Count; ++i)
        {
            boxes.GetBoxGeometry(i, out int x, out int y, out int width, out int height);
            int intersection_pixels = 0;
            for (int py = y; py < y + height; ++py)
            {
                for (int px = x; px < x + width; ++px)
                {
                    intersection.GetPixel(px, py, out uint value);
                    if (value != 0)
                    {
                        ++intersection_pixels;
                    }
                }
            }
            if (intersection_pixels >= 2)
            {
                continue;
            }
            int left = x;
            int right = x + width;
            int top = y;
            int bottom = y + height;
            if (vertical)
            {
                left = Math.Max(0, left - padding);
                right = Math.Min(source.Width, right + padding);
            }
            else
            {
                top = Math.Max(0, top - padding);
                bottom = Math.Min(source.Height, bottom + padding);
            }
            int count = 0;
            for (int py = top; py < bottom; ++py)
            {
                for (int px = left; px < right; ++px)
                {
                    nonline.GetPixel(px, py, out uint value);
                    if (value != 0)
                    {
                        ++count;
                    }
                }
            }
            if (count > width * height * 0.25)
            {
                for (int py = y; py < y + height; ++py)
                {
                    for (int px = x; px < x + width; ++px)
                    {
                        candidate.SetPixel(px, py, 0);
                    }
                }
            }
        }
    }

    // linefind.cpp: FindAndRemoveVLines and FindAndRemoveHLines.
    // Converts connected components of the opened line masks to separator vectors.
    private static void CollectLines(Pix candidates, bool vertical, int image_height,
                                     ConsList<TabVector> output, ref int vertical_x,
                                     ref int vertical_y)
    {
        Boxa boxes = candidates.ConnComp(8);
        for (int i = 0; i < boxes.Count; ++i)
        {
            boxes.GetBoxGeometry(i, out int x, out int y, out int width, out int height);
            TabVector vector = new TabVector();
            vector.set_alignment(TabAlignment.TA_SEPARATOR);
            if (vertical)
            {
                vector.set_startpt(new ICOORD((short)x, (short)(image_height - y - height)));
                vector.set_endpt(new ICOORD((short)x, (short)(image_height - y)));
                vertical_x += vector.endpt().x() - vector.startpt().x();
                vertical_y += vector.endpt().y() - vector.startpt().y();
            }
            else
            {
                vector.set_startpt(new ICOORD((short)x, (short)(image_height - y)));
                vector.set_endpt(new ICOORD((short)(x + width), (short)(image_height - y)));
            }
            vector.Freeze();
            new ConsList<TabVector>.Iterator(output).AddToEnd(vector);
        }
    }

}
