// Differential test for TBLOB, TESSLINE, EDGEPT, TWERD, the polygonal approximation and DENORM
// (blobs.cpp, normalis.cpp) against the real upstream code (tests/native/blobs/harness.cpp).
//
// The harness runs block_edges over the synthetic page images of the werd harness and the binarized
// corpus pages, builds the C_BLOBs, approximates and normalizes them in many ways and dumps hashes of
// every EDGEPT, bounding box and transform result (floats by bits) in sections "S name count hash"
// (a long section is shortened to its first 12 and last 4 lines, the hash covers all of them). Then
// the standalone cases run: random polygons, IsCrossed, DENORM chains and maps, XHeightRange. This
// test repeats every step on the port and must write the identical lines. The scenario code is
// mirrored from the harness: keep both files in step. Where the harness draws random numbers, the
// order of the draws is the order of the statements here.
//
// TESS_BLOBS_EXPECTED names the harness output, TESS_WERD_REFERENCE the directory with the synthetic
// images, TESS_BINARIZE_REFERENCE the binarized corpus pages. In CI a missing reference is a
// failure; locally the test is skipped. TESS_BLOBS_FULL=1 (together with the harness variable
// BLOBS_FULL) writes every line of every section, for debugging a mismatch.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using Xunit.Abstractions;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using C_OUTLINE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>;

namespace Tesseract.Tests.CCStruct;

public sealed class BlobsDifferentialTests
{
    private const ulong kBasis = 14695981039346656037UL;
    private const int kMaxNonLinearArea = 90000;

    private readonly ITestOutputHelper output;

    public BlobsDifferentialTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    // ---- helpers mirrored from the harness ------------------------------------------------------

    private static bool full;

    private struct Rng
    {
        public ulong state;

        public uint Next()
        {
            unchecked
            {
                state = state * 6364136223846793005UL + 1442695040888963407UL;
            }
            return (uint)(state >> 33);
        }

        public int Ri(int n) => (int)(Next() % (uint)n);

        public int Range(int lo, int hi) => lo + Ri(hi - lo + 1);
    }

    // The x draw comes before the y draw, as in the harness.
    private static ICOORD RndVec(ref Rng g, int lo, int hi)
    {
        int x = g.Range(lo, hi);
        int y = g.Range(lo, hi);
        return new ICOORD((short)x, (short)y);
    }

    private static void Mix(ref ulong h, long v)
    {
        unchecked
        {
            h ^= (ulong)v;
            h *= 1099511628211UL;
        }
    }

    private static void Mixf(ref ulong h, float f)
    {
        Mix(ref h, (long)FBits(f));
    }

    private static uint FBits(float f) => BitConverter.SingleToUInt32Bits(f);

    private static string Hex64(ulong v) => v.ToString("x16", CultureInfo.InvariantCulture);

    private static string Hex32(uint v) => v.ToString("x8", CultureInfo.InvariantCulture);

    private static string N(long v) => v.ToString(CultureInfo.InvariantCulture);

    private static ulong HashLines(List<string> lines)
    {
        ulong h = kBasis;
        foreach (string s in lines)
        {
            foreach (char c in s)
            {
                Mix(ref h, (byte)c);
            }
            Mix(ref h, 10);
        }
        return h;
    }

    // A section: header with the count and the hash, then the lines (all, or the first 12 and last 4).
    private static void Emit(List<string> output, string name, List<string> lines)
    {
        output.Add("S " + name + " " + N(lines.Count) + " " + Hex64(HashLines(lines)));
        if (full || lines.Count <= 40)
        {
            output.AddRange(lines);
        }
        else
        {
            for (int i = 0; i < 12; ++i)
            {
                output.Add(lines[i]);
            }
            for (int i = lines.Count - 4; i < lines.Count; ++i)
            {
                output.Add(lines[i]);
            }
        }
    }

    private static string BoxText(TBOX b)
    {
        return N(b.left()) + "," + N(b.bottom()) + "," + N(b.right()) + "," + N(b.top());
    }

    private static string FcText(FCOORD f)
    {
        return Hex32(FBits(f.x())) + "," + Hex32(FBits(f.y()));
    }

    private static void MixBox(ref ulong h, TBOX b)
    {
        Mix(ref h, b.left());
        Mix(ref h, b.bottom());
        Mix(ref h, b.right());
        Mix(ref h, b.top());
    }

    // ---- hashes of the structures ---------------------------------------------------------------

    private static ulong DenormHash(DENORM d)
    {
        ulong h = kBasis;
        Mix(ref h, d.inverse_ ? 1 : 0);
        Mix(ref h, d.pix_ != null ? 1 : 0);
        if (d.block_ != null)
        {
            Mix(ref h, 1);
            Mixf(ref h, d.block_.re_rotation().x());
            Mixf(ref h, d.block_.re_rotation().y());
            Mixf(ref h, d.block_.classify_rotation().x());
            Mixf(ref h, d.block_.classify_rotation().y());
        }
        else
        {
            Mix(ref h, 0);
        }
        if (d.rotation_ != null)
        {
            Mix(ref h, 1);
            Mixf(ref h, d.rotation_.Value.x());
            Mixf(ref h, d.rotation_.Value.y());
        }
        else
        {
            Mix(ref h, 0);
        }
        if (d.x_map_ != null)
        {
            Mix(ref h, 1 + (long)d.x_map_.Length);
            foreach (float f in d.x_map_)
            {
                Mixf(ref h, f);
            }
        }
        else
        {
            Mix(ref h, 0);
        }
        if (d.y_map_ != null)
        {
            Mix(ref h, 1 + (long)d.y_map_.Length);
            foreach (float f in d.y_map_)
            {
                Mixf(ref h, f);
            }
        }
        else
        {
            Mix(ref h, 0);
        }
        Mixf(ref h, d.x_origin_);
        Mixf(ref h, d.y_origin_);
        Mixf(ref h, d.x_scale_);
        Mixf(ref h, d.y_scale_);
        Mixf(ref h, d.final_xshift_);
        Mixf(ref h, d.final_yshift_);
        if (d.predecessor_ != null)
        {
            Mix(ref h, 1);
            Mix(ref h, unchecked((long)DenormHash(d.predecessor_)));
        }
        else
        {
            Mix(ref h, 0);
        }
        return h;
    }

