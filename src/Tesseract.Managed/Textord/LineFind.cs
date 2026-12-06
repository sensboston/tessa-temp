// Port of Tesseract 5.5.5 src/textord/linefind.h and linefind.cpp.
// This file currently implements the pixel projection pass. The upstream intersection analysis,
// music-staff handling, residue removal, blob/grid-based filtering and debug output remain unported.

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
        int width = pix.Width;
        int height = pix.Height;
        int min_length = Math.Max(1, resolution / kMinLineLengthFraction);
        int max_thin = Math.Max(1, resolution / kThinLineFraction);
        bool[,] foreground = new bool[height, width];
        for (int y = 0; y < height; ++y)
        {
            for (int x = 0; x < width; ++x)
            {
                pix.GetPixel(x, y, out uint value);
                foreground[y, x] = value != 0;
            }
        }
        bool[,] remove = new bool[height, width];
        FindRuns(foreground, remove, width, height, min_length, max_thin, true,
                 vertical_lines, ref vertical_x, ref vertical_y);
        FindRuns(foreground, remove, width, height, min_length, max_thin, false,
                 horizontal_lines, ref vertical_x, ref vertical_y);
        for (int y = 0; y < height; ++y)
        {
            for (int x = 0; x < width; ++x)
            {
                if (remove[y, x])
                {
                    pix.SetPixel(x, y, 0);
                }
            }
        }
    }

    // linefind.cpp: helper for FindAndRemoveLines.
    // Finds contiguous qualifying scanline runs; axis is true for horizontal lines.
    private static void FindRuns(bool[,] foreground, bool[,] remove, int width, int height,
                                 int min_length, int max_thin, bool horizontal,
                                 ConsList<TabVector> output, ref int vertical_x, ref int vertical_y)
    {
        int outer = horizontal ? height : width;
        int inner = horizontal ? width : height;
        int line_start = -1;
        int line_end = -1;
        for (int a = 0; a < outer; ++a)
        {
            int run_start = -1;
            for (int b = 0; b <= inner; ++b)
            {
                bool set = false;
                if (b < inner)
                {
                    set = horizontal ? foreground[a, b] : foreground[b, a];
                }
                if (set && run_start < 0)
                {
                    run_start = b;
                }
                if (!set && run_start >= 0)
                {
                    int run_length = b - run_start;
                    if (run_length >= min_length && run_length <= max_thin + min_length)
                    {
                        if (line_start < 0)
                        {
                            line_start = run_start;
                        }
                        line_end = b - 1;
                        for (int p = run_start; p < b; ++p)
                        {
                            if (horizontal)
                            {
                                remove[a, p] = true;
                            }
                            else
                            {
                                remove[p, a] = true;
                            }
                        }
                    }
                    run_start = -1;
                }
            }
            if (line_start >= 0)
            {
                TabVector vector = new TabVector();
                if (horizontal)
                {
                    vector.set_alignment(TabAlignment.TA_SEPARATOR);
                    vector.set_startpt(new ICOORD((short)line_start, (short)(height - 1 - a)));
                    vector.set_endpt(new ICOORD((short)line_end, (short)(height - 1 - a)));
                }
                else
                {
                    vector.set_alignment(TabAlignment.TA_SEPARATOR);
                    vector.set_startpt(new ICOORD((short)a, (short)(height - 1 - line_start)));
                    vector.set_endpt(new ICOORD((short)a, (short)(height - 1 - line_end)));
                    vertical_x += vector.endpt().x() - vector.startpt().x();
                    vertical_y += vector.endpt().y() - vector.startpt().y();
                }
                vector.Freeze();
                output.AddToEnd(vector);
                line_start = -1;
                line_end = -1;
            }
        }
    }
}
