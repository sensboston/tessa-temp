// Differential test for ccstruct/blobbox (BLOBNBOX, TO_ROW, TO_BLOCK, the free functions of
// blobbox.cpp) and the ROW(TO_ROW*, int16_t, int16_t) constructor against the real upstream
// blobbox.cpp and ocrrow.cpp (tests/native/blobbox/harness.cpp).
//
// The harness reads synthetic page images (written by the harness itself) and the binarized corpus
// pages, runs block_edges over the whole image, builds C_BLOBs and then BLOBNBOXes, TO_ROWs and a
// TO_BLOCK from them with an LCG, applies every operation of the ported files and dumps every
// field after each operation (sections "S name count hash" with the lines; a long section is
// shortened to its first 12 and last 4 lines, the hash covers all of them). This test repeats
// every step on the port and must write the identical lines. The scenario code is mirrored from
// the harness: keep both files in step.
//
// TESS_BLOBBOX_EXPECTED names the harness output, TESS_BLOBBOX_REFERENCE the directory with the
// synthetic images, TESS_BINARIZE_REFERENCE the binarized corpus pages. In CI a missing reference
// is a failure; locally the test is skipped. TESS_BLOBBOX_FULL=1 (together with the harness
// variable BLOBBOX_FULL) writes every line of every section, for debugging a mismatch.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using Xunit.Abstractions;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using C_OUTLINE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>;
using ICOORDELT_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>.Iterator;
using ICOORDELT_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>;
using TO_ROW_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>.Iterator;
using TO_ROW_LIST = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>;
using WERD_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.WERD>.Iterator;

namespace Tesseract.Tests.CCStruct;

public sealed class BlobboxDifferentialTests
{
    private const ulong kBasis = 14695981039346656037UL;
    private const int kMaxRotateSteps = 3000;
    private const int kMaxBlockRotateSteps = 300000;
    private const int kListCap = 3000;

    private readonly ITestOutputHelper output;

    public BlobboxDifferentialTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    // ---- helpers mirrored from the harness ------------------------------------------------------

    private static bool full;

    // A stand-in for a ColPartition: blobbox.cpp only compares the owner with null.
    private static readonly ColPartition kOwner = new ColPartition();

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

    private static uint FBits(float f) => BitConverter.SingleToUInt32Bits(f);

    private static ulong DBits(double d) => BitConverter.DoubleToUInt64Bits(d);

    private static string Hex64(ulong v) => v.ToString("x16", CultureInfo.InvariantCulture);

    private static string Hex32(uint v) => v.ToString("x8", CultureInfo.InvariantCulture);

    private static string N(long v) => v.ToString(CultureInfo.InvariantCulture);

    private static string B(bool v) => v ? "1" : "0";

    private static string F(float f) => Hex32(FBits(f));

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

    private static TBOX MkBox(int l, int b, int r, int t)
    {
        return new TBOX((short)l, (short)b, (short)r, (short)t);
    }

    // ---- outlines and blobs ---------------------------------------------------------------------