    private static void MixEdgept(ref ulong h, EDGEPT pt)
    {
        Mix(ref h, pt.pos.x);
        Mix(ref h, pt.pos.y);
        Mix(ref h, pt.vec.x);
        Mix(ref h, pt.vec.y);
        Mix(ref h, pt.is_hidden ? 1 : 0);
        Mix(ref h, pt.runlength);
        Mix(ref h, pt.dir);
        Mix(ref h, pt.@fixed ? 1 : 0);
        Mix(ref h, pt.start_step);
        Mix(ref h, pt.step_count);
        if (pt.src_outline != null)
        {
            Mix(ref h, 1);
            Mix(ref h, pt.src_outline.start_pos().x());
            Mix(ref h, pt.src_outline.start_pos().y());
            Mix(ref h, pt.src_outline.pathlength());
        }
        else
        {
            Mix(ref h, 0);
        }
    }

    private static ulong TesslineHash(TESSLINE o)
    {
        ulong h = kBasis;
        Mix(ref h, o.topleft.x);
        Mix(ref h, o.topleft.y);
        Mix(ref h, o.botright.x);
        Mix(ref h, o.botright.y);
        Mix(ref h, o.start.x);
        Mix(ref h, o.start.y);
        Mix(ref h, o.is_hole ? 1 : 0);
        int count = 0;
        if (o.loop != null)
        {
            EDGEPT pt = o.loop;
            do
            {
                MixEdgept(ref h, pt);
                ++count;
                pt = pt.next!;
            }
            while (pt != o.loop);
        }
        Mix(ref h, count);
        return h;
    }

    private static ulong TblobHash(TBLOB b)
    {
        ulong h = kBasis;
        int n = 0;
        for (TESSLINE? o = b.outlines; o != null; o = o.next)
        {
            Mix(ref h, unchecked((long)TesslineHash(o)));
            ++n;
        }
        Mix(ref h, n);
        return h;
    }

    private static ulong TblobFullHash(TBLOB b)
    {
        ulong h = TblobHash(b);
        Mix(ref h, unchecked((long)DenormHash(b.denorm())));
        return h;
    }

    private static ulong TwerdHash(TWERD w)
    {
        ulong h = kBasis;
        Mix(ref h, w.latin_script ? 1 : 0);
        Mix(ref h, w.blobs.Count);
        foreach (TBLOB? b in w.blobs)
        {
            Mix(ref h, unchecked((long)TblobFullHash(b!)));
        }
        return h;
    }

    private static ulong CoordsHash(List<List<int>> c)
    {
        ulong h = kBasis;
        Mix(ref h, c.Count);
        foreach (List<int> v in c)
        {
            Mix(ref h, v.Count);
            foreach (int x in v)
            {
                Mix(ref h, x);
            }
        }
        return h;
    }

    // Transforms of 6 probe points through every transform function of the DENORM.
    private static ulong ProbeHash(DENORM d, TBOX box, ref Rng g)
    {
        ulong h = kBasis;
        DENORM root = d.RootDenorm();
        for (int i = 0; i < 6; ++i)
        {
            int ix = g.Range(box.left() - 10, box.right() + 10);
            int iy = g.Range(box.bottom() - 10, box.top() + 10);
            int dx = g.Ri(8);
            int dy = g.Ri(8);
            TPOINT t = new TPOINT((short)ix, (short)iy);
            FCOORD f = new FCOORD(ix + dx * 0.125f, iy + dy * 0.125f);
            TPOINT r;
            FCOORD fr;
            d.LocalNormTransform(t, out r);
            Mix(ref h, r.x);
            Mix(ref h, r.y);
            d.LocalNormTransform(f, out fr);
            Mixf(ref h, fr.x());
            Mixf(ref h, fr.y());
            d.NormTransform(null, t, out r);
            Mix(ref h, r.x);
            Mix(ref h, r.y);
            d.NormTransform(null, f, out fr);
            Mixf(ref h, fr.x());
            Mixf(ref h, fr.y());
            d.NormTransform(root, f, out fr);
            Mixf(ref h, fr.x());
            Mixf(ref h, fr.y());
            d.LocalDenormTransform(t, out r);
            Mix(ref h, r.x);
            Mix(ref h, r.y);
            d.LocalDenormTransform(f, out fr);
            Mixf(ref h, fr.x());
            Mixf(ref h, fr.y());
            d.DenormTransform(null, t, out r);
            Mix(ref h, r.x);
            Mix(ref h, r.y);
            d.DenormTransform(null, f, out fr);
            Mixf(ref h, fr.x());
            Mixf(ref h, fr.y());
            d.DenormTransform(d, f, out fr);
            Mixf(ref h, fr.x());
            Mixf(ref h, fr.y());
            d.DenormTransform(root, f, out fr);
            Mixf(ref h, fr.x());
            Mixf(ref h, fr.y());
        }
        return h;
    }

    // ---- helpers ---------------------------------------------------------------------------------

    private static void CopyOutlines(C_OUTLINE_LIST src, C_OUTLINE_LIST dest)
    {
        C_OUTLINE_IT from = new C_OUTLINE_IT(src);
        C_OUTLINE_IT to = new C_OUTLINE_IT(dest);
        for (from.MarkCyclePt(); !from.CycledList(); from.Forward())
        {
            to.AddToEnd(C_OUTLINE.deep_copy(from.Data()));
        }
    }

    private static readonly FCOORD[] kRotations =
    {
        new FCOORD(0.0f, 1.0f), new FCOORD(-1.0f, 0.0f), new FCOORD(0.0f, -1.0f),
        new FCOORD(1.0f, 0.0f), new FCOORD(0.8f, 0.6f)
    };

    private static readonly float[] kScales = { 0.5f, 0.75f, 1.25f, 2.0f, 0.3333333f };
    private static readonly float[] kShifts = { 0.0f, -3.5f, 2.0f, 10.25f };

    // Three blocks: no rotation, a re-rotation with a classification rotation of +90 degrees, and one
    // with -90 degrees.
    private sealed class Blocks
    {
        internal readonly BLOCK[] b = new BLOCK[3];

        internal Blocks()
        {
            for (int i = 0; i < 3; ++i)
            {
                b[i] = new BLOCK("blk", true, 0, 0, 0, 0, 100, 100);
            }
            b[1].set_re_rotation(new FCOORD(0.8f, -0.6f));
            b[1].set_classify_rotation(new FCOORD(0.0f, 1.0f));
            b[2].set_re_rotation(new FCOORD(0.0f, 1.0f));
            b[2].set_classify_rotation(new FCOORD(0.0f, -1.0f));
        }
    }

