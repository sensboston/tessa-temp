// The geometry/state subset of Tesseract 5.5.5 ccstruct/blobbox.h used by underlin.
//
// BLOBNBOX keeps a C_BLOB and its cached bounds; TO_ROW keeps a baseline and sorted blob list;
// TO_BLOCK supplies rows and underline candidates. Stroke-width, neighbour, partition, and image
// operations are deferred to their owning textord milestones rather than stubbed here.

using System;
using System.Collections.Generic;

namespace Tesseract.CCStruct;

/// <summary>A textord blob wrapper with cached bounds.</summary>
internal sealed class BLOBNBOX
{
    private C_BLOB? cblob_ptr;
    private TBOX box;
    private int area;

    // blobbox.h: BLOBNBOX::BLOBNBOX(C_BLOB*).
    internal BLOBNBOX(C_BLOB sourceBlob)
    {
        ArgumentNullException.ThrowIfNull(sourceBlob);
        box = sourceBlob.bounding_box();
        cblob_ptr = sourceBlob;
        area = sourceBlob.area();
    }

    // blobbox.h: BLOBNBOX::bounding_box.
    internal TBOX bounding_box() => box;

    // blobbox.h: BLOBNBOX::cblob.
    internal C_BLOB? cblob() => cblob_ptr;

    // blobbox.h: BLOBNBOX::remove_cblob.
    internal C_BLOB? remove_cblob()
    {
        C_BLOB? result = cblob_ptr;
        cblob_ptr = null;
        return result;
    }

    // blobbox.h: BLOBNBOX::compute_bounding_box.
    internal void compute_bounding_box()
    {
        if (cblob_ptr == null)
        {
            throw new InvalidOperationException("BLOBNBOX has no C_BLOB from which to compute bounds.");
        }
        box = cblob_ptr.bounding_box();
    }

    // blobbox.h: BLOBNBOX::set_bounding_box.
    internal void set_bounding_box(TBOX newBox) => box = newBox;

    // blobbox.h: BLOBNBOX::enclosed_area.
    internal int enclosed_area() => area;
}

/// <summary>A text row with its fitted baseline and horizontally ordered blobs.</summary>
internal sealed class TO_ROW
{
    private readonly List<BLOBNBOX> blobs = new List<BLOBNBOX>();

    // blobbox.h: TO_ROW::baseline.
    internal QSPLINE baseline = new QSPLINE();

    // blobbox.h: row metrics used by most_overlapping_row.
    internal float xheight;
    internal float ascrise;
    internal float descdrop;

    // blobbox.h: TO_ROW::blob_list.
    internal List<BLOBNBOX> blob_list() => blobs;

    // blobbox.cpp: TO_ROW::insert_blob.
    internal void insert_blob(BLOBNBOX blob)
    {
        ArgumentNullException.ThrowIfNull(blob);
        int index = 0;
        while (index < blobs.Count && blobs[index].bounding_box().left() <= blob.bounding_box().left())
        {
            index++;
        }
        blobs.Insert(index, blob);
    }
}

/// <summary>A textord block's rows and blobs awaiting underline restoration.</summary>
internal sealed class TO_BLOCK
{
    private readonly List<TO_ROW> rows = new List<TO_ROW>();

    // blobbox.h: TO_BLOCK::underlines.
    internal List<BLOBNBOX> underlines { get; } = new List<BLOBNBOX>();

    // blobbox.h: TO_BLOCK::get_rows.
    internal List<TO_ROW> get_rows() => rows;

    // blobbox.h: TO_BLOCK::clear (the fields relevant to underlin).
    internal void clear()
    {
        underlines.Clear();
        rows.Clear();
    }
}