    private static void OutlineTreeHash(C_OUTLINE o, ref ulong h)
    {
        Mix(ref h, o.pathlength());
        Mix(ref h, o.start_pos().x());
        Mix(ref h, o.start_pos().y());
        TBOX b = o.bounding_box();
        Mix(ref h, b.left());
        Mix(ref h, b.bottom());
        Mix(ref h, b.right());
        Mix(ref h, b.top());
        Mix(ref h, o.flag(C_OUTLINE_FLAGS.COUT_INVERSE) ? 1 : 0);
        for (int i = 0; i < o.pathlength(); ++i)
        {
            Mix(ref h, o.chain_code(i));
        }
        int children = 0;
        C_OUTLINE_IT it = new C_OUTLINE_IT(o.child());
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            ++children;
        }
        Mix(ref h, children);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            OutlineTreeHash(it.Data(), ref h);
        }
    }

    private static ulong BlobHash(C_BLOB blob)
    {
        ulong h = kBasis;
        C_OUTLINE_IT it = new C_OUTLINE_IT(blob.out_list());
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            OutlineTreeHash(it.Data(), ref h);
        }
        return h;
    }

    private static int CountSteps(C_OUTLINE_LIST list)
    {
        int n = 0;
        C_OUTLINE_IT it = new C_OUTLINE_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            n += it.Data().pathlength();
            n += CountSteps(it.Data().child());
        }
        return n;
    }

    private static void OffsetsHash(C_OUTLINE_LIST list, ref ulong h)
    {
        C_OUTLINE_IT it = new C_OUTLINE_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            C_OUTLINE o = it.Data();
            ICOORD pos = o.start_pos();
            for (int s = 0; s < o.pathlength(); ++s)
            {
                Mix(ref h, o.edge_strength_at_index(s));
                Mix(ref h, o.direction_at_index(s));
                FCOORD f = o.sub_pixel_pos_at_index(pos, s);
                Mix(ref h, FBits(f.x()));
                Mix(ref h, FBits(f.y()));
                pos += o.step(s);
            }
            OffsetsHash(o.child(), ref h);
        }
    }

    private static void CopyOutlines(C_OUTLINE_LIST src, C_OUTLINE_LIST dest)
    {
        C_OUTLINE_IT from = new C_OUTLINE_IT(src);
        C_OUTLINE_IT to = new C_OUTLINE_IT(dest);
        for (from.MarkCyclePt(); !from.CycledList(); from.Forward())
        {
            to.AddToEnd(C_OUTLINE.deep_copy(from.Data()));
        }
    }

    // ---- BLOBNBOX dumps -------------------------------------------------------------------------

    private static int IdxOf(Dictionary<BLOBNBOX, int> m, BLOBNBOX? b)
    {
        if (b == null)
        {
            return -1;
        }
        return m.TryGetValue(b, out int i) ? i : -2;
    }

    private static string BnbLine(BLOBNBOX b, Dictionary<BLOBNBOX, int> m)
    {
        StringBuilder s = new StringBuilder();
        s.Append("N ").Append(BoxText(b.bounding_box())).Append(' ').Append(BoxText(b.reduced_box()))
            .Append(' ').Append(N(b.enclosed_area())).Append(' ').Append(N(b.repeated_set()))
            .Append(' ').Append(N((int)b.left_tab_type())).Append(' ').Append(N((int)b.right_tab_type()))
            .Append(' ').Append(N((int)b.region_type())).Append(' ').Append(N((int)b.flow()))
            .Append(' ').Append(N((int)b.special_text_type())).Append(' ').Append(B(b.joined_to_prev()))
            .Append(' ').Append(B(b.red_box_set())).Append(' ').Append(N(b.left_rule()))
            .Append(' ').Append(N(b.right_rule())).Append(' ').Append(N(b.left_crossing_rule()))
            .Append(' ').Append(N(b.right_crossing_rule())).Append(' ').Append(N(b.base_char_top()))
            .Append(' ').Append(N(b.base_char_bottom())).Append(' ').Append(N(b.baseline_position()))
            .Append(' ').Append(N(b.line_crossings())).Append(' ').Append(B(b.owner() != null));
        s.Append(" n");
        for (int d = 0; d < (int)BlobNeighbourDir.BND_COUNT; ++d)
        {
            s.Append(d == 0 ? "" : ",").Append(N(IdxOf(m, b.neighbour((BlobNeighbourDir)d))));
        }
        s.Append(" g");
        for (int d = 0; d < (int)BlobNeighbourDir.BND_COUNT; ++d)
        {
            s.Append(B(b.good_stroke_neighbour((BlobNeighbourDir)d)));
        }
        s.Append(' ').Append(F(b.horz_stroke_width())).Append(' ').Append(F(b.vert_stroke_width()))
            .Append(' ').Append(F(b.area_stroke_width())).Append(' ').Append(B(b.horz_possible()))
            .Append(B(b.vert_possible())).Append(B(b.leader_on_left())).Append(B(b.leader_on_right()))
            .Append(' ').Append(B(b.owns_cblob_)).Append(' ').Append(N(IdxOf(m, b.base_char_blob())))
            .Append(' ').Append(b.cblob() != null ? Hex64(BlobHash(b.cblob()!)) : "-");
        return s.ToString();
    }

    private static Dictionary<BLOBNBOX, int> MakeMap(List<BLOBNBOX> v)
    {
        Dictionary<BLOBNBOX, int> m = new Dictionary<BLOBNBOX, int>();
        for (int i = 0; i < v.Count; ++i)
        {
            m[v[i]] = i;
        }
        return m;
    }

    private static List<BLOBNBOX> ListToVector(BLOBNBOX_LIST list)
    {
        List<BLOBNBOX> v = new List<BLOBNBOX>();
        BLOBNBOX_IT it = new BLOBNBOX_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            v.Add(it.Data());
        }
        return v;
    }

    private static List<string> BnbLines(List<BLOBNBOX> v, Dictionary<BLOBNBOX, int> m)
    {
        List<string> lines = new List<string>();
        foreach (BLOBNBOX b in v)
        {
            lines.Add(BnbLine(b, m));
        }
        return lines;
    }

    // A fresh BLOBNBOX on a deep copy of the blob.
    private static BLOBNBOX FreshBox(C_BLOB blob)
    {
        return new BLOBNBOX(C_BLOB.deep_copy(blob));
    }

    // Fresh boxes for the first cap blobs; they are also added to the list when it is not null.
    private static List<BLOBNBOX> FreshBoxes(List<C_BLOB> blobs, int cap, BLOBNBOX_LIST? list)
    {
        List<BLOBNBOX> v = new List<BLOBNBOX>();
        BLOBNBOX_IT it = new BLOBNBOX_IT();
        if (list != null)
        {
            it.SetToList(list);
        }
        for (int i = 0; i < blobs.Count && i < cap; ++i)
        {
            BLOBNBOX b = FreshBox(blobs[i]);
            v.Add(b);
            if (list != null)
            {
                it.AddToEnd(b);
            }
        }
        return v;
    }

    private static ulong OffsetsHashOfBoxes(List<BLOBNBOX> v)
    {
        ulong h = kBasis;
        foreach (BLOBNBOX b in v)
        {
            if (b.cblob() != null)
            {
                OffsetsHash(b.cblob()!.out_list(), ref h);
            }
        }
        return h;
    }

    // ---- statistics -----------------------------------------------------------------------------

    private static string StatsText(STATS s, int lo, int hi)
    {
        ulong h = kBasis;
        for (int v = lo; v <= hi; ++v)
        {
            Mix(ref h, s.pile_count(v));
        }
        return N(s.get_total()) + " " + Hex64(h) + " " + Hex64(DBits(s.mean())) + " " +
               Hex64(DBits(s.median())) + " " + N(s.mode());
    }

    private static string SplineText(QSPLINE q)
    {
        StringBuilder s = new StringBuilder();
        s.Append(N(q.segments));
        for (int i = 0; q.segments > 0 && i <= q.segments; ++i)
        {
            s.Append(i == 0 ? ":" : ",").Append(N(q.xcoords![i]));
        }
        for (int i = 0; i < q.segments; ++i)
        {
            s.Append(' ').Append(Hex64(DBits(q.quadratics![i].a))).Append(',')
                .Append(Hex32(FBits(q.quadratics[i].b))).Append(',')
                .Append(Hex32(FBits(q.quadratics[i].c)));
        }
        return s.ToString();
    }

    // ---- TO_ROW, ROW, TO_BLOCK dumps ------------------------------------------------------------

    private static string ToRowLine(TO_ROW r)
    {
        StringBuilder s = new StringBuilder();
        List<string> boxes = new List<string>();
        BLOBNBOX_IT it = new BLOBNBOX_IT(r.blob_list());
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            string t = BoxText(it.Data().bounding_box());
            boxes.Add(t);
        }
        ulong hb = HashLines(boxes);
        s.Append("TR ").Append(N(r.blob_list().Length())).Append(' ').Append(Hex64(hb)).Append(' ')
            .Append(B(r.merged)).Append(B(r.all_caps)).Append(B(r.used_dm_model)).Append(' ')
            .Append(N(r.projection_left)).Append(' ').Append(N(r.projection_right)).Append(' ')
            .Append(N((int)r.pitch_decision)).Append(' ').Append(F(r.fixed_pitch)).Append(' ')
            .Append(F(r.fp_space)).Append(' ').Append(F(r.fp_nonsp)).Append(' ').Append(F(r.pr_space))
            .Append(' ').Append(F(r.pr_nonsp)).Append(' ').Append(F(r.spacing)).Append(' ')
            .Append(F(r.xheight)).Append(' ').Append(N(r.xheight_evidence)).Append(' ')
            .Append(F(r.ascrise)).Append(' ').Append(F(r.descdrop)).Append(' ').Append(F(r.body_size))
            .Append(' ').Append(N(r.min_space)).Append(' ').Append(N(r.max_nonspace)).Append(' ')
            .Append(N(r.space_threshold)).Append(' ').Append(F(r.kern_size)).Append(' ')
            .Append(F(r.space_size)).Append(' ').Append(F(r.max_y())).Append(' ').Append(F(r.min_y()))
            .Append(' ').Append(F(r.mean_y())).Append(' ').Append(F(r.initial_min_y())).Append(' ')
            .Append(F(r.line_m())).Append(' ').Append(F(r.line_c())).Append(' ').Append(F(r.line_error()))
            .Append(' ').Append(F(r.parallel_c())).Append(' ').Append(F(r.parallel_error())).Append(' ')
            .Append(F(r.believability())).Append(' ').Append(F(r.intercept())).Append(' ')
            .Append(N(r.num_repeated_sets())).Append(' ').Append(B(r.rep_chars_marked())).Append(' ')
            .Append(N(r.rep_words.Length())).Append(" cc ").Append(N(r.char_cells.Length()));
        ICOORDELT_IT cit = new ICOORDELT_IT(r.char_cells);
        for (cit.MarkCyclePt(); !cit.CycledList(); cit.Forward())
        {
            s.Append(' ').Append(N(cit.Data().x())).Append(',').Append(N(cit.Data().y()));
        }
        s.Append(" bl ").Append(SplineText(r.baseline));
        if (r.projection_right > r.projection_left)
        {
            s.Append(" pr ").Append(StatsText(r.projection, r.projection_left, r.projection_right - 1));
        }
        if (r.blob_list().Length() <= 9)
        {
            s.Append(" b");
            foreach (string t in boxes)
            {
                s.Append(' ').Append(t);
            }
        }
        return s.ToString();
    }

    private static string RowLine(ROW r)
    {
        StringBuilder s = new StringBuilder();
        TBOX b = r.bounding_box();
        s.Append("R ").Append(N(r.kern())).Append(' ').Append(N(r.space())).Append(' ').Append(BoxText(b))
            .Append(' ').Append(F(r.x_height())).Append(' ').Append(F(r.ascenders())).Append(' ')
            .Append(F(r.descenders())).Append(' ').Append(F(r.body_size())).Append(' ')
            .Append(N(r.lmargin())).Append(' ').Append(N(r.rmargin())).Append(' ')
            .Append(B(r.has_drop_cap())).Append(' ').Append(B(r.para() != null)).Append(' ')
            .Append(N(r.word_list().Length())).Append(' ').Append(SplineText(r.baseline));
        return s.ToString();
    }

    private static string ToBlockLine(TO_BLOCK t, Dictionary<BLOBNBOX, int> m)
    {
        StringBuilder s = new StringBuilder();
        BLOBNBOX_LIST[] lists = { t.blobs, t.underlines, t.noise_blobs, t.small_blobs, t.large_blobs,
                                  t.small_word_blobs };
        s.Append("TB ").Append(t.block != null ? 1 : 0).Append(' ').Append(N((int)t.pitch_decision))
            .Append(' ').Append(F(t.line_spacing)).Append(' ').Append(F(t.line_size)).Append(' ')
            .Append(F(t.max_blob_size)).Append(' ').Append(F(t.baseline_offset)).Append(' ')
            .Append(F(t.xheight)).Append(' ').Append(F(t.fixed_pitch)).Append(' ').Append(F(t.kern_size))
            .Append(' ').Append(F(t.space_size)).Append(' ').Append(N(t.min_space)).Append(' ')
            .Append(N(t.max_nonspace)).Append(' ').Append(F(t.fp_space)).Append(' ').Append(F(t.fp_nonsp))
            .Append(' ').Append(F(t.pr_space)).Append(' ').Append(F(t.pr_nonsp)).Append(' ')
            .Append(t.key_row != null ? F(t.key_row.min_y()) : "-").Append(" rows ")
            .Append(N(t.get_rows().Length())).Append(" lists");
        foreach (BLOBNBOX_LIST l in lists)
        {
            List<BLOBNBOX> v = ListToVector(l);
            s.Append(' ').Append(N(v.Count)).Append(':').Append(Hex64(HashLines(BnbLines(v, m))));
        }
        if (t.block != null)
        {
            s.Append(" blk ").Append(BoxText(t.block.pdblk.bounding_box())).Append(' ')
                .Append(N(t.block.median_size().x())).Append(',').Append(N(t.block.median_size().y()));
        }
        return s.ToString();
    }

    // ---- synthetic page images ------------------------------------------------------------------

    // Grey image of the same size as the page: 30 for black, 220 for white, plus a position pattern.
    private static Pix MakeGrey(Pix bin)
    {
        int w = bin.Width;
        int h = bin.Height;
        Pix grey = Pix.Create(w, h, 8);
        for (int y = 0; y < h; ++y)
        {
            for (int x = 0; x < w; ++x)
            {
                bin.GetPixel(x, y, out uint bit);
                int v = bit != 0 ? 30 : 220;
                v += ((x * 7 + y * 13 + (x ^ y) * 3) % 31) - 15;
                grey.SetPixel(x, y, (uint)v);
            }
        }
        return grey;
    }

    // Threshold image: half the size of the page (rounded up) when scale is 2, else the same size.
    private static Pix MakeThresholds(int w, int h, int scale)
    {
        int tw = (w + scale - 1) / scale;
        int th = (h + scale - 1) / scale;
        Pix thr = Pix.Create(tw, th, 8);
        for (int y = 0; y < th; ++y)
        {
            for (int x = 0; x < tw; ++x)
            {
                thr.SetPixel(x, y, (uint)(100 + (x * 5 + y * 11) % 90));
            }
        }
        return thr;
    }

    // ---- the scenario of one image --------------------------------------------------------------

    private static readonly FCOORD[] kRotations =
    {
        new FCOORD(0.0f, 1.0f), new FCOORD(-1.0f, 0.0f), new FCOORD(0.0f, -1.0f),
        new FCOORD(1.0f, 0.0f), new FCOORD(0.8f, 0.6f),
    };

    private static readonly FCOORD[] kSmallRotations =
    {
        new FCOORD(0.9659f, 0.2588f), new FCOORD(0.9659f, -0.2588f), new FCOORD(1.0f, 0.0f),
        new FCOORD(0.9f, 0.4359f),
    };

    // Neighbours of a box: up to four random boxes near it in the vector.
    private static void SetRandomNeighbours(BLOBNBOX b, int i, List<BLOBNBOX> all, ref Rng g)
    {
        int n = all.Count;
        for (int d = 0; d < (int)BlobNeighbourDir.BND_COUNT; ++d)
        {
            int has = g.Ri(3);
            int off = g.Range(-5, 5);
            int good = g.Ri(2);
            if (has != 0)
            {
                int j = Math.Min(Math.Max(i + off, 0), n - 1);
                b.set_neighbour((BlobNeighbourDir)d, all[j], good == 1);
            }
        }
    }

    private static void SettersStage(List<string> output, List<BLOBNBOX> boxes, ref Rng g)
    {
        int n = boxes.Count;
        for (int i = 0; i < n; ++i)
        {
            BLOBNBOX b = boxes[i];
            int rt = g.Ri((int)BlobRegionType.BRT_COUNT);
            b.set_region_type((BlobRegionType)rt);
            int fl = g.Ri((int)BlobTextFlowType.BTFT_COUNT);
            b.set_flow((BlobTextFlowType)fl);
            int lt = g.Ri(6);
            int rtt = g.Ri(6);
            b.set_left_tab_type((TabType)lt);
            b.set_right_tab_type((TabType)rtt);
            int spt = g.Ri((int)BlobSpecialTextType.BSTT_COUNT);
            b.set_special_text_type((BlobSpecialTextType)spt);
            int hz = g.Ri(5);
            int hv = g.Range(1, 40);
            b.set_horz_stroke_width(hz == 0 ? 0.0f : hv / 4.0f);
            int vz = g.Ri(5);
            int vv = g.Range(1, 40);
            b.set_vert_stroke_width(vz == 0 ? 0.0f : vv / 4.0f);
            TBOX bx = b.bounding_box();
            int lr = bx.left() + g.Range(-30, 30);
            int rr = bx.right() + g.Range(-30, 30);
            int lcr = bx.left() + g.Range(-30, 30);
            int rcr = bx.right() + g.Range(-30, 30);
            b.set_left_rule(lr);
            b.set_right_rule(rr);
            b.set_left_crossing_rule(lcr);
            b.set_right_crossing_rule(rcr);
            b.set_line_crossings(g.Ri(6));
            b.set_repeated_set(g.Ri(5));
            b.set_leader_on_left(g.Ri(2) == 1);
            b.set_leader_on_right(g.Ri(2) == 1);
            b.set_vert_possible(g.Ri(2) == 1);
            b.set_horz_possible(g.Ri(2) == 1);
            if (g.Ri(7) == 0)
            {
                b.set_owner(kOwner);
            }
            else
            {
                b.set_owner(null);
            }
            if (g.Ri(4) == 0)
            {
                int dx = g.Range(0, 3);
                int dy = g.Range(0, 3);
                b.set_reduced_box(MkBox(bx.left() + dx, bx.bottom() + dy, bx.right() - dx, bx.top() - dy));
            }
            if (g.Ri(10) == 0)
            {
                int dt = g.Range(-6, 6);
                int db = g.Range(-6, 6);
                b.set_diacritic_box(MkBox(bx.left(), bx.bottom() + db, bx.right(), bx.top() + dt));
            }
            if (g.Ri(8) == 0)
            {
                b.set_base_char_blob(boxes[g.Ri(n)]);
            }
            SetRandomNeighbours(b, i, boxes, ref g);
        }
        Emit(output, "bnb_setters", BnbLines(boxes, MakeMap(boxes)));
    }

    private static void QueriesStage(List<string> output, List<BLOBNBOX> boxes, ref Rng g)
    {
        int n = boxes.Count;
        Dictionary<BLOBNBOX, int> m = MakeMap(boxes);
        List<string> lines = new List<string>();
        for (int i = 0; i < n; ++i)
        {
            BLOBNBOX b = boxes[i];
            StringBuilder s = new StringBuilder();
            int[] gaps = new int[(int)BlobNeighbourDir.BND_COUNT];
            b.NeighbourGaps(gaps);
            b.MinMaxGapsClipped(out int hmin, out int hmax, out int vmin, out int vmax);
            s.Append("Q ").Append(N(i)).Append(" gaps ").Append(N(gaps[0])).Append(',').Append(N(gaps[1]))
                .Append(',').Append(N(gaps[2])).Append(',').Append(N(gaps[3])).Append(" mm ")
                .Append(N(hmin)).Append(',').Append(N(hmax)).Append(',').Append(N(vmin)).Append(',')
                .Append(N(vmax)).Append(" good ").Append(N(b.GoodTextBlob())).Append(" noisy ")
                .Append(N(b.NoisyNeighbours())).Append(" del ").Append(B(b.DeletableNoise()))
                .Append(" uv ").Append(B(b.UniquelyVertical())).Append(" uh ")
                .Append(B(b.UniquelyHorizontal())).Append(" dia ").Append(B(b.IsDiacritic()));
            BlobRegionType rt = b.region_type();
            s.Append(" types ").Append(B(BLOBNBOX.IsTextType(rt))).Append(B(BLOBNBOX.IsImageType(rt)))
                .Append(B(BLOBNBOX.IsLineType(rt))).Append(B(BLOBNBOX.UnMergeableType(rt)));
            b.EstimateBaselinePosition();
            s.Append(" base ").Append(N(b.baseline_position()));
            bool vp0 = b.vert_possible();
            bool hp0 = b.horz_possible();
            bool dif = b.DefiniteIndividualFlow();
            s.Append(" dif ").Append(B(vp0)).Append(B(hp0)).Append(B(dif)).Append(B(b.vert_possible()))
                .Append(B(b.horz_possible()));
            BLOBNBOX next = boxes[(i + 1) % n];
            s.Append(" ctv ").Append(B(b.ConfirmNoTabViolation(next))).Append(B(next.ConfirmNoTabViolation(b)));
            s.Append(" msw ").Append(B(b.MatchingStrokeWidth(next, 0.25, 2.0)))
                .Append(B(next.MatchingStrokeWidth(b, 0.25, 2.0))).Append(B(b.MatchingStrokeWidth(next, 0.5, 0.5)))
                .Append(B(b.MatchingStrokeWidth(b, 0.0, 0.0)));
            TBOX bx = b.bounding_box();
            int dl = g.Range(-4, 10);
            int dr = g.Range(-10, 4);
            s.Append(" bwl ").Append(BoxText(b.BoundsWithinLimits(bx.left() + dl, bx.right() + dr)));
            int dl2 = g.Range(-4, 10);
            s.Append(' ').Append(BoxText(b.BoundsWithinLimits(bx.left() + dl2, bx.left() + dl2)));
            lines.Add(s.ToString());
        }
        Emit(output, "bnb_queries", lines);
        // The line and the neighbour state after the queries (EstimateBaselinePosition and
        // DefiniteIndividualFlow changed members).
        Emit(output, "bnb_after_queries", BnbLines(boxes, m));
    }

    private static void OpsStage(List<string> output, List<C_BLOB> blobs, ref Rng g)
    {
        int n = blobs.Count;
        int count = Math.Min(n, 200);
        List<string> lines = new List<string>();
        for (int k = 0; k < count; ++k)
        {
            int idx = (n / Math.Max(count, 1)) * k;
            BLOBNBOX c = FreshBox(blobs[idx]);
            BLOBNBOX partner = FreshBox(blobs[(idx + 1) % n]);
            int op = k % 12;
            string extra = "-";
            bool show_partner = false;
            List<BLOBNBOX> shown = new List<BLOBNBOX>();
            TBOX bx = c.bounding_box();
            Dictionary<BLOBNBOX, int> empty = new Dictionary<BLOBNBOX, int>();
            if (op == 0)
            {
                ICOORD vec = RndVec(ref g, -20, 20);
                c.translate_box(vec);
            }
            else if (op == 1)
            {
                c.reflect_box_in_y_axis();
            }
            else if (op == 2)
            {
                int which = g.Ri(5);
                c.rotate_box(kRotations[which]);
                extra = "r" + N(which);
            }
            else if (op == 3)
            {
                int dt = g.Range(-8, 8);
                int db = g.Range(-8, 8);
                int which = g.Ri(4);
                c.set_diacritic_box(MkBox(bx.left(), bx.bottom() + db, bx.right(), bx.top() + dt));
                c.rotate_box(kSmallRotations[which]);
                extra = "d" + N(which);
            }
            else if (op == 4)
            {
                int dt = g.Range(-8, 8);
                int db = g.Range(-8, 8);
                ICOORD vec = RndVec(ref g, -20, 20);
                c.set_diacritic_box(MkBox(bx.left(), bx.bottom() + db, bx.right(), bx.top() + dt));
                c.translate_box(vec);
                extra = "dt";
            }
            else if (op == 5)
            {
                int which = g.Ri(5);
                if (CountSteps(c.cblob()!.out_list()) <= kMaxRotateSteps)
                {
                    c.rotate(kRotations[which]);
                    extra = "r" + N(which);
                }
            }
            else if (op == 6)
            {
                c.merge(partner);
                show_partner = true;
            }
            else if (op == 7)
            {
                c.really_merge(partner);
                show_partner = true;
            }
            else if (op == 8)
            {
                int l = g.Range(-50, 50);
                int b = g.Range(-50, 50);
                int w = g.Range(0, 60);
                int h = g.Range(0, 60);
                c.set_bounding_box(MkBox(l, b, l + w, b + h));
                lines.Add("O " + N(k) + " " + N(idx) + " " + N(op) + " setbox " + BnbLine(c, empty));
                c.compute_bounding_box();
                c.EstimateBaselinePosition();
                extra = "compute";
            }
            else if (op == 9)
            {
                c.set_owns_cblob(true);
                C_BLOB? removed = c.remove_cblob();
                extra = "removed " + (removed != null ? Hex64(BlobHash(removed)) : "-");
            }
            else if (op == 10)
            {
                C_OUTLINE_IT oit = new C_OUTLINE_IT(c.cblob()!.out_list());
                BLOBNBOX rb = BLOBNBOX.RealBlob(C_OUTLINE.deep_copy(oit.Data()));
                shown.Add(rb);
                extra = "real";
            }
            else
            {
                BLOBNBOX d = new BLOBNBOX();
                int l = g.Range(-50, 50);
                int b = g.Range(-50, 50);
                d.set_bounding_box(MkBox(l, b, l + 10, b + 10));
                d.set_reduced_box(MkBox(l + 1, b + 1, l + 9, b + 9));
                shown.Add(d);
                extra = "default";
                lines.Add("O " + N(k) + " " + N(idx) + " " + N(op) + " " + extra + " " + BnbLine(d, empty));
                continue;
            }
            string text = "O " + N(k) + " " + N(idx) + " " + N(op) + " " + extra + " " + BnbLine(c, empty);
            if (show_partner)
            {
                text += " | " + BnbLine(partner, empty);
            }
            foreach (BLOBNBOX s in shown)
            {
                text += " | " + BnbLine(s, empty);
            }
            lines.Add(text);
        }
        Emit(output, "bnb_ops", lines);
    }

    private static void ChopStage(List<string> output, List<C_BLOB> blobs, ref Rng g)
    {
        int n = blobs.Count;
        int windows = Math.Min(n / 4, 40);
        List<string> chops = new List<string>();
        List<string> nexts = new List<string>();
        for (int w = 0; w < windows; ++w)
        {
            int start = (n / windows) * w;
            int size = Math.Min(g.Range(1, 3), n - start);
            BLOBNBOX_LIST list = new BLOBNBOX_LIST();
            BLOBNBOX_IT it = new BLOBNBOX_IT(list);
            for (int j = 0; j < size; ++j)
            {
                it.AddToEnd(FreshBox(blobs[start + j]));
            }
            BLOBNBOX_IT start_it = new BLOBNBOX_IT(list);
            BLOBNBOX_IT end_it = new BLOBNBOX_IT(list);
            end_it.MoveToLast();
            BLOBNBOX first = start_it.Data();
            int div = g.Range(2, 5);
            float xh = (float)first.bounding_box().width() / div;
            if (g.Ri(4) == 0)
            {
                xh = xh * 4;
            }
            if (xh < 1.0f)
            {
                xh = 1.0f;
            }
            first.chop(start_it, end_it, xh);
            List<BLOBNBOX> v = ListToVector(list);
            Dictionary<BLOBNBOX, int> m = MakeMap(v);
            string t = "C " + N(w) + " " + N(size) + " " + F(xh) + " " + N(v.Count);
            foreach (BLOBNBOX b in v)
            {
                t += " | " + BnbLine(b, m);
            }
            chops.Add(t);
            // Join some neighbours with merge (sets joined on the second), then walk the list.
            BLOBNBOX_IT mit = new BLOBNBOX_IT(list);
            for (mit.MarkCyclePt(); !mit.CycledList(); mit.Forward())
            {
                if (mit.AtLast())
                {
                    break;
                }
                BLOBNBOX a = mit.Data();
                BLOBNBOX nb = mit.DataRelative(1);
                if (g.Ri(3) == 0)
                {
                    a.merge(nb);
                }
            }
            string u = "W " + N(w);
            BLOBNBOX_IT bit = new BLOBNBOX_IT(list);
            int guard = 0;
            do
            {
                TBOX tb = BlobBoxFunctions.box_next(bit);
                u += " " + BoxText(tb);
                ++guard;
            }
            while (!bit.AtFirst() && guard < 1000);
            u += " pre";
            BLOBNBOX_IT pit = new BLOBNBOX_IT(list);
            guard = 0;
            do
            {
                TBOX tb = BlobBoxFunctions.box_next_pre_chopped(pit);
                u += " " + BoxText(tb);
                ++guard;
            }
            while (!pit.AtFirst() && guard < 1000);
            List<BLOBNBOX> v2 = ListToVector(list);
            u += " joined ";
            foreach (BLOBNBOX b in v2)
            {
                u += B(b.joined_to_prev());
            }
            nexts.Add(u);
        }
        Emit(output, "bnb_chop", chops);
        Emit(output, "bnb_box_next", nexts);
    }

    private static void ListsStage(List<string> output, List<C_BLOB> blobs, ref Rng g)
    {
        BLOBNBOX_LIST list = new BLOBNBOX_LIST();
        List<BLOBNBOX> boxes = FreshBoxes(blobs, kListCap, list);
        int n = boxes.Count;
        if (n == 0)
        {
            return;
        }
        for (int i = 0; i < n; ++i)
        {
            BLOBNBOX b = boxes[i];
            int noise = g.Ri(3);
            b.set_region_type(noise == 0 ? BlobRegionType.BRT_NOISE : BlobRegionType.BRT_UNKNOWN);
            int owned = g.Ri(6);
            b.set_owner(owned == 0 ? kOwner : null);
            SetRandomNeighbours(b, i, boxes, ref g);
        }
        int noisy = 0;
        int deletable = 0;
        foreach (BLOBNBOX b in boxes)
        {
            noisy += b.NoisyNeighbours();
            deletable += b.DeletableNoise() ? 1 : 0;
        }
        Dictionary<BLOBNBOX, int> m = MakeMap(boxes);
        BLOBNBOX.CleanNeighbours(list);
        List<string> l1 = new List<string>();
        l1.Add("noisy " + N(noisy) + " deletable " + N(deletable));
        foreach (string s in BnbLines(boxes, m))
        {
            l1.Add(s);
        }
        Emit(output, "bnb_clean", l1);
        BLOBNBOX.DeleteNoiseBlobs(list);
        List<BLOBNBOX> rest = ListToVector(list);
        List<string> l2 = new List<string>();
        l2.Add("remaining " + N(rest.Count) + " of " + N(n));
        foreach (string s in BnbLines(rest, MakeMap(rest)))
        {
            l2.Add(s);
        }
        Emit(output, "bnb_delete", l2);
        int with_blob = 0;
        foreach (BLOBNBOX b in rest)
        {
            with_blob += b.cblob() != null ? 1 : 0;
        }
        BLOBNBOX.clear_blobnboxes(list);
        int after = 0;
        foreach (BLOBNBOX b in rest)
        {
            after += b.cblob() != null ? 1 : 0;
        }
        List<string> l3 = new List<string>();
        l3.Add("clear " + N(with_blob) + " " + N(after));
        Emit(output, "bnb_clear", l3);
    }

    private static void EdgesStage(List<string> output, List<C_BLOB> blobs, Pix grey, Pix thr_half, Pix thr_same)
    {
        List<string> lines = new List<string>();
        for (int variant = 0; variant < 5; ++variant)
        {
            BLOBNBOX_LIST list = new BLOBNBOX_LIST();
            List<BLOBNBOX> boxes = FreshBoxes(blobs, kListCap, list);
            // The harness passes default Images (no Pix); both a null reference and an Image
            // without a Pix must act the same.
            Image? thresholds = new Image(null);
            Image? g_img = new Image(null);
            if (variant == 0)
            {
                thresholds = new Image(thr_half);
                g_img = new Image(grey);
            }
            else if (variant == 1)
            {
                thresholds = null;
                g_img = new Image(grey);
            }
            else if (variant == 2)
            {
                thresholds = new Image(thr_half);
                g_img = null;
            }
            else if (variant == 3)
            {
                thresholds = new Image(thr_same);
                g_img = new Image(grey);
            }
            BLOBNBOX.ComputeEdgeOffsets(thresholds, g_img, list);
            lines.Add("E " + N(variant) + " " + N(boxes.Count) + " " + Hex64(OffsetsHashOfBoxes(boxes)));
        }
        Emit(output, "bnb_edges", lines);
    }

    private static void FunctionsStage(List<string> output, List<C_BLOB> blobs, ref Rng g)
    {
        int n = blobs.Count;
        int count = Math.Min(n, 150);
        List<string> lines = new List<string>();
        for (int k = 0; k < count; ++k)
        {
            int idx = (n / Math.Max(count, 1)) * k;
            C_BLOB blob = blobs[idx];
            TBOX bx = blob.bounding_box();
            StringBuilder s = new StringBuilder();
            s.Append("F ").Append(N(k)).Append(' ').Append(N(idx));
            int rot = g.Ri(5);
            int dl = g.Range(-3, 5);
            int dr = g.Range(-3, 5);
            int hl = g.Ri(2);
            int hr = g.Ri(2);
            float leftx = bx.left() + dl + 0.5f * hl;
            float rightx = bx.right() - dr + 0.5f * hr;
            BlobBoxFunctions.find_cblob_limits(blob, leftx, rightx, kRotations[rot], out float ymin, out float ymax);
            s.Append(" lim ").Append(N(rot)).Append(' ').Append(F(ymin)).Append(',').Append(F(ymax));
            BlobBoxFunctions.find_cblob_vlimits(blob, leftx, rightx, out ymin, out ymax);
            s.Append(" vlim ").Append(F(ymin)).Append(',').Append(F(ymax));
            float bottomy = bx.bottom() + dl + 0.5f * hr;
            float topy = bx.top() - dr + 0.5f * hl;
            BlobBoxFunctions.find_cblob_hlimits(blob, bottomy, topy, out float xmin, out float xmax);
            s.Append(" hlim ").Append(F(xmin)).Append(',').Append(F(xmax));
            int which = g.Ri(5);
            if (CountSteps(blob.out_list()) <= kMaxRotateSteps)
            {
                C_BLOB rotated = BlobBoxFunctions.crotate_cblob(blob, kRotations[which]);
                s.Append(" rot ").Append(N(which)).Append(' ').Append(BoxText(rotated.bounding_box()))
                    .Append(' ').Append(Hex64(BlobHash(rotated)));
            }
            STATS stats = new STATS(bx.left() - 10, bx.right() + 10);
            BlobBoxFunctions.vertical_cblob_projection(blob, stats);
            s.Append(" proj ").Append(StatsText(stats, bx.left() - 10, bx.right() + 10));
            lines.Add(s.ToString());
        }
        Emit(output, "bnb_functions", lines);
    }

    private static QSPLINE RandomSpline(ref Rng g)
    {
        int x0 = g.Range(-20, 60);
        int x1 = x0 + g.Range(40, 400);
        int[] xs = { x0, x1 };
        double[] coeffs = new double[3];
        coeffs[0] = g.Range(-5, 5) * 1e-4;
        coeffs[1] = g.Range(-8, 8) / 8.0;
        coeffs[2] = g.Range(-100, 300);
        return new QSPLINE(1, xs, coeffs);
    }

    private static void RowsStage(List<string> output, List<C_BLOB> blobs, ref Rng g, TO_ROW_LIST row_list)
    {
        List<BLOBNBOX> boxes = FreshBoxes(blobs, kListCap, null);
        int n = boxes.Count;
        TO_ROW_IT rit = new TO_ROW_IT(row_list);
        int pos = 0;
        List<string> initial = new List<string>();
        List<string> final_lines = new List<string>();
        List<string> row_lines = new List<string>();
        while (pos < n)
        {
            int size = Math.Min(g.Range(1, 9), n - pos);
            int mode = g.Ri(3);
            int rs_int = g.Range(6, 60);
            int rs_half = g.Ri(2);
            float row_size = rs_int + (rs_half == 0 ? 0.0f : 0.5f);
            List<BLOBNBOX> group = boxes.GetRange(pos, size);
            pos += size;
            TO_ROW row;
            if (mode == 0)
            {
                row = new TO_ROW(group[0], (float)group[0].bounding_box().top(),
                                 (float)group[0].bounding_box().bottom(), row_size);
                for (int j = 1; j < size; ++j)
                {
                    row.add_blob(group[j], (float)group[j].bounding_box().top(),
                                 (float)group[j].bounding_box().bottom(), row_size);
                }
            }
            else if (mode == 1)
            {
                row = new TO_ROW();
                // Fisher-Yates shuffle of the insertion order.
                for (int j = size - 1; j > 0; --j)
                {
                    int k = g.Ri(j + 1);
                    (group[j], group[k]) = (group[k], group[j]);
                }
                for (int j = 0; j < size; ++j)
                {
                    row.insert_blob(group[j]);
                }
            }
            else
            {
                row = new TO_ROW(group[0], (float)group[0].bounding_box().top(),
                                 (float)group[0].bounding_box().bottom(), row_size);
                for (int j = 1; j < size; ++j)
                {
                    row.insert_blob(group[j]);
                }
            }
            initial.Add(ToRowLine(row));
            // Line and limits.
            int m1 = g.Range(-20, 20);
            int c1 = g.Range(-200, 200);
            int e1 = g.Range(0, 50);
            row.set_line(m1 / 16.0f, c1 / 4.0f, e1 / 8.0f);
            int gr = g.Range(-10, 10);
            int c2 = g.Range(-100, 400);
            int e2 = g.Range(0, 40);
            row.set_parallel_line(gr / 16.0f, c2 / 4.0f, e2 / 8.0f);
            int l1 = g.Range(-100, 300);
            int l2 = g.Range(-100, 300);
            row.set_limits(l1 / 2.0f, l2 / 2.0f);
            if (g.Ri(2) == 0)
            {
                row.compute_vertical_projection();
            }
            int reps = g.Range(-1, 4);
            if (g.Ri(4) == 0)
            {
                row.clear_rep_chars_marked();
            }
            else
            {
                row.set_num_repeated_sets(reps);
            }
            // Public scalar members.
            row.merged = g.Ri(10) == 0;
            row.all_caps = g.Ri(2) == 1;
            row.used_dm_model = g.Ri(2) == 1;
            row.pitch_decision = (PITCH_TYPE)g.Ri(7);
            row.fixed_pitch = g.Range(0, 60) / 2.0f;
            row.fp_space = g.Range(0, 60) / 2.0f;
            row.fp_nonsp = g.Range(0, 60) / 2.0f;
            row.pr_space = g.Range(0, 60) / 2.0f;
            row.pr_nonsp = g.Range(0, 60) / 2.0f;
            row.spacing = g.Range(0, 100) / 2.0f;
            row.xheight = g.Range(0, 100) / 4.0f;
            row.xheight_evidence = g.Range(0, 30);
            row.ascrise = g.Range(0, 40) / 4.0f;
            row.descdrop = -g.Range(0, 40) / 4.0f;
            row.body_size = g.Range(0, 100) / 4.0f;
            row.min_space = g.Range(0, 30);
            row.max_nonspace = g.Range(0, 30);
            row.space_threshold = g.Range(0, 30);
            row.kern_size = g.Range(0, 40) / 4.0f;
            row.space_size = g.Range(0, 80) / 4.0f;
            row.baseline = RandomSpline(ref g);
            int cells = g.Range(0, 3);
            ICOORDELT_IT cit = new ICOORDELT_IT(row.char_cells);
            for (int j = 0; j < cells; ++j)
            {
                int cx = g.Range(-50, 400);
                int cy = g.Range(-50, 400);
                cit.AddToEnd(new ICOORDELT((short)cx, (short)cy));
            }
            int reps_words = g.Range(0, 2);
            WERD_IT wit = new WERD_IT(row.rep_words);
            for (int j = 0; j < reps_words; ++j)
            {
                wit.AddToEnd(new WERD());
            }
            final_lines.Add(ToRowLine(row));
            rit.AddAfterThenMove(row);
            int kern = g.Range(-3, 40);
            int space = g.Range(-3, 80);
            ROW r = new ROW(row, (short)kern, (short)space);
            row_lines.Add(RowLine(r));
        }
        Emit(output, "to_rows_initial", initial);
        Emit(output, "to_rows_final", final_lines);
        List<string> in_list = new List<string>();
        TO_ROW_IT lit = new TO_ROW_IT(row_list);
        for (lit.MarkCyclePt(); !lit.CycledList(); lit.Forward())
        {
            in_list.Add(ToRowLine(lit.Data()));
        }
        Emit(output, "to_rows_list", in_list);
        Emit(output, "rows_from_to_rows", row_lines);
    }

    private static void BlockStage(List<string> output, List<C_BLOB> blobs, Pix grey, Pix thr_half,
                                   TO_ROW_LIST row_list, int w, int h, ref Rng g)
    {
        BLOCK blk = new BLOCK("tb", true, 1, 8, 0, 0, (short)w, (short)h);
        ICOORDELT_LIST points = new ICOORDELT_LIST();
        ICOORDELT_IT pit = new ICOORDELT_IT(points);
        int[][] pts = { new[] { 0, 0 }, new[] { 0, h }, new[] { w, h }, new[] { w, 0 } };
        foreach (int[] p in pts)
        {
            pit.AddToEnd(new ICOORDELT((short)p[0], (short)p[1]));
        }
        blk.pdblk.set_poly_block(new POLY_BLOCK(points, PolyBlockType.PT_FLOWING_TEXT));
        TO_BLOCK tb = new TO_BLOCK(blk);
        TO_BLOCK empty = new TO_BLOCK();
        {
            List<string> l = new List<string>();
            l.Add(ToBlockLine(empty, new Dictionary<BLOBNBOX, int>()));
            Emit(output, "tb_default", l);
        }
        List<BLOBNBOX> boxes = FreshBoxes(blobs, 4000, null);
        int n = boxes.Count;
        BLOBNBOX_LIST[] lists = { tb.blobs, tb.underlines, tb.noise_blobs, tb.small_blobs, tb.large_blobs,
                                  tb.small_word_blobs };
        BLOBNBOX_IT[] its =
        {
            new BLOBNBOX_IT(lists[0]), new BLOBNBOX_IT(lists[1]), new BLOBNBOX_IT(lists[2]),
            new BLOBNBOX_IT(lists[3]), new BLOBNBOX_IT(lists[4]), new BLOBNBOX_IT(lists[5]),
        };
        for (int i = 0; i < n; ++i)
        {
            int r = g.Ri(10);
            int target = r == 0 ? 1 : (r <= 2 ? 2 : (r <= 4 ? 3 : (r == 5 ? 4 : (r == 6 ? 5 : 0))));
            its[target].AddToEnd(boxes[i]);
        }
        Dictionary<BLOBNBOX, int> m = MakeMap(boxes);
        tb.pitch_decision = (PITCH_TYPE)g.Ri(7);
        tb.line_spacing = g.Range(0, 100) / 2.0f;
        tb.max_blob_size = g.Range(0, 100) / 2.0f;
        tb.baseline_offset = g.Range(0, 100) / 4.0f;
        tb.xheight = g.Range(0, 100) / 4.0f;
        tb.fixed_pitch = g.Range(0, 100) / 4.0f;
        tb.kern_size = g.Range(0, 100) / 4.0f;
        tb.space_size = g.Range(0, 100) / 4.0f;
        tb.min_space = g.Range(0, 30);
        tb.max_nonspace = g.Range(0, 30);
        tb.fp_space = g.Range(0, 100) / 4.0f;
        tb.fp_nonsp = g.Range(0, 100) / 4.0f;
        tb.pr_space = g.Range(0, 100) / 4.0f;
        tb.pr_nonsp = g.Range(0, 100) / 4.0f;
        // The rows of the previous stage move into the block.
        {
            TO_ROW_IT src = new TO_ROW_IT(row_list);
            TO_ROW_IT dest = new TO_ROW_IT(tb.get_rows());
            while (!src.Empty())
            {
                TO_ROW row = src.Extract()!;
                src.Forward();
                dest.AddToEnd(row);
                if (tb.key_row == null)
                {
                    tb.key_row = row;
                }
            }
        }
        {
            List<string> l = new List<string>();
            l.Add(ToBlockLine(tb, m));
            Emit(output, "tb_init", l);
        }
        // ReSetAndReFilterBlobs.
        int ls = g.Range(8, 60);
        tb.line_size = (float)ls;
        tb.ReSetAndReFilterBlobs();
        {
            List<string> l = new List<string>();
            l.Add(ToBlockLine(tb, m));
            for (int k = 0; k < 6; ++k)
            {
                List<BLOBNBOX> v = ListToVector(lists[k]);
                l.Add("list " + N(k) + " " + N(v.Count) + " " + Hex64(HashLines(BnbLines(v, m))));
            }
            Emit(output, "tb_refilter", l);
        }
        // DeleteUnownedNoise.
        for (int i = 0; i < n; ++i)
        {
            BLOBNBOX b = boxes[i];
            int noise = g.Ri(3);
            b.set_region_type(noise == 0 ? BlobRegionType.BRT_NOISE : BlobRegionType.BRT_UNKNOWN);
            int owned = g.Ri(6);
            b.set_owner(owned == 0 ? kOwner : null);
            SetRandomNeighbours(b, i, boxes, ref g);
        }
        tb.DeleteUnownedNoise();
        List<BLOBNBOX> survivors = new List<BLOBNBOX>();
        for (int k = 0; k < 6; ++k)
        {
            survivors.AddRange(ListToVector(lists[k]));
        }
        Dictionary<BLOBNBOX, int> m2 = MakeMap(survivors);
        {
            List<string> l = new List<string>();
            l.Add(ToBlockLine(tb, m2));
            Emit(output, "tb_delete", l);
        }
        // ComputeEdgeOffsets on blobs, small_blobs and noise_blobs.
        tb.ComputeEdgeOffsets(new Image(thr_half), new Image(grey));
        {
            List<string> l = new List<string>();
            ulong h1 = OffsetsHashOfBoxes(ListToVector(lists[0]));
            ulong h2 = OffsetsHashOfBoxes(ListToVector(lists[3]));
            ulong h3 = OffsetsHashOfBoxes(ListToVector(lists[2]));
            ulong h4 = OffsetsHashOfBoxes(ListToVector(lists[4]));
            l.Add("edges " + Hex64(h1) + " " + Hex64(h2) + " " + Hex64(h3) + " " + Hex64(h4));
            Emit(output, "tb_edges", l);
        }
        // Blobs with more than kMaxRotateSteps steps leave the lists before the rotation, like in the
        // single blob operations.
        {
            int pruned = 0;
            for (int k = 0; k < 5; ++k)
            {
                BLOBNBOX_IT it = new BLOBNBOX_IT(lists[k]);
                for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
                {
                    BLOBNBOX b = it.Data();
                    if (b.cblob() != null && CountSteps(b.cblob()!.out_list()) > kMaxRotateSteps)
                    {
                        it.Extract();
                        ++pruned;
                    }
                }
            }
            List<string> l = new List<string>();
            l.Add("pruned " + N(pruned));
            Emit(output, "tb_prune", l);
        }
        // Rotation of everything.
        for (int step = 0; step < 2; ++step)
        {
            int which = g.Ri(5);
            int steps = 0;
            for (int k = 0; k < 5; ++k)
            {
                BLOBNBOX_IT it = new BLOBNBOX_IT(lists[k]);
                for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
                {
                    if (it.Data().cblob() != null)
                    {
                        steps += CountSteps(it.Data().cblob()!.out_list());
                    }
                }
            }
            List<string> l = new List<string>();
            if (steps <= kMaxBlockRotateSteps)
            {
                tb.rotate(kRotations[which]);
                l.Add("rotate " + N(which));
            }
            else
            {
                l.Add("skipped " + N(which));
            }
            l.Add(ToBlockLine(tb, m2));
            for (int k = 0; k < 6; ++k)
            {
                List<BLOBNBOX> v = ListToVector(lists[k]);
                l.Add("list " + N(k) + " " + N(v.Count) + " " + Hex64(HashLines(BnbLines(v, m2))));
            }
            Emit(output, "tb_rotate" + N(step), l);
        }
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
        int n_outlines = baseList.Length();
        output.Add("I " + key + " " + N(w) + " " + N(h) + " " + N(n_outlines));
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
        int n = blobs.Count;
        output.Add("blobs " + N(n));
        if (n == 0)
        {
            output.Add("ENDIMAGE");
            return output;
        }

        // BLOBNBOX(C_BLOB*) for every blob.
        List<BLOBNBOX> boxes = new List<BLOBNBOX>();
        foreach (C_BLOB blob in blobs)
        {
            boxes.Add(new BLOBNBOX(blob));
        }
        Emit(output, "bnb_new", BnbLines(boxes, MakeMap(boxes)));
        SettersStage(output, boxes, ref g);
        QueriesStage(output, boxes, ref g);
        OpsStage(output, blobs, ref g);
        ChopStage(output, blobs, ref g);
        ListsStage(output, blobs, ref g);
        Pix grey = MakeGrey(bin);
        Pix thr_half = MakeThresholds(w, h, 2);
        Pix thr_same = MakeThresholds(w, h, 1);
        EdgesStage(output, blobs, grey, thr_half, thr_same);
        FunctionsStage(output, blobs, ref g);
        TO_ROW_LIST row_list = new TO_ROW_LIST();
        RowsStage(output, blobs, ref g, row_list);
        BlockStage(output, blobs, grey, thr_half, row_list, w, h, ref g);
        output.Add("ENDIMAGE");
        return output;
    }

    // ---- standalone cases -----------------------------------------------------------------------

    private static List<string> RunStandalone()
    {
        List<string> output = new List<string>();
        // The enum helpers.
        {
            List<string> l = new List<string>();
            string types = "";
            for (int t = 0; t < (int)BlobRegionType.BRT_COUNT; ++t)
            {
                BlobRegionType rt = (BlobRegionType)t;
                types += " " + N(t) + ":" + B(BLOBNBOX.IsTextType(rt)) + B(BLOBNBOX.IsImageType(rt)) +
                         B(BLOBNBOX.IsLineType(rt)) + B(BLOBNBOX.UnMergeableType(rt));
            }
            l.Add("types" + types);
            string dirs = "";
            for (int d = 0; d < (int)BlobNeighbourDir.BND_COUNT; ++d)
            {
                dirs += " " + N((int)BlobBoxFunctions.DirOtherWay((BlobNeighbourDir)d));
            }
            l.Add("dirs" + dirs);
            string dom = "";
            for (int a = 0; a < (int)BlobTextFlowType.BTFT_COUNT; ++a)
            {
                for (int b = 0; b < (int)BlobTextFlowType.BTFT_COUNT; ++b)
                {
                    dom += BlobBoxFunctions.DominatesInMerge((BlobTextFlowType)a, (BlobTextFlowType)b) ? "1" : "0";
                }
            }
            l.Add("dominates " + dom);
            Emit(output, "enum_helpers", l);
        }
        // Default objects.
        {
            List<string> l = new List<string>();
            BLOBNBOX d = new BLOBNBOX();
            l.Add(BnbLine(d, new Dictionary<BLOBNBOX, int>()));
            TO_ROW r = new TO_ROW();
            l.Add(ToRowLine(r));
            // A default QSPLINE has no arrays and cannot be copied (upstream reads a null pointer).
            int[] sxs = { 3, 90 };
            double[] scoef = { 0.0005, 0.25, 12.0 };
            r.baseline = new QSPLINE(1, sxs, scoef);
            ROW row = new ROW(r, 5, 9);
            l.Add(RowLine(row));
            TO_BLOCK t = new TO_BLOCK();
            l.Add(ToBlockLine(t, new Dictionary<BLOBNBOX, int>()));
            Emit(output, "defaults", l);
        }
        // Exact TO_ROW arithmetic cases: constructor, add_blob, set_parallel_line.
        {
            List<string> l = new List<string>();
            float[] tops = { 40.0f, 22.5f, 18.0f, 100.0f, 7.0f, 33.25f };
            float[] bottoms = { 10.0f, 20.0f, -3.5f, 90.0f, 6.0f, 30.0f };
            float[] sizes = { 12.0f, 25.0f, 60.0f, 3.0f };
            for (int a = 0; a < 6; ++a)
            {
                for (int s = 0; s < 4; ++s)
                {
                    BLOBNBOX b1 = new BLOBNBOX();
                    TO_ROW row = new TO_ROW(b1, tops[a], bottoms[a], sizes[s]);
                    string t = "ctor " + N(a) + " " + N(s) + " " + F(row.min_y()) + " " + F(row.max_y());
                    for (int c = 0; c < 6; ++c)
                    {
                        row.add_blob(new BLOBNBOX(), tops[c], bottoms[c], sizes[s]);
                        t += " " + F(row.min_y()) + "," + F(row.max_y());
                    }
                    row.set_parallel_line(0.3f, 17.0f, 1.25f);
                    t += " pl " + F(row.believability()) + " " + F(row.intercept());
                    l.Add(t);
                }
            }
            Emit(output, "to_row_arithmetic", l);
        }
        return output;
    }

    // ---- driver ---------------------------------------------------------------------------------

    private static string? Env(string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrEmpty(value) ? null : value;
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
    public void BlobnboxToRowAndToBlockMatchNative()
    {
        string? expectedPath = Env("TESS_BLOBBOX_EXPECTED");
        string? reference = Env("TESS_BLOBBOX_REFERENCE");
        string? binarize = Env("TESS_BINARIZE_REFERENCE");
        if (expectedPath == null || reference == null || binarize == null)
        {
            Assert.False(IsCi(),
                "TESS_BLOBBOX_EXPECTED, TESS_BLOBBOX_REFERENCE and TESS_BINARIZE_REFERENCE must be set in CI.");
            return;
        }
        Assert.True(File.Exists(expectedPath), $"Missing blobbox reference: {expectedPath}");
        full = Env("TESS_BLOBBOX_FULL") != null;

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
                Compare(RunStandalone(), expected, ref pos, "standalone");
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
            // 7 pages and 8 blocks, thresholding method 0.
            Assert.Equal(15, corpusImages);
        }
        output.WriteLine($"images {images}, result lines {lines}");
    }
}