    // A row with one spline segment under the box.
    private static ROW MakeRow(TBOX box, ref Rng g)
    {
        int[] xstarts = { box.left() - 20, box.right() + 20 };
        int ia = g.Ri(5);
        int ib = g.Range(-3, 3);
        int ic = g.Ri(5);
        double[] coeffs = { (ia - 2) * 2e-5, ib / 16.0, (double)(box.bottom() + ic) };
        int xh = g.Range(8, 60);
        float x_height = xh / 2.0f;
        return new ROW(1, xstarts, coeffs, x_height, 5.0f, -3.0f, 1, 10);
    }

    // ---- the scenario of one image ---------------------------------------------------------------

    // Edges, moments and the precise box of a blob in the state it is in.
    private static string EdgeLine(TBLOB t)
    {
        TBOX box = t.bounding_box();
        int len = t.ComputeMoments(out FCOORD center, out FCOORD second);
        t.GetPreciseBoundingBox(out TBOX precise);
        List<List<int>> xc = new List<List<int>>();
        List<List<int>> yc = new List<List<int>>();
        t.GetEdgeCoords(box, xc, yc);
        return BoxText(box) + " " + N(len) + " " + FcText(center) + " " + FcText(second) + " " +
               BoxText(precise) + " " + Hex64(CoordsHash(xc)) + " " + Hex64(CoordsHash(yc));
    }

