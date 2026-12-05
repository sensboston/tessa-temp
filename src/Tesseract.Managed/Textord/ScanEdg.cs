// Port of Tesseract 5.5.5 src/textord/scanedg.h and scanedg.cpp: edge extraction from a
// thresholded image inside a PDBLK (block_edges and its helpers make_margins, line_edges, h_edge,
// v_edge, join_edges, free_crackedges).
//
// Not ported: nothing is left out. In 5.5.5 this file reads no parameters (the edges_* parameters
// belong to textord/edgblob.cpp, which is a later task).
//
// Notes on fidelity:
// - CRACKEDGE objects are recycled through the same free list as upstream (a pointer to the list
//   head is the class FreeCracks); free_crackedges has nothing to release in a managed heap and
//   only walks the list like upstream does.
// - TDimension is int16_t: the loop variables of make_margins are short and wrap like C++.
//   Pixel colours are bytes (uint8_t) and the arithmetic on them is done as int like C++.
// - The pointer arithmetic over the line of crack edges (prevline++) is an index into the array.
// - ASSERT_HOST failures throw TessErrorException (upstream aborts the process).

using System;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using ICOORDELT_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>.Iterator;
using ICOORDELT_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>;

namespace Tesseract.Textord;

/// <summary>Outline extraction from a thresholded image.</summary>
internal static class ScanEdg
{
    private const int WHITE_PIX = 1; // thresholded colours
    private const int BLACK_PIX = 0;

    // scanedg.cpp: FLIP_COLOUR. Flips between WHITE_PIX and BLACK_PIX.
    private static int FLIP_COLOUR(int pix)
    {
        return 1 - pix;
    }

    // Freelist head: the CRACKEDGE ** of upstream.
    private sealed class FreeCracks
    {
        internal CRACKEDGE? head;
    }

    // scanedg.cpp: struct CrackPos.
    private struct CrackPos
    {
        internal FreeCracks free_cracks; // Freelist for fast allocation.
        internal int x;                  // Position of new edge.
        internal int y;
    }

    // scanedg.cpp: block_edges.
    // Extract edges from a PDBLK.
    internal static void block_edges(Image t_pix, PDBLK block, C_OUTLINE_IT outline_it)
    {
        ICOORD bleft;  // bounding box
        ICOORD tright;
        BLOCK_LINE_IT line_it = new BLOCK_LINE_IT(block); // line iterator

        Pix pix = t_pix.Pix!;
        int width = pix.Width;
        int height = pix.Height;
        int wpl = pix.Wpl;
        // lines in progress
        CRACKEDGE?[] ptrline = new CRACKEDGE?[width + 1];
        FreeCracks free_cracks = new FreeCracks();

        block.bounding_box(out bleft, out tright); // block box
        AssertHost(bleft.x() >= 0, "bleft.x() >= 0");
        AssertHost(bleft.y() >= 0, "bleft.y() >= 0");
        AssertHost(tright.x() <= width, "tright.x() <= width");
        AssertHost(tright.y() <= height, "tright.y() <= height");
        int block_width = tright.x() - bleft.x();
        for (int x = block_width; x >= 0; x--)
        {
            ptrline[x] = null; //  no lines in progress
        }

        byte[] bwline = new byte[width];

        const byte margin = WHITE_PIX;

        uint[] data = pix.Data;
        for (int y = tright.y() - 1; y >= bleft.y() - 1; y--)
        {
            if (y >= bleft.y() && y < tright.y())
            {
                // Get the binary pixels from the image.
                ReadOnlySpan<uint> line = data.AsSpan(wpl * (height - 1 - y), wpl);
                for (int x = 0; x < block_width; ++x)
                {
                    bwline[x] = (byte)(ArrayAccess.GetDataBit(line, x + bleft.x()) ^ 1);
                }
                make_margins(block, line_it, bwline, margin, bleft.x(), tright.x(), (short)y);
            }
            else
            {
                Array.Fill(bwline, margin, 0, block_width);
            }
            line_edges(bleft.x(), (short)y, (short)block_width, margin, bwline, ptrline, free_cracks,
                       outline_it);
        }

        free_crackedges(free_cracks.head); // really free them
    }

