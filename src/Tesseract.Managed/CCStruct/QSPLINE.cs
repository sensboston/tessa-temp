// Port of Tesseract 5.5.5 src/ccstruct/quspline.h and quspline.cpp: the quadratic spline (QSPLINE)
// that ROW uses for its baseline.
//
// Not ported (belongs to the line fitting task M3.5, which needs QLSQ):
// - QSPLINE::QSPLINE(int xstarts[], int segcount, int xpts[], int ypts[], int pointcount, int
//   degree), the least squares fit constructor.
// Not ported (never part of the recognition path):
// - Both QSPLINE::plot overloads: ScrollView and Pix drawing.
// - The destructor: the managed arrays are collected.
// - The move constructor and the move assignment: C# has no moves; the managed class is a
//   reference type and the copy constructor and operator= are the only copies.
//
// Notes on fidelity:
// - xcoords is int32_t and quadratics is an array of QUAD_COEFFS (a struct here), copied
//   element by element like memmove.
// - The friends make_first_baseline, make_holed_baseline and tweak_row_baseline (textord) read
//   segments, xcoords and quadratics directly; those members are internal here.

using System;
using Tesseract.CCUtil;

namespace Tesseract.CCStruct;

/// <summary>Quadratic spline: a list of segments with a quadratic each.</summary>
internal sealed class QSPLINE
{
    internal int segments;               // no of segments
    internal int[]? xcoords;             // no of coords
    internal QUAD_COEFFS[]? quadratics;  // spline pieces

    // quspline.h: QSPLINE::QSPLINE(), empty constructor.
    internal QSPLINE()
    {
        segments = 0;
        xcoords = null; // everything empty
        quadratics = null;
    }

    // quspline.cpp: QSPLINE::QSPLINE(int32_t count, int32_t *xstarts, double *coeffs).
    // Constructor to build a QSPLINE given the components used in the old code.
    internal QSPLINE(int count, int[] xstarts, double[] coeffs)
    {
        int index; // segment index

        // get memory
        xcoords = new int[count + 1];
        quadratics = new QUAD_COEFFS[count];
        segments = count;
        for (index = 0; index < segments; index++)
        {
            // copy them
            xcoords[index] = xstarts[index];
            quadratics[index] = new QUAD_COEFFS(coeffs[index * 3], (float)coeffs[index * 3 + 1],
                                                (float)coeffs[index * 3 + 2]);
        }
        // right edge
        xcoords[index] = xstarts[index];
    }

    // quspline.cpp: QSPLINE::QSPLINE(const QSPLINE &src), constructor to build a QSPLINE from another.
    internal QSPLINE(QSPLINE src)
    {
        segments = 0;
        xcoords = null;
        quadratics = null;
        operator_assign(src);
    }

    // quspline.cpp: QSPLINE::operator=(const QSPLINE &source). Copy a QSPLINE.
    internal QSPLINE operator_assign(QSPLINE source)
    {
        segments = source.segments;
        xcoords = new int[segments + 1];
        quadratics = new QUAD_COEFFS[segments];
        Array.Copy(source.xcoords!, xcoords, segments + 1);
        Array.Copy(source.quadratics!, quadratics, segments);
        return this;
    }

    // quspline.cpp: QSPLINE::step. Return the total of the step functions between the given coords.
    internal double step(double x1, double x2)
    {
        int index1;  // indices of coords
        int index2;
        double total; // total steps

        index1 = spline_index(x1);
        index2 = spline_index(x2);
        total = 0;
        while (index1 < index2)
        {
            total += (double)quadratics![index1 + 1].y((float)xcoords![index1 + 1]);
            total -= (double)quadratics[index1].y((float)xcoords[index1 + 1]);
            index1++; // next segment
        }
        return total; // total steps
    }

    // quspline.cpp: QSPLINE::y. Return the y value at the given x value.
    internal double y(double x)
    {
        int index; // segment index

        index = spline_index(x);
        // in correct segment; the double argument is converted to float like the C++ call
        return quadratics![index].y((float)x);
    }

    // quspline.cpp: QSPLINE::spline_index.
    // Return the index to the largest xcoord not greater than x.
    private int spline_index(double x)
    {
        int index;  // segment index
        int bottom; // bottom of range
        int top;    // top of range

        bottom = 0;
        top = segments;
        while (top - bottom > 1)
        {
            index = (top + bottom) / 2; // centre of range
            if (x >= xcoords![index])
            {
                bottom = index; // new min
            }
            else
            {
                top = index; // new max
            }
        }
        return bottom;
    }

    // quspline.cpp: QSPLINE::move. Reposition spline by vector.
    internal void move(ICOORD vec)
    {
        int segment; // index of segment
        short x_shift = vec.x();

        for (segment = 0; segment < segments; segment++)
        {
            xcoords![segment] += x_shift;
            quadratics![segment].move(vec);
        }
        xcoords![segment] += x_shift;
    }

    // quspline.cpp: QSPLINE::overlap.
    // Return true if spline2 overlaps this by no more than fraction less than the bounds of this.
    internal bool overlap(QSPLINE spline2, double fraction)
    {
        int leftlimit = xcoords![1];             // common left limit
        int rightlimit = xcoords[segments - 1];  // common right limit
        // or too non-overlap
        return !(spline2.segments < 3 ||
                 spline2.xcoords![1] > leftlimit + fraction * (rightlimit - leftlimit) ||
                 spline2.xcoords[spline2.segments - 1] <
                     rightlimit - fraction * (rightlimit - leftlimit));
    }

    // quspline.cpp: QSPLINE::extrapolate.
    // Extrapolates the spline linearly using the same gradient as the quadratic has at either end.
    internal void extrapolate(double gradient, int xmin, int xmax)
    {
        int segment;         // current segment of spline
        int dest_segment;    // dest index
        int[] xstarts;       // new boundaries
        QUAD_COEFFS[] quads; // new ones
        int increment;       // in size

        increment = xmin < xcoords![0] ? 1 : 0;
        if (xmax > xcoords[segments])
        {
            increment++;
        }
        if (increment == 0)
        {
            return;
        }
        xstarts = new int[segments + 1 + increment];
        quads = new QUAD_COEFFS[segments + increment];
        if (xmin < xcoords[0])
        {
            xstarts[0] = xmin;
            quads[0].a = 0;
            quads[0].b = (float)gradient;
            quads[0].c = (float)(y(xcoords[0]) - quads[0].b * xcoords[0]);
            dest_segment = 1;
        }
        else
        {
            dest_segment = 0;
        }
        for (segment = 0; segment < segments; segment++)
        {
            xstarts[dest_segment] = xcoords[segment];
            quads[dest_segment] = quadratics![segment];
            dest_segment++;
        }
        xstarts[dest_segment] = xcoords[segment];
        if (xmax > xcoords[segments])
        {
            quads[dest_segment].a = 0;
            quads[dest_segment].b = (float)gradient;
            quads[dest_segment].c = (float)(y(xcoords[segments]) - quads[dest_segment].b * xcoords[segments]);
            dest_segment++;
            xstarts[dest_segment] = xmax + 1;
        }
        segments = dest_segment;
        xcoords = xstarts;
        quadratics = quads;
    }
}
