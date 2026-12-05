// Helpers that build real TBLOBs and TWERDs for the tests.

using Tesseract.CCStruct;

namespace Tesseract.Tests.CCStruct;

internal static class TestBlobs
{
    // A circular list of EDGEPTs from the given points; returns the first node.
    internal static EDGEPT MakeCycle(params TPOINT[] points)
    {
        EDGEPT[] pts = new EDGEPT[points.Length];
        for (int i = 0; i < points.Length; ++i)
        {
            pts[i] = new EDGEPT();
            pts[i].pos = points[i];
        }
        for (int i = 0; i < points.Length; ++i)
        {
            pts[i].next = pts[(i + 1) % points.Length];
            pts[i].prev = pts[(i + points.Length - 1) % points.Length];
        }
        return pts[0];
    }

    // A blob with one rectangular outline: its bounding box is the given box.
    internal static TBLOB RectBlob(TBOX box)
    {
        EDGEPT cycle = MakeCycle(
            new TPOINT(box.left(), box.bottom()),
            new TPOINT(box.left(), box.top()),
            new TPOINT(box.right(), box.top()),
            new TPOINT(box.right(), box.bottom()));
        TBLOB blob = new TBLOB();
        blob.outlines = TESSLINE.BuildFromOutlineList(cycle);
        return blob;
    }

    // A word whose blobs are rectangles with the given boxes.
    internal static TWERD RectWord(params TBOX[] boxes)
    {
        TWERD word = new TWERD();
        foreach (TBOX box in boxes)
        {
            word.blobs.Add(RectBlob(box));
        }
        return word;
    }
}