    private static List<string> RunImage(string key, Pix bin, ulong seed)
    {
        List<string> output = new List<string>();
        int w = bin.Width;
        int h = bin.Height;
        PDBLK blk = new PDBLK(0, 0, (short)w, (short)h);
        C_OUTLINE_LIST baseList = new C_OUTLINE_LIST();
        C_OUTLINE_IT it = new C_OUTLINE_IT(baseList);
        ScanEdg.block_edges(new Image(bin), blk, it);
        int n = baseList.Length();
        output.Add("I " + key + " " + N(w) + " " + N(h) + " " + N(n));
        Rng g = new Rng { state = unchecked(seed * 0x9E3779B97F4A7C15UL + 0xABCDEFUL) };
        g.Next();
        g.Next();

        C_BLOB_LIST good = new C_BLOB_LIST();
        {
            C_OUTLINE_LIST ol = new C_OUTLINE_LIST();
            CopyOutlines(baseList, ol);
            C_BLOB_LIST bad = new C_BLOB_LIST();
            C_BLOB_IT gi = new C_BLOB_IT(good);
            C_BLOB_IT bi = new C_BLOB_IT(bad);
            C_BLOB.ConstructBlobsFromOutlines(true, ol, gi, bi);
        }
        List<C_BLOB> blobs = new List<C_BLOB>();
        {
            C_BLOB_IT bit = new C_BLOB_IT(good);
            for (bit.MarkCyclePt(); !bit.CycledList(); bit.Forward())
            {
                blobs.Add(bit.Data());
            }
        }
        int nb = blobs.Count;

        // A grey image: edge offsets with sub-pixel positions for about a third of the blobs.
        {
            Pix grey = Pix.Create(w, h, 8);
            Rng gn = new Rng { state = unchecked(seed * 0x2545F4914F6CDD1DUL + 77UL) };
            for (int y = 0; y < h; ++y)
            {
                for (int x = 0; x < w; ++x)
                {
                    bin.GetPixel(x, y, out uint bit);
                    int noise = (int)(gn.Next() % 41) - 20;
                    grey.SetPixel(x, y, (uint)((bit != 0 ? 30 : 220) + noise));
                }
            }
            Image greyImage = new Image(grey);
            foreach (C_BLOB b in blobs)
            {
                if (g.Ri(3) == 0)
                {
                    b.ComputeEdgeOffsets(128, greyImage);
                }
            }
        }

        // PolygonalCopy of every blob.
        for (int detail = 0; detail < 2; ++detail)
        {
            List<string> lines = new List<string>();
            for (int i = 0; i < nb; ++i)
            {
                TBLOB t = TBLOB.PolygonalCopy(detail != 0, blobs[i]);
                lines.Add(N(i) + " " + N(t.NumOutlines()) + " " + BoxText(t.bounding_box()) + " " +
                          N(t.BBArea()) + " " + Hex64(TblobFullHash(t)));
            }
            Emit(output, detail != 0 ? "poly_detail" : "poly_plain", lines);
        }

        // The sample of blobs for the heavier operations.
        List<int> sample = new List<int>();
        {
            int stride = Math.Max(1, nb / 60);
            for (int i = 0; i < nb; i += stride)
            {
                sample.Add(i);
            }
        }

        Blocks blocks = new Blocks();

        // Operations on single blobs.
        {
            List<string> lines = new List<string>();
            int k = 0;
            foreach (int s in sample)
            {
                TBLOB t = TBLOB.PolygonalCopy(k % 2 == 0, blobs[s]);
                for (int step = 0; step < 6; ++step)
                {
                    int op = g.Ri(8);
                    ulong extra = kBasis;
                    if (op == 0)
                    {
                        FCOORD rot = kRotations[g.Ri(5)];
                        t.Rotate(rot);
                    }
                    else if (op == 1)
                    {
                        ICOORD vec = RndVec(ref g, -40, 40);
                        t.Move(vec);
                    }
                    else if (op == 2)
                    {
                        float factor = kScales[g.Ri(5)];
                        t.Scale(factor);
                    }
                    else if (op == 3)
                    {
                        for (TESSLINE? o = t.outlines; o != null; o = o.next)
                        {
                            EDGEPT pt = o.loop!;
                            do
                            {
                                if (g.Ri(4) == 0)
                                {
                                    pt.Hide();
                                }
                                pt = pt.next!;
                            }
                            while (pt != o.loop);
                        }
                        t.ComputeBoundingBoxes();
                    }
                    else if (op == 4)
                    {
                        for (TESSLINE? o = t.outlines; o != null; o = o.next)
                        {
                            EDGEPT pt = o.loop!;
                            do
                            {
                                pt.Reveal();
                                pt = pt.next!;
                            }
                            while (pt != o.loop);
                        }
                        t.ComputeBoundingBoxes();
                    }
                    else if (op == 5)
                    {
                        TBOX box = t.bounding_box();
                        for (int i = 0; i < 8; ++i)
                        {
                            int x1 = g.Range(box.left() - 3, box.right() + 3);
                            int y1 = g.Range(box.bottom() - 3, box.top() + 3);
                            int x2 = g.Range(box.left() - 3, box.right() + 3);
                            int y2 = g.Range(box.bottom() - 3, box.top() + 3);
                            TPOINT p1 = new TPOINT((short)x1, (short)y1);
                            TPOINT p2 = new TPOINT((short)x2, (short)y2);
                            Mix(ref extra, t.Contains(p1) ? 1 : 0);
                            Mix(ref extra, t.SegmentCrossesOutline(p1, p2) ? 1 : 0);
                            Mix(ref extra, TPOINT.IsCrossed(p1, p2, new TPOINT(0, 0), new TPOINT((short)x1, (short)y2)) ? 1 : 0);
                        }
                        for (TESSLINE? o = t.outlines; o != null; o = o.next)
                        {
                            int vx = g.Range(0, 3);
                            int vy = g.Range(1, 5);
                            TPOINT vertical = new TPOINT((short)vx, (short)vy);
                            o.MinMaxCrossProduct(vertical, out int mn, out int mx);
                            Mix(ref extra, mn);
                            Mix(ref extra, mx);
                            Mix(ref extra, o.BBArea());
                            Mix(ref extra, o.SameBox(o) ? 1 : 0);
                            Mix(ref extra, o.SameOutlineCycle(o) ? 1 : 0);
                        }
                    }
                    else if (op == 6)
                    {
                        for (TESSLINE? o = t.outlines; o != null; o = o.next)
                        {
                            EDGEPT pt = o.loop!;
                            int steps = g.Ri(5);
                            EDGEPT end = pt;
                            for (int i = 0; i < steps; ++i)
                            {
                                end = end.next!;
                            }
                            TBOX sb = pt.SegmentBox(end);
                            MixBox(ref extra, sb);
                            Mix(ref extra, pt.SegmentArea(end));
                            int minp = g.Range(1, 6);
                            Mix(ref extra, pt.ShortNonCircularSegment(minp, end) ? 1 : 0);
                            int xf = g.Range(1, 4);
                            Mix(ref extra, pt.WeightedDistance(end, xf));
                            Mix(ref extra, pt.EqualPos(end) ? 1 : 0);
                            EDGEPT copy = new EDGEPT(pt);
                            MixEdgept(ref extra, copy);
                            Mix(ref extra, copy.next == null && copy.prev == null ? 1 : 0);
                            EDGEPT best = o.FindBestStartPt();
                            int index = 0;
                            for (EDGEPT p = o.loop!; p != best; p = p.next!)
                            {
                                ++index;
                            }
                            Mix(ref extra, index);
                            pt.MarkChop();
                            Mix(ref extra, pt.IsChopPt() ? 1 : 0);
                            pt.dir = 0;
                        }
                    }
                    else
                    {
                        TBLOB copy = new TBLOB(t);
                        Mix(ref extra, unchecked((long)TblobFullHash(copy)));
                        Mix(ref extra, copy.NumOutlines());
                        TBLOB shallow = TBLOB.ShallowCopy(t);
                        Mix(ref extra, unchecked((long)TblobFullHash(shallow)));
                        TBLOB assigned = new TBLOB();
                        assigned.operator_assign(t);
                        Mix(ref extra, unchecked((long)TblobFullHash(assigned)));
                    }
                    lines.Add(N(k) + " " + N(op) + " " + Hex64(TblobFullHash(t)) + " " + Hex64(extra));
                }
                ++k;
            }
            Emit(output, "tess_ops", lines);
        }

        // Edge features: moments, precise box and edge coords, as the blob is, normalized, and
        // rotated for classification.
        {
            List<string> lines = new List<string>();
            int k = 0;
            foreach (int s in sample)
            {
                for (int detail = 0; detail < 2; ++detail)
                {
                    TBLOB t = TBLOB.PolygonalCopy(detail != 0, blobs[s]);
                    string line = N(k) + " " + N(detail) + " a " + EdgeLine(t);
                    lines.Add(line);
                    int bi = g.Range(0, 2);
                    BLOCK block = blocks.b[bi];
                    TBOX box = t.bounding_box();
                    int xh = g.Range(10, 50);
                    int inv = g.Ri(2);
                    float scale = (float)DENORM.kBlnXHeight / xh;
                    t.Normalize(block, null, null, (float)box.x_middle(), (float)box.bottom(), scale, scale, 0.0f,
                                (float)DENORM.kBlnBaselineOffset, inv != 0, null);
                    lines.Add(N(k) + " " + N(detail) + " b " + N(bi) + " " + Hex64(TblobFullHash(t)) + " " +
                              EdgeLine(t));
                    TBLOB? rotated = t.ClassifyNormalizeIfNeeded();
                    if (rotated != null)
                    {
                        lines.Add(N(k) + " " + N(detail) + " c " + Hex64(TblobFullHash(rotated)) + " " +
                                  EdgeLine(rotated));
                        lines.Add(N(k) + " " + N(detail) + " d " +
                                  Hex64(ProbeHash(rotated.denorm(), rotated.bounding_box(), ref g)));
                    }
                    else
                    {
                        lines.Add(N(k) + " " + N(detail) + " c none");
                    }
                }
                ++k;
            }
            Emit(output, "edges", lines);
        }

        // Non-linear normalization from the edge coordinates.
        {
            List<string> lines = new List<string>();
            int k = 0;
            foreach (int s in sample)
            {
                TBLOB t = TBLOB.PolygonalCopy(true, blobs[s]);
                t.Normalize(null, null, null, 0.0f, 0.0f, 1.0f, 1.0f, 0.0f, 0.0f, false, null);
                TBOX box = t.bounding_box();
                if ((long)box.width() * box.height() <= kMaxNonLinearArea)
                {
                    List<List<int>> xc = new List<List<int>>();
                    List<List<int>> yc = new List<List<int>>();
                    t.GetEdgeCoords(box, xc, yc);
                    DENORM d = new DENORM();
                    DENORM? pred = (k % 2 == 0) ? null : t.denorm();
                    int tw = g.Range(20, 200);
                    int th = g.Range(20, 200);
                    int fx = g.Range(-20, 20);
                    int fy = g.Range(-20, 20);
                    d.SetupNonLinear(pred, box, (float)tw, (float)th, (float)fx, (float)fy, xc, yc);
                    DENORM copy = new DENORM(d);
                    DENORM assigned = new DENORM();
                    assigned.operator_assign(d);
                    ulong hd = DenormHash(d);
                    ulong pd = ProbeHash(d, box, ref g);
                    ulong hc = DenormHash(copy);
                    ulong pc = ProbeHash(copy, box, ref g);
                    lines.Add(N(k) + " " + BoxText(box) + " " + Hex64(hd) + " " + Hex64(pd) + " " + Hex64(hc) +
                              " " + Hex64(pc) + " " + Hex64(DenormHash(assigned)));
                }
                else
                {
                    lines.Add(N(k) + " big");
                }
                ++k;
            }
            Emit(output, "nonlinear", lines);
        }

        // Words: TWERD::PolygonalCopy, BLNormalize, MergeBlobs, copies and outline operations.
        {
            List<string> lines = new List<string>();
            int pos = 0;
            int word_index = 0;
            while (pos < nb && word_index < 120)
            {
                int size = g.Range(1, 6);
                size = Math.Min(size, nb - pos);
                C_BLOB_LIST group = new C_BLOB_LIST();
                C_BLOB_IT git = new C_BLOB_IT(group);
                for (int i = 0; i < size; ++i)
                {
                    git.AddToEnd(C_BLOB.deep_copy(blobs[pos + i]));
                }
                pos += size;
                int blanks = g.Range(0, 3);
                WERD word = new WERD(group, (byte)blanks, "w");
                bool latin = g.Ri(2) == 0;
                word.set_flag(WERD_FLAGS.W_SCRIPT_IS_LATIN, latin);
                int detail = g.Ri(2);
                TWERD tw = TWERD.PolygonalCopy(detail != 0, word);
                TBOX wbox = tw.bounding_box();
                lines.Add("w" + N(word_index) + " " + N(tw.NumBlobs()) + " " + N(tw.latin_script ? 1 : 0) + " " +
                          BoxText(wbox) + " " + Hex64(TwerdHash(tw)));

                // BLNormalize variants.
                for (int v = 0; v < 4; ++v)
                {
                    TWERD t2 = new TWERD(tw);
                    ROW row = MakeRow(wbox, ref g);
                    bool use_row = v % 2 == 0;
                    int bi = g.Range(0, 3);
                    BLOCK? block = bi == 3 ? null : blocks.b[bi];
                    int inv = g.Ri(2);
                    int xh = g.Range(8, 60);
                    float x_height = xh / 2.0f;
                    float shift = kShifts[g.Ri(4)];
                    bool numeric = g.Ri(3) == 0;
                    bool use_box = g.Ri(3) == 0;
                    int grow = g.Range(0, 10);
                    bool use_wd = g.Ri(2) == 0;
                    TBOX nbox = wbox;
                    nbox.pad(grow, grow / 2);
                    DENORM wd = new DENORM();
                    t2.BLNormalize(block, use_row ? row : null, null, inv != 0, x_height, shift, numeric,
                                   use_box ? nbox : null, use_wd ? wd : null);
                    ulong ph = kBasis;
                    foreach (TBLOB? b in t2.blobs)
                    {
                        Mix(ref ph, unchecked((long)ProbeHash(b!.denorm(), b.bounding_box(), ref g)));
                    }
                    string wd_text = use_wd ? Hex64(DenormHash(wd)) + " " + Hex64(ProbeHash(wd, wbox, ref g)) : "nowd";
                    lines.Add("bln " + N(word_index) + " " + N(v) + " " + Hex64(TwerdHash(t2)) + " " +
                              Hex64(ph) + " " + wd_text);
                }

                // MergeBlobs, ComputeBoundingBoxes, copies.
                {
                    TWERD t3 = new TWERD(tw);
                    int nblobs = (int)t3.NumBlobs();
                    int start = g.Ri(nblobs + 1);
                    int end = g.Ri(nblobs + 3);
                    t3.MergeBlobs((uint)start, (uint)end);
                    t3.ComputeBoundingBoxes();
                    TWERD assigned = new TWERD();
                    assigned.operator_assign(t3);
                    lines.Add("merge " + N(word_index) + " " + N(start) + " " + N(end) + " " + N(t3.NumBlobs()) +
                              " " + BoxText(t3.bounding_box()) + " " + Hex64(TwerdHash(t3)) + " " +
                              Hex64(TwerdHash(assigned)));
                }

                // divisible_blob, divide_blobs, EliminateDuplicateOutlines.
                if (tw.NumBlobs() >= 2)
                {
                    for (int italic = 0; italic < 2; ++italic)
                    {
                        TWERD t4 = new TWERD(tw);
                        t4.MergeBlobs(0, t4.NumBlobs());
                        TBLOB merged = t4.blobs[0]!;
                        TPOINT loc = new TPOINT(7, 9);
                        bool divisible = BlobsFunctions.divisible_blob(merged, italic != 0, ref loc);
                        string text = N(divisible ? 1 : 0) + " " + N(loc.x) + "," + N(loc.y);
                        if (divisible)
                        {
                            TBLOB other = new TBLOB();
                            BlobsFunctions.divide_blobs(merged, other, italic != 0, loc);
                            text += " " + Hex64(TblobHash(merged)) + " " + Hex64(TblobHash(other)) + " " +
                                    N(merged.NumOutlines()) + " " + N(other.NumOutlines());
                        }
                        lines.Add("divide " + N(word_index) + " " + N(italic) + " " + text);
                    }
                    {
                        TWERD t5 = new TWERD(tw);
                        t5.MergeBlobs(0, t5.NumBlobs());
                        TBLOB merged = t5.blobs[0]!;
                        // Duplicates that walk the same cycle, rooted at another point of it.
                        TESSLINE? o = merged.outlines;
                        while (o != null)
                        {
                            TESSLINE? following = o.next;
                            if (g.Ri(2) == 0)
                            {
                                TESSLINE dup = new TESSLINE();
                                dup.topleft = o.topleft;
                                dup.botright = o.botright;
                                dup.is_hole = true;
                                dup.loop = o.loop!.next;
                                dup.next = following;
                                o.next = dup;
                            }
                            o = following;
                        }
                        int before = merged.NumOutlines();
                        merged.EliminateDuplicateOutlines();
                        lines.Add("dups " + N(word_index) + " " + N(before) + " " + N(merged.NumOutlines()) + " " +
                                  Hex64(TblobHash(merged)));
                    }
                    {
                        TWERD t6 = new TWERD(tw);
                        t6.blobs.Reverse();
                        for (int i = 0; i + 1 < t6.blobs.Count; ++i)
                        {
                            t6.blobs[i]!.CorrectBlobOrder(t6.blobs[i + 1]!);
                        }
                        lines.Add("order " + N(word_index) + " " + Hex64(TwerdHash(t6)));
                    }
                }
                ++word_index;
            }
            Emit(output, "words", lines);
        }
        output.Add("ENDIMAGE");
        return output;
    }

