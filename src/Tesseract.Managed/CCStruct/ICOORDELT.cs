using Tesseract.CCUtil;

namespace Tesseract.CCStruct;

// ICOORDELT, points.h: an ICOORD stored in an ELIST link.
internal sealed class ICOORDELT : IntrusiveForwardList<ICOORDELT>.Link
{
    internal ICOORD coord;

    // ICOORDELT::ICOORDELT, points.h.
    internal ICOORDELT(ICOORD value)
    {
        coord = value;
    }

    // ICOORDELT::ICOORDELT, points.h.
    internal ICOORDELT() { }

    // ICOORDELT::deep_copy, points.h.
    internal static ICOORDELT? deep_copy(ICOORDELT? source)
    {
        return source is null ? null : new ICOORDELT(source.coord);
    }
}
