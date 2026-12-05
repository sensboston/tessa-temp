// Port of the part of Tesseract 5.5.5 src/ccstruct/blobs.h that blobbox needs: TPOINT.
//
// The rest of blobs.h (EDGEPT, TBLOB, TESSLINE, TWERD, the normalization helpers and
// TPOINT::IsCrossed, diff, cross, dot, length2 and the operators) is a later task (M3.3) and is not
// part of this file. TDimension is int16_t upstream (tesstypes.h).

namespace Tesseract.CCStruct;

/// <summary>A point with 16-bit coordinates (blobs.h: TPOINT).</summary>
internal struct TPOINT
{
    internal short x; // absolute x coord.
    internal short y; // absolute y coord.

    // blobs.h: TPOINT::TPOINT(TDimension vx, TDimension vy).
    internal TPOINT(short vx, short vy)
    {
        x = vx;
        y = vy;
    }

    // blobs.h: TPOINT::TPOINT(const ICOORD &ic).
    internal TPOINT(ICOORD ic)
    {
        x = ic.x();
        y = ic.y();
    }
}