    // ---- standalone cases ------------------------------------------------------------------------

    // A random polygon as a circular list of EDGEPTs.
    private static EDGEPT RandomCycle(ref Rng g, int cx, int cy, int radius)
    {
        int count = g.Range(3, 12);
        List<EDGEPT> pts = new List<EDGEPT>();
        for (int i = 0; i < count; ++i)
        {
            EDGEPT pt = new EDGEPT();
            int dx = g.Range(-radius, radius);
            int dy = g.Range(-radius, radius);
            pt.pos.x = (short)(cx + dx);
            pt.pos.y = (short)(cy + dy);
            pts.Add(pt);
        }
        for (int i = 0; i < count; ++i)
        {
            pts[i].next = pts[(i + 1) % count];
            pts[i].prev = pts[(i + count - 1) % count];
        }
        return pts[0];
    }

    private static List<string> RunPolygons()
    {
        List<string> output = new List<string> { "POLYGONS" };
        Rng g = new Rng { state = 0xC0FFEEUL };
        Blocks blocks = new Blocks();
        List<string> lines = new List<string>();
        for (int i = 0; i < 240; ++i)
        {
            TBLOB t = new TBLOB();
            int outlines = g.Range(1, 3);
            int radius = g.Range(4, 60);
            TESSLINE? tail = null;
            for (int o = 0; o < outlines; ++o)
            {
                int cx = g.Range(-40, 40);
                int cy = g.Range(-40, 40);
                EDGEPT cycle = RandomCycle(ref g, cx, cy, radius);
                TESSLINE line = TESSLINE.BuildFromOutlineList(cycle);
                line.is_hole = g.Ri(4) == 0;
                if (tail == null)
                {
                    t.outlines = line;
                }
                else
                {
                    tail.next = line;
                }
                tail = line;
            }
            string text = N(i) + " " + Hex64(TblobFullHash(t)) + " " + EdgeLine(t);
            // Normalized in several ways, then edges again.
            int bi = g.Range(0, 2);
            TBOX box = t.bounding_box();
            int xh = g.Range(10, 50);
            float scale = (float)DENORM.kBlnXHeight / xh;
            FCOORD rot = kRotations[g.Ri(5)];
            bool use_rot = g.Ri(2) == 0;
            t.Normalize(blocks.b[bi], use_rot ? rot : null, null, (float)box.x_middle(),
                        (float)box.y_middle(), scale, scale, 0.0f,
                        (float)DENORM.kBlnBaselineOffset, g.Ri(2) == 0, null);
            text += " | " + Hex64(TblobFullHash(t)) + " " + EdgeLine(t);
            TBLOB? rotated = t.ClassifyNormalizeIfNeeded();
            if (rotated != null)
            {
                text += " | " + Hex64(TblobFullHash(rotated)) + " " + EdgeLine(rotated);
                text += " " + Hex64(ProbeHash(rotated.denorm(), rotated.bounding_box(), ref g));
            }
            // Hidden points change the boxes.
            for (TESSLINE? o = t.outlines; o != null; o = o.next)
            {
                EDGEPT pt = o.loop!;
                do
                {
                    if (g.Ri(3) == 0)
                    {
                        pt.Hide();
                    }
                    pt = pt.next!;
                }
                while (pt != o.loop);
            }
            t.ComputeBoundingBoxes();
            text += " | " + Hex64(TblobHash(t)) + " " + EdgeLine(t);
            // Divisible and duplicate outlines.
            TPOINT loc = new TPOINT(1, 2);
            bool divisible = BlobsFunctions.divisible_blob(t, g.Ri(2) == 0, ref loc);
            text += " | " + N(divisible ? 1 : 0) + " " + N(loc.x) + "," + N(loc.y);
            lines.Add(text);
        }
        Emit(output, "polygons", lines);
        return output;
    }