    // scanedg.cpp: make_margins.
    // Get an image line and set to margin non-text pixels.
    private static void make_margins(PDBLK block, BLOCK_LINE_IT line_it, byte[] pixels, byte margin,
                                     short left, short right, short y)
    {
        ICOORDELT_IT seg_it;

        if (block.poly_block() != null)
        {
            PB_LINE_IT lines = new PB_LINE_IT(block.poly_block()!);
            ICOORDELT_LIST segments = lines.get_line(y);
            if (!segments.Empty())
            {
                seg_it = new ICOORDELT_IT(segments);
                seg_it.MarkCyclePt();
                short start = seg_it.Data().x();
                short xext = seg_it.Data().y();
                for (short xindex = left; xindex < right; xindex++)
                {
                    if (xindex >= start && !seg_it.CycledList())
                    {
                        xindex = unchecked((short)(start + xext - 1));
                        seg_it.Forward();
                        start = seg_it.Data().x();
                        xext = seg_it.Data().y();
                    }
                    else
                    {
                        pixels[xindex - left] = margin;
                    }
                }
            }
            else
            {
                for (short xindex = left; xindex < right; xindex++)
                {
                    pixels[xindex - left] = margin;
                }
            }
        }
        else
        {
            short xext;  // of segment
            short start = line_it.get_line(y, out xext);
            for (short xindex = left; xindex < start; xindex++)
            {
                pixels[xindex - left] = margin;
            }
            for (int xindex = start + xext; xindex < right; xindex++)
            {
                pixels[xindex - left] = margin;
            }
        }
    }

    // scanedg.cpp: line_edges.
    // Scan a line for edges and update the edges in progress. When edges close into loops, send
    // them for approximation.
    private static void line_edges(short x, short y, short xext, int uppercolour, byte[] bwline,
                                   CRACKEDGE?[] prevline, FreeCracks free_cracks,
                                   C_OUTLINE_IT outline_it)
    {
        CrackPos pos = new CrackPos { free_cracks = free_cracks, x = x, y = y };
        int xmax;              // max x coord
        int prevcolour;        // of previous pixel
        CRACKEDGE? current;    // current h edge
        CRACKEDGE? newcurrent; // new h edge
        int bwpos = 0;         // index of the thresholded line
        int prev = 0;          // index of prevline

        xmax = x + xext;          // max allowable coord
        prevcolour = uppercolour; // forced plain margin
        current = null;           // nothing yet

        // do each pixel
        for (; pos.x < xmax; pos.x++, prev++)
        {
            int colour = bwline[bwpos++]; // current pixel
            if (prevline[prev] != null)
            {
                // changed above
                // change colour
                uppercolour = FLIP_COLOUR(uppercolour);
                if (colour == prevcolour)
                {
                    if (colour == uppercolour)
                    {
                        // finish a line
                        join_edges(current!, prevline[prev]!, free_cracks, outline_it);
                        current = null; // no edge now
                    }
                    else
                    {
                        // new horiz edge
                        current = h_edge(uppercolour - colour, prevline[prev], ref pos);
                    }
                    prevline[prev] = null; // no change this time
                }
                else
                {
                    if (colour == uppercolour)
                    {
                        prevline[prev] = v_edge(colour - prevcolour, prevline[prev], ref pos);
                        // 8 vs 4 connection
                    }
                    else if (colour == WHITE_PIX)
                    {
                        join_edges(current!, prevline[prev]!, free_cracks, outline_it);
                        current = h_edge(uppercolour - colour, null, ref pos);
                        prevline[prev] = v_edge(colour - prevcolour, current, ref pos);
                    }
                    else
                    {
                        newcurrent = h_edge(uppercolour - colour, prevline[prev], ref pos);
                        prevline[prev] = v_edge(colour - prevcolour, current, ref pos);
                        current = newcurrent; // right going h edge
                    }
                    prevcolour = colour; // remember new colour
                }
            }
            else
            {
                if (colour != prevcolour)
                {
                    current = v_edge(colour - prevcolour, current, ref pos);
                    prevline[prev] = current;
                    prevcolour = colour;
                }
                if (colour != uppercolour)
                {
                    current = h_edge(uppercolour - colour, current, ref pos);
                }
                else
                {
                    current = null; // no edge now
                }
            }
        }
        if (current != null)
        {
            // out of block
            if (prevline[prev] != null)
            {
                // got one to join to?
                join_edges(current, prevline[prev]!, free_cracks, outline_it);
                prevline[prev] = null; // tidy now
            }
            else
            {
                // fake vertical
                prevline[prev] = v_edge(FLIP_COLOUR(prevcolour) - prevcolour, current, ref pos);
            }
        }
        else if (prevline[prev] != null)
        {
            // continue fake
            prevline[prev] = v_edge(FLIP_COLOUR(prevcolour) - prevcolour, prevline[prev], ref pos);
        }
    }