    private static List<string> RunCrossed()
    {
        List<string> output = new List<string> { "CROSSED" };
        Rng g = new Rng { state = 0xBADF00DUL };
        List<string> lines = new List<string>();
        ulong h = kBasis;
        int crossed = 0;
        for (int i = 0; i < 4000; ++i)
        {
            int range = (i % 2 == 0) ? 6 : 200;
            short[] c = new short[8];
            for (int k = 0; k < 8; ++k)
            {
                c[k] = (short)g.Range(-range, range);
            }
            bool r = TPOINT.IsCrossed(new TPOINT(c[0], c[1]), new TPOINT(c[2], c[3]), new TPOINT(c[4], c[5]),
                                      new TPOINT(c[6], c[7]));
            Mix(ref h, r ? 1 : 0);
            crossed += r ? 1 : 0;
            if (i % 400 == 399)
            {
                lines.Add(N(i) + " " + N(crossed) + " " + Hex64(h));
            }
        }
        Emit(output, "crossed", lines);
        return output;
    }

    // The cases of unittest/denorm_test.cc, with the transform results.
    private static List<string> RunDenormCases()
    {
        List<string> output = new List<string> { "DENORM_CASES" };
        List<string> lines = new List<string>();
        void Check(string name, DENORM denorm, TPOINT src, bool local)
        {
            TPOINT normed;
            if (local)
            {
                denorm.LocalNormTransform(src, out normed);
            }
            else
            {
                denorm.NormTransform(null, src, out normed);
            }
            TPOINT denormed;
            if (local)
            {
                denorm.LocalDenormTransform(normed, out denormed);
            }
            else
            {
                denorm.DenormTransform(null, normed, out denormed);
            }
            lines.Add(name + " " + N(src.x) + "," + N(src.y) + " " + N(normed.x) + "," + N(normed.y) + " " +
                      N(denormed.x) + "," + N(denormed.y));
        }
        {
            DENORM denorm = new DENORM();
            denorm.SetupNormalization(null, null, null, 1000.0f, 2000.0f, 2.0f, 3.0f, 0.0f,
                                      (float)DENORM.kBlnBaselineOffset);
            Check("none1l", denorm, new TPOINT(1100, 2000), true);
            Check("none1g", denorm, new TPOINT(1100, 2000), false);
            Check("none2l", denorm, new TPOINT(900, 2100), true);
            Check("none2g", denorm, new TPOINT(900, 2100), false);
        }
        {
            DENORM denorm = new DENORM();
            FCOORD rotation90 = new FCOORD(0.0f, 1.0f);
            denorm.SetupNormalization(null, rotation90, null, 1000.0f, 2000.0f, 2.0f, 3.0f, 0.0f,
                                      (float)DENORM.kBlnBaselineOffset);
            Check("rot1l", denorm, new TPOINT(1100, 2000), true);
            Check("rot1g", denorm, new TPOINT(1100, 2000), false);
            Check("rot2l", denorm, new TPOINT(900, 2100), true);
            Check("rot2g", denorm, new TPOINT(900, 2100), false);
        }
        {
            DENORM denorm = new DENORM();
            denorm.SetupNormalization(null, null, null, 1000.0f, 2000.0f, 2.0f, 3.0f, 0.0f,
                                      (float)DENORM.kBlnBaselineOffset);
            DENORM denorm2 = new DENORM();
            FCOORD rotation90 = new FCOORD(0.0f, 1.0f);
            denorm2.SetupNormalization(null, rotation90, denorm, 128.0f, 128.0f, 0.5f, 0.25f, 0.0f, 0.0f);
            Check("mul1l", denorm, new TPOINT(1050, 2000), true);
            Check("mul1g", denorm, new TPOINT(1050, 2000), false);
            Check("mul2l", denorm2, new TPOINT(100, DENORM.kBlnBaselineOffset), true);
            Check("mul2g", denorm2, new TPOINT(1050, 2000), false);
        }
        Emit(output, "denorm_cases", lines);
        return output;
    }