    // scanedg.cpp: h_edge.
    // Create a new horizontal CRACKEDGE and join it to the given edge.
    private static CRACKEDGE h_edge(int sign, CRACKEDGE? join, ref CrackPos pos)
    {
        CRACKEDGE newpt; // return value

        if (pos.free_cracks.head != null)
        {
            newpt = pos.free_cracks.head;
            pos.free_cracks.head = newpt.next; // get one fast
        }
        else
        {
            newpt = new CRACKEDGE();
        }
        newpt.pos.set_y(unchecked((short)(pos.y + 1))); // coords of pt
        newpt.stepy = 0;                                // edge is horizontal

        if (sign > 0)
        {
            newpt.pos.set_x(unchecked((short)(pos.x + 1))); // start location
            newpt.stepx = -1;
            newpt.stepdir = 0;
        }
        else
        {
            newpt.pos.set_x(unchecked((short)pos.x)); // start location
            newpt.stepx = 1;
            newpt.stepdir = 2;
        }

        if (join == null)
        {
            newpt.next = newpt; // ptrs to other ends
            newpt.prev = newpt;
        }
        else
        {
            if (newpt.pos.x() + newpt.stepx == join.pos.x() && newpt.pos.y() == join.pos.y())
            {
                newpt.prev = join.prev; // update other ends
                newpt.prev!.next = newpt;
                newpt.next = join; // join up
                join.prev = newpt;
            }
            else
            {
                newpt.next = join.next; // update other ends
                newpt.next!.prev = newpt;
                newpt.prev = join; // join up
                join.next = newpt;
            }
        }
        return newpt;
    }

    // scanedg.cpp: v_edge.
    // Create a new vertical CRACKEDGE and join it to the given edge.
    private static CRACKEDGE v_edge(int sign, CRACKEDGE? join, ref CrackPos pos)
    {
        CRACKEDGE newpt; // return value

        if (pos.free_cracks.head != null)
        {
            newpt = pos.free_cracks.head;
            pos.free_cracks.head = newpt.next; // get one fast
        }
        else
        {
            newpt = new CRACKEDGE();
        }
        newpt.pos.set_x(unchecked((short)pos.x)); // coords of pt
        newpt.stepx = 0;                          // edge is vertical

        if (sign > 0)
        {
            newpt.pos.set_y(unchecked((short)pos.y)); // start location
            newpt.stepy = 1;
            newpt.stepdir = 3;
        }
        else
        {
            newpt.pos.set_y(unchecked((short)(pos.y + 1))); // start location
            newpt.stepy = -1;
            newpt.stepdir = 1;
        }

        if (join == null)
        {
            newpt.next = newpt; // ptrs to other ends
            newpt.prev = newpt;
        }
        else
        {
            if (newpt.pos.x() == join.pos.x() && newpt.pos.y() + newpt.stepy == join.pos.y())
            {
                newpt.prev = join.prev; // update other ends
                newpt.prev!.next = newpt;
                newpt.next = join; // join up
                join.prev = newpt;
            }
            else
            {
                newpt.next = join.next; // update other ends
                newpt.next!.prev = newpt;
                newpt.prev = join; // join up
                join.next = newpt;
            }
        }
        return newpt;
    }

    // scanedg.cpp: join_edges.
    // Join 2 edges together. Send the outline for approximation when a closed loop is formed.
    private static void join_edges(CRACKEDGE edge1, CRACKEDGE edge2, FreeCracks free_cracks,
                                   C_OUTLINE_IT outline_it)
    {
        if (edge1.pos.x() + edge1.stepx != edge2.pos.x() ||
            edge1.pos.y() + edge1.stepy != edge2.pos.y())
        {
            CRACKEDGE tempedge = edge1;
            edge1 = edge2; // swap around
            edge2 = tempedge;
        }

        if (edge1.next == edge2)
        {
            // already closed
            EdgLoop.complete_edge(edge1, outline_it);
            // attach freelist to end
            edge1.prev!.next = free_cracks.head;
            free_cracks.head = edge1; // and free list
        }
        else
        {
            // update opposite ends
            edge2.prev!.next = edge1.next;
            edge1.next!.prev = edge2.prev;
            edge1.next = edge2; // make joins
            edge2.prev = edge1;
        }
    }

    // scanedg.cpp: free_crackedges.
    // Really free the CRACKEDGEs by giving them back to delete. The managed heap has nothing to
    // release; the list is walked like upstream does.
    private static void free_crackedges(CRACKEDGE? start)
    {
        CRACKEDGE? current; // current edge to free
        CRACKEDGE? next;    // next one to free

        for (current = start; current != null; current = next)
        {
            next = current.next;
            current.next = null; // delete them all
        }
    }

    // errcode.h: ASSERT_HOST.
    private static void AssertHost(bool condition, string text)
    {
        if (!condition)
        {
            throw new TessErrorException("block_edges: ASSERT_HOST(" + text + ") failed.");
        }
    }
}