    // Random DENORM chains and non-linear maps.
    private static List<string> RunDenormRandom()
    {
        List<string> output = new List<string> { "DENORM_RANDOM" };
        Rng g = new Rng { state = 0xD3A0B1UL };
        Blocks blocks = new Blocks();
        List<string> lines = new List<string>();
        for (int i = 0; i < 300; ++i)
        {
            DENORM[] chain = { new DENORM(), new DENORM(), new DENORM() };
            int depth = g.Range(1, 3);
            FCOORD[] rots = new FCOORD[3];
            for (int d = 0; d < depth; ++d)
            {
                int use_rot = g.Ri(2);
                rots[d] = kRotations[g.Ri(5)];
                int ox = g.Range(-300, 300);
                int oy = g.Range(-300, 300);
                int sx = g.Range(1, 40);
                int sy = g.Range(1, 40);
                int fx = g.Range(-100, 100);
                int fy = g.Range(-100, 100);
                int bi = g.Range(0, 3);
                BLOCK? block = (d == 0 && bi < 3) ? blocks.b[bi] : null;
                chain[d].SetupNormalization(block, use_rot != 0 ? rots[d] : null, d == 0 ? null : chain[d - 1],
                                            ox + 0.25f, oy - 0.5f, sx / 8.0f, sy / 8.0f, (float)fx, (float)fy);
            }
            TBOX box = new TBOX(-50, -50, 150, 120);
            string text = N(i) + " " + N(depth);
            for (int d = 0; d < depth; ++d)
            {
                text += " " + Hex64(DenormHash(chain[d])) + " " + Hex64(ProbeHash(chain[d], box, ref g));
            }
            // A non-linear map with random sorted coordinates.
            int width = g.Range(1, 30);
            int height = g.Range(1, 30);
            List<List<int>> xc = new List<List<int>>();
            List<List<int>> yc = new List<List<int>>();
            for (int y = 0; y < height; ++y)
            {
                xc.Add(new List<int>());
            }
            for (int x = 0; x < width; ++x)
            {
                yc.Add(new List<int>());
            }
            for (int y = 0; y < height; ++y)
            {
                int cnt = g.Ri(5);
                for (int c = 0; c < cnt; ++c)
                {
                    xc[y].Add(g.Range(-2, width + 2));
                }
                xc[y].Sort();
            }
            for (int x = 0; x < width; ++x)
            {
                int cnt = g.Ri(5);
                for (int c = 0; c < cnt; ++c)
                {
                    yc[x].Add(g.Range(-2, height + 2));
                }
                yc[x].Sort();
            }
            int bl = g.Range(-20, 20);
            int bb = g.Range(-20, 20);
            TBOX nbox = new TBOX((short)bl, (short)bb, (short)(bl + width), (short)(bb + height));
            DENORM nl = new DENORM();
            int tw = g.Range(10, 300);
            int th = g.Range(10, 300);
            bool no_pred = g.Ri(2) == 0;
            nl.SetupNonLinear(no_pred ? null : chain[0], nbox, (float)tw, (float)th, 0.5f, 64.0f, xc, yc);
            text += " nl " + Hex64(DenormHash(nl)) + " " + Hex64(ProbeHash(nl, nbox, ref g));
            lines.Add(text);
        }
        Emit(output, "denorm_random", lines);
        return output;
    }

    private static void BuildUnicharset(UNICHARSET u, bool with_case, ref Rng g)
    {
        if (with_case)
        {
            string[] chars = { "a", "A", "1", "-", ".", "(", ")", "b", "B", "g", "Q" };
            foreach (string c in chars)
            {
                u.unichar_insert(c);
            }
            int first = (int)SpecialUnicharCodes.SPECIAL_UNICHAR_CODES_COUNT;
            for (int i = 0; i < 11; ++i)
            {
                u.set_script(first + i, i < 2 || i > 6 ? "Latin" : "Common");
            }
            foreach (int i in new[] { 0, 1, 7, 8, 9, 10 })
            {
                u.set_isalpha(first + i, true);
            }
            u.set_islower(first + 0, true);
            u.set_islower(first + 7, true);
            u.set_islower(first + 9, true);
            u.set_isupper(first + 1, true);
            u.set_isupper(first + 8, true);
            u.set_isupper(first + 10, true);
        }
        else
        {
            string[] chars = { "漢", "字", "あ" };
            foreach (string c in chars)
            {
                u.unichar_insert(c);
            }
            int first = (int)SpecialUnicharCodes.SPECIAL_UNICHAR_CODES_COUNT;
            for (int i = 0; i < 3; ++i)
            {
                u.set_script(first + i, "Han");
                u.set_isalpha(first + i, true);
            }
        }
        for (int id = 0; id < (int)u.size(); ++id)
        {
            int min_bottom = g.Ri(60);
            int max_bottom = min_bottom + g.Ri(60);
            int min_top = 60 + g.Ri(120);
            int max_top = min_top + g.Ri(60);
            u.set_top_bottom(id, min_bottom, max_bottom, min_top, max_top);
        }
        u.post_load_setup();
    }

    private static List<string> RunXHeight()
    {
        List<string> output = new List<string> { "XHEIGHT" };
        Rng g = new Rng { state = 0x5EEDUL };
        Blocks blocks = new Blocks();
        List<string> lines = new List<string>();
        for (int set = 0; set < 3; ++set)
        {
            UNICHARSET u = new UNICHARSET();
            if (set < 2)
            {
                BuildUnicharset(u, set == 0, ref g);
            }
            else
            {
                // No top and bottom information: XHeightRange accepts anything.
                u.unichar_insert("a");
                u.post_load_setup();
            }
            lines.Add("U " + N(set) + " " + N(u.top_bottom_useful() ? 1 : 0) + " " +
                      N(u.script_has_upper_lower() ? 1 : 0) + " " + N(u.size()));
            for (int i = 0; i < 200; ++i)
            {
                DENORM d = new DENORM();
                int use_rot = g.Ri(2);
                FCOORD rot = kRotations[g.Ri(5)];
                int sy = g.Range(1, 40);
                int bi = g.Range(0, 3);
                BLOCK? block = bi < 3 ? blocks.b[bi] : null;
                int oy = g.Range(-50, 50);
                d.SetupNormalization(block, use_rot != 0 ? rot : null, null, 17.0f, (float)oy, 1.0f,
                                     sy / 8.0f, 0.0f, (float)DENORM.kBlnBaselineOffset);
                int id = g.Range(0, (int)u.size() - 1);
                int left = g.Range(-20, 100);
                int width = g.Range(1, 60);
                int bottom = g.Range(-30, 280);
                int height = g.Range(1, 150);
                TBOX bbox = new TBOX((short)left, (short)bottom, (short)(left + width), (short)(bottom + height));
                d.XHeightRange(id, u, bbox, out float mn, out float mx, out float ys);
                lines.Add(N(set) + " " + N(i) + " " + N(id) + " " + BoxText(bbox) + " " + Hex32(FBits(mn)) + " " +
                          Hex32(FBits(mx)) + " " + Hex32(FBits(ys)));
            }
        }
        Emit(output, "xheight", lines);
        return output;
    }

    // ---- the test --------------------------------------------------------------------------------

    private static string? Env(string name)
    {
        string? v = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrEmpty(v) ? null : v;
    }

    private static bool IsCi()
    {
        return string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
    }

    private static void Compare(List<string> actual, string[] expected, ref int pos, string what)
    {
        for (int i = 0; i < actual.Count; i++)
        {
            Assert.True(pos < expected.Length, $"{what}: the reference ends after {i} lines.");
            if (expected[pos] != actual[i])
            {
                Assert.Fail($"{what}: line {i} (file line {pos + 1}) differs.\nexpected: {expected[pos]}\nactual:   {actual[i]}");
            }
            pos++;
        }
    }

    [Fact]
    public void BlobsOutlinesAndDenormsMatchNative()
    {
        string? expectedPath = Env("TESS_BLOBS_EXPECTED");
        string? reference = Env("TESS_WERD_REFERENCE");
        string? binarize = Env("TESS_BINARIZE_REFERENCE");
        if (expectedPath == null || reference == null || binarize == null)
        {
            Assert.False(IsCi(),
                "TESS_BLOBS_EXPECTED, TESS_WERD_REFERENCE and TESS_BINARIZE_REFERENCE must be set in CI.");
            return;
        }
        Assert.True(File.Exists(expectedPath), $"Missing blobs reference: {expectedPath}");
        full = Env("TESS_BLOBS_FULL") != null;

        string[] expected = File.ReadAllLines(expectedPath);
        int pos = 0;
        int images = 0;
        int corpusImages = 0;
        long lines = 0;
        bool ended = false;
        while (pos < expected.Length && !ended)
        {
            string line = expected[pos];
            if (line.StartsWith("I ", StringComparison.Ordinal))
            {
                string[] t = line.Split(' ');
                string key = t[1];
                string binPath;
                ulong seed = (ulong)(images + 1);
                if (key.StartsWith("binarize/", StringComparison.Ordinal))
                {
                    binPath = Path.Combine(binarize, key.Substring("binarize/".Length));
                    corpusImages++;
                }
                else
                {
                    binPath = Path.Combine(reference, key);
                }
                Assert.True(File.Exists(binPath), $"Missing image {binPath}");
                Pix bin = Pix.Read(binPath);
                Assert.Equal(1, bin.Depth);
                Assert.Equal(int.Parse(t[2], CultureInfo.InvariantCulture), bin.Width);
                Assert.Equal(int.Parse(t[3], CultureInfo.InvariantCulture), bin.Height);
                List<string> actual = RunImage(key, bin, seed);
                lines += actual.Count;
                Compare(actual, expected, ref pos, key);
                images++;
            }
            else if (line == "STANDALONE")
            {
                pos++;
                Compare(RunPolygons(), expected, ref pos, "polygons");
                Compare(RunCrossed(), expected, ref pos, "IsCrossed");
                Compare(RunDenormCases(), expected, ref pos, "denorm cases");
                Compare(RunDenormRandom(), expected, ref pos, "denorm random");
                Compare(RunXHeight(), expected, ref pos, "XHeightRange");
            }
            else if (line.StartsWith("END ", StringComparison.Ordinal))
            {
                Assert.Equal(images, int.Parse(line.Substring(4), CultureInfo.InvariantCulture));
                ended = true;
            }
            else
            {
                Assert.Fail($"Unexpected line {pos + 1} in the reference: {line}");
            }
        }
        Assert.True(ended, "The reference has no END line.");
        Assert.True(images >= 6, $"Only {images} images in the reference.");
        if (IsCi())
        {
            // 6 synthetic pages, 7 pages and 8 blocks (thresholding method 0).
            Assert.Equal(15, corpusImages);
            Assert.Equal(21, images);
        }
        output.WriteLine($"images {images}, result lines {lines}");
    }
}
