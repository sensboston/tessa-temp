// Differential test for textord/makerow (make_rows, make_single_row, every stage function, the row
// fitting, the x-height and the baseline splines) against the real upstream code
// (tests/native/makerow/harness.cpp).
//
// The harness reads no image of its own: the synthetic pages are written by it and read here, the
// corpus pages are the binarized pages of tools/reference/120-thresholding-image-references.sh. Every
// scenario of the harness is repeated on the port and must write the identical lines (sections
// "S name count hash" with the lines; a long section is shortened to its first 12 and last 4 lines,
// the hash covers all of them). The scenario code is mirrored from the harness: keep both files in
// step.
//
// The harness stops the real TextordPage before make_rows or make_single_row to get the blocks as they
// are before the stage; the port mirrors what TextordPage does before that point (find_components,
// the edge offsets, filter_blobs) and the dump of those blocks is compared too, so a difference in
// the mirror shows. The scenarios "full_*" run the real TextordPage of both sides, with make_rows and
// BaselineDetect, up to the stop at make_old_baselines (oldbasel is a later task; the port throws
// NotImplementedException there, the harness stops the run with ld --wrap).
//
// TESS_MAKEROW_EXPECTED names the harness output, TESS_MAKEROW_REFERENCE the directory with the
// synthetic images, TESS_BINARIZE_REFERENCE the binarized corpus pages. In CI a missing reference is
// a failure; locally the test is skipped. TESS_MAKEROW_FULL=1 (together with the harness variable
// MAKEROW_FULL) writes every line of every section, for debugging a mismatch.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Leptonica;
using Tesseract.CCMain;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using Xunit.Abstractions;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;
using BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>.Iterator;
using BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using CCStructBase = Tesseract.CCStruct.CCStruct;
using TextordClass = Tesseract.Textord.Textord;
using TO_BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>.Iterator;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;
using TO_ROW_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>.Iterator;
using TO_ROW_LIST = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>;

namespace Tesseract.Tests.Textord;

public sealed class MakerowDifferentialTests
{
    private const ulong kBasis = 14695981039346656037UL;

    private readonly ITestOutputHelper output;

    public MakerowDifferentialTests(ITestOutputHelper output)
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

    private static void Mix(ref ulong h, long v)
    {
        unchecked
        {
            h ^= (ulong)v;
            h *= 1099511628211UL;
        }
    }

    private static string Hex64(ulong v) => v.ToString("x16", CultureInfo.InvariantCulture);

    private static string Hex32(uint v) => v.ToString("x8", CultureInfo.InvariantCulture);

    private static string N(long v) => v.ToString(CultureInfo.InvariantCulture);

    private static string B(bool v) => v ? "1" : "0";

    // A float as the hex of its bits; the bits of a NaN depend on the platform, so it is just "nan".
    private static string F(float f) => float.IsNaN(f) ? "nan" : Hex32(BitConverter.SingleToUInt32Bits(f));

    private static string D(double d) => double.IsNaN(d) ? "nan" : Hex64(BitConverter.DoubleToUInt64Bits(d));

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

    private static void Emit(List<string> output, string name, string line)
    {
        Emit(output, name, new List<string> { line });
    }

    private static string BoxText(TBOX b)
    {
        return N(b.left()) + "," + N(b.bottom()) + "," + N(b.right()) + "," + N(b.top());
    }

    private static TBOX MkBox(int l, int b, int r, int t)
    {
        return new TBOX((short)l, (short)b, (short)r, (short)t);
    }

    // ---- blobs ----------------------------------------------------------------------------------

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

    // The signature of a blob in a row: the box and the flags that makerow changes.
    private static string BlobSig(BLOBNBOX b)
    {
        return BoxText(b.bounding_box()) + " " + B(b.joined_to_prev()) + " " + N(b.repeated_set()) + " " +
               N((int)b.flow()) + " " + B(b.owns_cblob_) + " " +
               (b.cblob() != null ? Hex64(BlobHash(b.cblob()!)) : "-");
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

    private static string BlobsText(BLOBNBOX_LIST list)
    {
        List<string> l = new List<string>();
        foreach (BLOBNBOX b in ListToVector(list))
        {
            l.Add(BlobSig(b));
        }
        return N(l.Count) + ":" + Hex64(HashLines(l));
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
            s.Append(' ').Append(D(q.quadratics![i].a)).Append(',').Append(F(q.quadratics[i].b)).Append(',')
                .Append(F(q.quadratics[i].c));
        }
        return s.ToString();
    }

    private static string StatsText(STATS s, int lo, int hi)
    {
        ulong h = kBasis;
        for (int v = lo; v <= hi; ++v)
        {
            Mix(ref h, s.pile_count(v));
        }
        return N(s.get_total()) + " " + Hex64(h) + " " + N(s.mode());
    }

    // ---- dumps of rows and blocks -----------------------------------------------------------------

    private static string RowLine(TO_ROW r)
    {
        StringBuilder s = new StringBuilder();
        List<BLOBNBOX> v = ListToVector(r.blob_list());
        s.Append("TR ").Append(BlobsText(r.blob_list())).Append(' ').Append(B(r.merged)).Append(B(r.all_caps))
            .Append(B(r.used_dm_model)).Append(' ').Append(F(r.spacing)).Append(' ').Append(F(r.xheight))
            .Append(' ').Append(N(r.xheight_evidence)).Append(' ').Append(F(r.ascrise)).Append(' ')
            .Append(F(r.descdrop)).Append(' ').Append(F(r.body_size)).Append(' ').Append(F(r.max_y()))
            .Append(' ').Append(F(r.min_y())).Append(' ').Append(F(r.initial_min_y())).Append(' ')
            .Append(F(r.line_m())).Append(' ').Append(F(r.line_c())).Append(' ').Append(F(r.line_error()))
            .Append(' ').Append(F(r.parallel_c())).Append(' ').Append(F(r.parallel_error())).Append(' ')
            .Append(F(r.believability())).Append(' ').Append(F(r.intercept())).Append(' ')
            .Append(N(r.num_repeated_sets())).Append(' ').Append(B(r.rep_chars_marked())).Append(" bl ")
            .Append(SplineText(r.baseline));
        if (v.Count <= 6)
        {
            s.Append(" b");
            foreach (BLOBNBOX b in v)
            {
                s.Append(' ').Append(BoxText(b.bounding_box()));
            }
        }
        return s.ToString();
    }

    // The block: its fields, the sizes and hashes of its lists, then every row.
    private static List<string> BlockLines(TO_BLOCK t)
    {
        List<string> l = new List<string>();
        int key = -1;
        {
            TO_ROW_IT it = new TO_ROW_IT(t.get_rows());
            int i = 0;
            for (it.MarkCyclePt(); !it.CycledList(); it.Forward(), ++i)
            {
                if (ReferenceEquals(it.Data(), t.key_row))
                {
                    key = i;
                }
            }
        }
        StringBuilder s = new StringBuilder();
        s.Append("TB ").Append(F(t.line_spacing)).Append(' ').Append(F(t.line_size)).Append(' ')
            .Append(F(t.max_blob_size)).Append(' ').Append(F(t.baseline_offset)).Append(' ').Append(F(t.xheight))
            .Append(" key ").Append(N(key)).Append(" rows ").Append(N(t.get_rows().Length())).Append(" blobs ")
            .Append(BlobsText(t.blobs)).Append(" ul ").Append(BlobsText(t.underlines)).Append(" nz ")
            .Append(BlobsText(t.noise_blobs)).Append(" sm ").Append(BlobsText(t.small_blobs)).Append(" lg ")
            .Append(BlobsText(t.large_blobs));
        if (t.block != null)
        {
            s.Append(" blk ").Append(BoxText(t.block.pdblk.bounding_box()));
        }
        l.Add(s.ToString());
        TO_ROW_IT rit = new TO_ROW_IT(t.get_rows());
        for (rit.MarkCyclePt(); !rit.CycledList(); rit.Forward())
        {
            l.Add(RowLine(rit.Data()));
        }
        return l;
    }

    private static void EmitBlock(List<string> output, string name, TO_BLOCK t)
    {
        Emit(output, name, BlockLines(t));
    }

    private static void EmitState(List<string> output, string name, TO_BLOCK_LIST tbs)
    {
        int idx = 0;
        TO_BLOCK_IT it = new TO_BLOCK_IT(tbs);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward(), ++idx)
        {
            EmitBlock(output, name + ":b" + N(idx), it.Data());
        }
    }

    // ---- grey and threshold images ------------------------------------------------------------------

    // A grey image of the same size as the page: 30 for black, 220 for white, plus a position pattern.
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

    // The edge strengths, directions and sub-pixel positions that ComputeEdgeOffsets stored in the outlines.
    private static void OffsetsHash(IntrusiveForwardList<C_OUTLINE> list, ref ulong h)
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
                Mix(ref h, BitConverter.SingleToUInt32Bits(f.x()));
                Mix(ref h, BitConverter.SingleToUInt32Bits(f.y()));
                pos += o.step(s);
            }
            OffsetsHash(o.child(), ref h);
        }
    }

    private static void OffsetsOfList(BLOBNBOX_LIST list, ref ulong h)
    {
        foreach (BLOBNBOX b in ListToVector(list))
        {
            if (b.cblob() != null)
            {
                OffsetsHash(b.cblob()!.out_list(), ref h);
            }
        }
    }

    // ---- parameters -------------------------------------------------------------------------------

    private static readonly (string, string)[] kNoSettings = Array.Empty<(string, string)>();

    private static readonly (string, string)[] kNoOldBaselines = { ("textord_old_baselines", "0") };

    private static readonly (string, string)[] kVar1 =
    {
        ("textord_old_baselines", "0"), ("textord_straight_baselines", "1"), ("textord_lms_line_trials", "3"),
    };

    private static readonly (string, string)[] kVar2 =
    {
        ("textord_old_baselines", "0"), ("textord_parallel_baselines", "0"), ("textord_spline_medianwin", "4"),
        ("textord_spline_minblobs", "4"), ("textord_spline_shift_fraction", "0.004"),
    };

    private static readonly (string, string)[] kVar3 =
    {
        ("textord_old_baselines", "0"), ("textord_fix_xheight_bug", "0"), ("textord_new_initial_xheight", "0"),
        ("textord_biased_skewcalc", "0"), ("textord_interpolating_skew", "0"), ("textord_single_height_mode", "1"),
    };

    private static readonly (string, string)[] kVar4 =
    {
        ("textord_old_baselines", "0"), ("textord_min_xheight", "6"), ("textord_minxh", "0.2"),
        ("textord_xheight_mode_fraction", "0.3"), ("textord_ascheight_mode_fraction", "0.05"),
        ("textord_skew_ile", "0.3"), ("textord_linespace_iqrlimit", "0.5"), ("textord_excess_blobsize", "1.5"),
        ("textord_underline_width", "1.2"), ("textord_chop_width", "1"), ("textord_max_blob_overlaps", "2"),
        ("textord_occupancy_threshold", "0.3"), ("textord_overlap_x", "0.3"), ("textord_expansion_factor", "1.2"),
        ("textord_skew_lag", "0.05"), ("textord_skewsmooth_offset", "3"), ("textord_skewsmooth_offset2", "2"),
        ("textord_fix_makerow_bug", "0"),
    };

    // A fresh engine of the port (upstream: CCStruct, Textord and ParamUtils::SetParam; the parameters
    // are per instance here, so nothing has to be restored).
    private sealed class Engine
    {
        internal readonly LstmParams Params = new LstmParams();
        internal readonly CCStructBase Cc;
        internal readonly TextordClass Tx;

        internal Engine()
        {
            Cc = new CCStructBase(Params);
            Tx = new TextordClass(Cc);
        }

        internal void Set(IEnumerable<(string, string)> settings)
        {
            foreach ((string name, string value) in settings)
            {
                bool ok = ParamUtils.SetParam(name, value, SetParamConstraint.None, Params.GlobalParams,
                                              Params.MemberParams);
                Assert.True(ok, "cannot set parameter " + name);
            }
        }
    }

    // ---- the image of a scenario ------------------------------------------------------------------

    private sealed class Pages
    {
        internal Pix bin = null!;
        internal Image img = null!;
        internal int w;
        internal int h;
        internal Pix grey = null!;
        internal Pix thr_half = null!;
        internal Pix thr_same = null!;
    }

    private static BLOCK FullBlock(int w, int h)
    {
        return new BLOCK("", true, 0, 0, 0, 0, (short)w, (short)h);
    }

    // The kind of block set: 0 one block over the page, 3 two blocks side by side, 5 a text block, an
    // image block and a block without a polygon.
    private static void FillBlocks(BLOCK_LIST blocks, int kind, int w, int h)
    {
        BLOCK_IT it = new BLOCK_IT(blocks);
        if (kind == 3)
        {
            it.AddToEnd(new BLOCK("", true, 0, 0, 0, 0, (short)(w / 2), (short)h));
            it.AddToEnd(new BLOCK("", true, 0, 0, (short)(w / 2), 0, (short)w, (short)h));
            return;
        }
        if (kind == 5)
        {
            BLOCK a = new BLOCK("", true, 0, 0, 0, 0, (short)(w / 3), (short)h);
            a.pdblk.set_poly_block(new POLY_BLOCK(MkBox(0, 0, w / 3, h), PolyBlockType.PT_FLOWING_TEXT));
            BLOCK b = new BLOCK("", true, 0, 0, (short)(w / 3), 0, (short)(2 * w / 3), (short)h);
            b.pdblk.set_poly_block(new POLY_BLOCK(MkBox(w / 3, 0, 2 * w / 3, h), PolyBlockType.PT_FLOWING_IMAGE));
            BLOCK c = new BLOCK("", true, 0, 0, (short)(2 * w / 3), 0, (short)w, (short)h);
            it.AddToEnd(a);
            it.AddToEnd(b);
            it.AddToEnd(c);
            return;
        }
        it.AddToEnd(FullBlock(w, h));
    }

    // The engine of a scenario and the blocks up to the first stage of makerow.
    private sealed class Prep
    {
        internal readonly Engine E = new Engine();
        internal readonly BLOCK_LIST blocks = new BLOCK_LIST();
        internal readonly TO_BLOCK_LIST tbs = new TO_BLOCK_LIST();
        internal readonly BLOBNBOX_LIST dia = new BLOBNBOX_LIST();
        internal string stage = "none";
        internal float gradient = -7.0f;
        internal int w;
        internal int h;
    }

    // The native harness runs the real TextordPage with the stages of makerow either stopping the run
    // (passReal false) or running (passReal true, the run stops at make_old_baselines). Without passReal the
    // port does by hand what TextordPage does before the stage: find_components and the edge offsets of
    // the blocks, or filter_blobs for blocks that were prefilled (kind not 0).
    private static Prep Prepare(Pages pg, int kind, PageSegMode psm, bool passReal, bool useGrey = false,
                                bool half = false)
    {
        Prep p = new Prep();
        p.w = pg.w;
        p.h = pg.h;
        FillBlocks(p.blocks, kind, pg.w, pg.h);
        if (kind != 0)
        {
            p.E.Tx.find_components(pg.img, p.blocks, p.tbs);
        }
        Image? grey = useGrey ? new Image(pg.grey) : null;
        Image? thr = useGrey ? new Image(half ? pg.thr_half : pg.thr_same) : null;
        if (passReal)
        {
            try
            {
                p.E.Tx.TextordPage(psm, new FCOORD(1.0f, 0.0f), pg.w, pg.h, pg.img, thr, grey, false, p.dia,
                                   p.blocks, p.tbs, ref p.gradient);
            }
            catch (NotImplementedException ex)
            {
                // The message of the call site starts with the name of the stage; the harness names the
                // call of oldbasel.cpp that it stops at make_old_baselines.
                string msg = ex.Message;
                int sp = msg.IndexOf(' ');
                p.stage = sp < 0 ? msg : msg.Substring(0, sp);
                if (p.stage == "oldbasel")
                {
                    p.stage = "make_old_baselines";
                }
            }
            return p;
        }
        if (p.tbs.Empty())
        {
            p.E.Tx.find_components(pg.img, p.blocks, p.tbs);
            TO_BLOCK_IT it = new TO_BLOCK_IT(p.tbs);
            for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
            {
                it.Data().ComputeEdgeOffsets(thr, grey);
            }
        }
        else if (!PageSegModes.PSM_SPARSE(psm))
        {
            p.E.Tx.filter_blobs(PageTr(p), p.tbs, true);
        }
        if (PageSegModes.PSM_LINE_FIND_ENABLED(psm))
        {
            p.stage = "make_rows";
        }
        else if (!PageSegModes.PSM_SPARSE(psm))
        {
            p.stage = "make_single_row";
        }
        else
        {
            p.stage = "BaselineDetect";
        }
        return p;
    }

    private static ICOORD PageTr(Prep p)
    {
        return new ICOORD((short)p.w, (short)p.h);
    }

    private static void EmitPrep(List<string> output, string name, Prep p)
    {
        Emit(output, name, "stage " + p.stage + " " + F(p.gradient));
        EmitState(output, name, p.tbs);
    }

    // ---- scenarios on a page --------------------------------------------------------------------------

    // The state before make_rows / make_single_row, then the stage.
    private static void RunTp(List<string> output, string name, Pages pg, int kind, PageSegMode psm,
                              (string, string)[] settings)
    {
        Prep p = Prepare(pg, kind, psm, false);
        p.E.Set(settings);
        EmitPrep(output, name + ":prep", p);
        float g;
        if (p.stage == "make_single_row")
        {
            TO_BLOCK_IT it = new TO_BLOCK_IT(p.tbs);
            g = p.E.Tx.makerow.make_single_row(psm != PageSegMode.PSM_RAW_LINE, it.Data(), p.tbs);
        }
        else
        {
            g = p.E.Tx.makerow.make_rows(PageTr(p), p.tbs);
        }
        Emit(output, name + ":g", F(g));
        EmitState(output, name, p.tbs);
    }

    // The real TextordPage with the stages of makerow passed through; with grey and threshold images the
    // edge offsets of all the blobs are compared too.
    private static void RunFull(List<string> output, string name, Pages pg, int kind, PageSegMode psm,
                                bool useGrey = false, bool half = false)
    {
        Prep p = Prepare(pg, kind, psm, true, useGrey, half);
        EmitPrep(output, name, p);
        if (useGrey)
        {
            ulong h = kBasis;
            TO_BLOCK_IT it = new TO_BLOCK_IT(p.tbs);
            for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
            {
                TO_BLOCK t = it.Data();
                OffsetsOfList(t.blobs, ref h);
                OffsetsOfList(t.noise_blobs, ref h);
                OffsetsOfList(t.small_blobs, ref h);
                OffsetsOfList(t.large_blobs, ref h);
                OffsetsOfList(t.underlines, ref h);
                TO_ROW_IT rit = new TO_ROW_IT(t.get_rows());
                for (rit.MarkCyclePt(); !rit.CycledList(); rit.Forward())
                {
                    OffsetsOfList(rit.Data().blob_list(), ref h);
                }
            }
            Emit(output, name + ":offsets", Hex64(h));
        }
    }

    // make_initial_textrows, compute_page_skew and the stages of cleanup_rows_making one by one.
    private static void RunStaged(List<string> output, string name, Pages pg, int kind)
    {
        Prep p = Prepare(pg, kind, kind == 0 ? PageSegMode.PSM_SINGLE_BLOCK : PageSegMode.PSM_AUTO, false);
        Makerow mr = p.E.Tx.makerow;
        ICOORD page_tr = PageTr(p);
        FCOORD rotation = new FCOORD(1.0f, 0.0f);
        TO_BLOCK_IT block_it = new TO_BLOCK_IT(p.tbs);
        for (block_it.MarkCyclePt(); !block_it.CycledList(); block_it.Forward())
        {
            mr.make_initial_textrows(page_tr, block_it.Data(), rotation, true);
        }
        EmitState(output, name + ":init", p.tbs);
        mr.compute_page_skew(p.tbs, out float port_m, out float port_err);
        Emit(output, name + ":skew", F(port_m) + " " + F(port_err));
        int idx = 0;
        for (block_it.MarkCyclePt(); !block_it.CycledList(); block_it.Forward(), ++idx)
        {
            TO_BLOCK block = block_it.Data();
            string bas = name + ":b" + N(idx);
            int edge = block.block!.pdblk.bounding_box().left();
            mr.fit_parallel_rows(block, port_m, rotation, edge, false);
            EmitBlock(output, bas + ":fpr", block);
            mr.delete_non_dropout_rows(block, port_m, rotation, edge, false);
            EmitBlock(output, bas + ":dnd", block);
            mr.expand_rows(page_tr, block, port_m, rotation, edge, true);
            EmitBlock(output, bas + ":exp", block);
            BLOBNBOX_IT blob_it = new BLOBNBOX_IT(block.blobs);
            TO_ROW_IT row_it = new TO_ROW_IT(block.get_rows());
            for (row_it.MarkCyclePt(); !row_it.CycledList(); row_it.Forward())
            {
                blob_it.AddListAfter(row_it.Data().blob_list());
            }
            mr.assign_blobs_to_rows(block, port_m, 1, false, false, false);
            EmitBlock(output, bas + ":as1", block);
            blob_it.SetToList(block.blobs);
            blob_it.AddListAfter(block.large_blobs);
            mr.assign_blobs_to_rows(block, port_m, 2, true, true, false);
            EmitBlock(output, bas + ":as2", block);
            blob_it.SetToList(block.blobs);
            blob_it.AddListAfter(block.noise_blobs);
            blob_it.AddListAfter(block.small_blobs);
            mr.assign_blobs_to_rows(block, port_m, 3, false, false, false);
            EmitBlock(output, bas + ":as3", block);
        }
    }

    // The stages that expand_rows runs before its loop.
    private static void RunExpandStages(List<string> output, string name, Pages pg)
    {
        Prep p = Prepare(pg, 0, PageSegMode.PSM_SINGLE_BLOCK, false);
        Makerow mr = p.E.Tx.makerow;
        ICOORD page_tr = PageTr(p);
        FCOORD rotation = new FCOORD(1.0f, 0.0f);
        TO_BLOCK_IT block_it = new TO_BLOCK_IT(p.tbs);
        for (block_it.MarkCyclePt(); !block_it.CycledList(); block_it.Forward())
        {
            mr.make_initial_textrows(page_tr, block_it.Data(), rotation, true);
        }
        mr.compute_page_skew(p.tbs, out float port_m, out float port_err);
        int idx = 0;
        for (block_it.MarkCyclePt(); !block_it.CycledList(); block_it.Forward(), ++idx)
        {
            TO_BLOCK block = block_it.Data();
            string bas = name + ":b" + N(idx);
            int edge = block.block!.pdblk.bounding_box().left();
            mr.fit_parallel_rows(block, port_m, rotation, edge, false);
            mr.delete_non_dropout_rows(block, port_m, rotation, edge, false);
            Makerow.adjust_row_limits(block);
            EmitBlock(output, bas + ":adj", block);
            if (!block.get_rows().Empty())
            {
                mr.compute_row_stats(block, true);
                EmitBlock(output, bas + ":crs", block);
            }
            mr.assign_blobs_to_rows(block, port_m, 4, true, false, false);
            EmitBlock(output, bas + ":as4", block);
            if (!block.get_rows().Empty())
            {
                mr.fit_parallel_rows(block, port_m, rotation, edge, false);
                EmitBlock(output, bas + ":fpr", block);
            }
        }
    }

    // vigorous_noise_removal on the rows that make_rows made.
    private static void RunNoise(List<string> output, string name, Pages pg)
    {
        Prep p = Prepare(pg, 0, PageSegMode.PSM_SINGLE_BLOCK, false);
        p.E.Tx.makerow.make_rows(PageTr(p), p.tbs);
        TO_BLOCK_IT block_it = new TO_BLOCK_IT(p.tbs);
        int idx = 0;
        for (block_it.MarkCyclePt(); !block_it.CycledList(); block_it.Forward(), ++idx)
        {
            Makerow.vigorous_noise_removal(block_it.Data());
            EmitBlock(output, name + ":b" + N(idx), block_it.Data());
        }
    }

    // What BaselineDetect does to the rows of a block after make_rows. mode 0: the splines
    // (textord_old_baselines is set by the caller), mode 1: fake splines from the row lines, mode 2:
    // make_spline_rows that stops at make_old_baselines.
    private static void RunBaseline(List<string> output, string name, Pages pg, int kind, int mode, bool heavy,
                                    (string, string)[] settings)
    {
        Prep p = Prepare(pg, kind, kind == 0 ? PageSegMode.PSM_SINGLE_BLOCK : PageSegMode.PSM_AUTO, false);
        p.E.Set(settings);
        Makerow mr = p.E.Tx.makerow;
        ICOORD page_tr = PageTr(p);
        float g = mr.make_rows(page_tr, p.tbs);
        Emit(output, name + ":g", F(g));
        TO_BLOCK_IT block_it = new TO_BLOCK_IT(p.tbs);
        int idx = 0;
        for (block_it.MarkCyclePt(); !block_it.CycledList(); block_it.Forward(), ++idx)
        {
            TO_BLOCK block = block_it.Data();
            string bas = name + ":b" + N(idx);
            FCOORD rotation = new FCOORD(1.0f, 0.0f);
            float gradient = mode == 1 ? 0.0f : g;
            if (heavy)
            {
                Makerow.vigorous_noise_removal(block);
                EmitBlock(output, bas + ":nr", block);
            }
            mr.separate_underlines(block, gradient, rotation, true);
            EmitBlock(output, bas + ":sep", block);
            mr.pre_associate_blobs(page_tr, block, rotation, true);
            EmitBlock(output, bas + ":pre", block);
            if (mode == 1)
            {
                TBOX block_box = block.block!.pdblk.bounding_box();
                TO_ROW_IT row_it = new TO_ROW_IT(block.get_rows());
                for (row_it.MarkCyclePt(); !row_it.CycledList(); row_it.Forward())
                {
                    TO_ROW row = row_it.Data();
                    int[] xstarts = { block_box.left(), block_box.right() };
                    double[] coeffs = { 0.0, row.line_m(), row.line_c() };
                    row.baseline = new QSPLINE(1, xstarts, coeffs);
                    p.E.Tx.compute_row_xheight(row, block.block!.classify_rotation(), row.line_m(),
                                               (int)block.line_size);
                }
                EmitBlock(output, bas + ":fake", block);
            }
            else
            {
                string stage = "none";
                try
                {
                    p.E.Tx.make_spline_rows(block, gradient, true);
                }
                catch (NotImplementedException ex)
                {
                    Assert.Equal("oldbasel (M3.9)", ex.Message);
                    stage = "make_old_baselines";
                }
                Emit(output, bas + ":stage", stage);
                EmitBlock(output, bas + ":spl", block);
                if (mode == 2)
                {
                    continue;
                }
            }
            p.E.Tx.compute_block_xheight(block, gradient);
            EmitBlock(output, bas + ":xh", block);
        }
    }

    private static List<string> RunImage(string key, Pix bin)
    {
        List<string> output = new List<string>();
        Pages pg = new Pages();
        pg.bin = bin;
        pg.img = new Image(bin);
        pg.w = bin.Width;
        pg.h = bin.Height;
        pg.grey = MakeGrey(bin);
        pg.thr_half = MakeThresholds(pg.w, pg.h, 2);
        pg.thr_same = MakeThresholds(pg.w, pg.h, 1);
        output.Add("I " + key + " " + N(pg.w) + " " + N(pg.h));

        RunTp(output, "tp_block", pg, 0, PageSegMode.PSM_SINGLE_BLOCK, kNoSettings);
        RunTp(output, "tp_two", pg, 3, PageSegMode.PSM_AUTO, kNoSettings);
        RunTp(output, "tp_three", pg, 5, PageSegMode.PSM_AUTO, kNoSettings);
        RunTp(output, "tp_line", pg, 0, PageSegMode.PSM_SINGLE_LINE, kNoSettings);
        RunTp(output, "tp_raw", pg, 0, PageSegMode.PSM_RAW_LINE, kNoSettings);
        RunTp(output, "tp_word", pg, 0, PageSegMode.PSM_SINGLE_WORD, kNoSettings);
        RunTp(output, "tp_v4", pg, 0, PageSegMode.PSM_SINGLE_BLOCK, kVar4);
        RunFull(output, "full_block", pg, 0, PageSegMode.PSM_SINGLE_BLOCK);
        RunFull(output, "full_two", pg, 3, PageSegMode.PSM_AUTO);
        RunFull(output, "full_line", pg, 0, PageSegMode.PSM_SINGLE_LINE);
        RunFull(output, "full_grey", pg, 0, PageSegMode.PSM_SINGLE_BLOCK, true, false);
        RunFull(output, "full_vert", pg, 0, PageSegMode.PSM_SINGLE_BLOCK_VERT_TEXT, true, true);
        RunFull(output, "full_char", pg, 0, PageSegMode.PSM_SINGLE_CHAR, true, true);
        RunStaged(output, "st_block", pg, 0);
        RunStaged(output, "st_two", pg, 3);
        RunExpandStages(output, "ex_block", pg);
        RunNoise(output, "nr_block", pg);
        RunBaseline(output, "bl_def", pg, 0, 0, false, kNoOldBaselines);
        RunBaseline(output, "bl_heavy", pg, 0, 0, true, kNoOldBaselines);
        RunBaseline(output, "bl_two", pg, 3, 0, false, kNoOldBaselines);
        RunBaseline(output, "bl_fake", pg, 0, 1, false, kNoOldBaselines);
        RunBaseline(output, "bl_old", pg, 0, 2, false, kNoSettings);
        RunBaseline(output, "bl_v1", pg, 0, 0, false, kVar1);
        RunBaseline(output, "bl_v2", pg, 0, 0, false, kVar2);
        RunBaseline(output, "bl_v3", pg, 0, 0, false, kVar3);
        RunBaseline(output, "bl_v4", pg, 0, 0, false, kVar4);
        output.Add("ENDIMAGE");
        return output;
    }

    // ---- random synthetic configurations -----------------------------------------------------------

    private static BLOBNBOX MkBlob(int l, int b, int r, int t)
    {
        BLOBNBOX bb = new BLOBNBOX();
        bb.set_bounding_box(MkBox(l, b, r, t));
        return bb;
    }

    // A row of n blobs along a line (integer slope in thousandths), with the sizes of the blobs of a
    // text line (x-height blobs, ascenders, descenders, small and big ones, noise in y).
    private static TO_ROW GenRow(ref Rng g, int n, int bas, int sl, int xh, int line_size, bool allow_joined, int x0)
    {
        TO_ROW? row = null;
        int x = x0;
        for (int i = 0; i < n; ++i)
        {
            int w = g.Range(3, 16);
            int kind = g.Ri(10);
            int hgt;
            int drop = 0;
            if (kind < 5)
            {
                hgt = xh + g.Range(-1, 1);
            }
            else if (kind < 7)
            {
                hgt = xh + xh / 2 + g.Range(0, 3);
            }
            else if (kind < 8)
            {
                hgt = xh + g.Range(0, 2);
                drop = xh / 3 + g.Range(0, 2);
            }
            else if (kind < 9)
            {
                hgt = xh / 3 + g.Range(0, 2);
            }
            else
            {
                hgt = xh * 2 + g.Range(0, 5);
            }
            int noise = g.Range(-2, 2);
            if (g.Ri(10) == 0)
            {
                noise += g.Range(-9, 9);
            }
            int bottom = bas + x * sl / 1000 + noise - drop;
            int top = bottom + hgt;
            BLOBNBOX b = MkBlob(x, bottom, x + w, top);
            if (allow_joined && i > 0 && g.Ri(12) == 0)
            {
                b.joined = true;
            }
            if (row == null)
            {
                row = new TO_ROW(b, (float)top, (float)bottom, (float)line_size);
            }
            else
            {
                row.add_blob(b, (float)top, (float)bottom, (float)line_size);
            }
            x += w + g.Range(1, 7);
            if (g.Ri(15) == 0)
            {
                x += g.Range(8, 30);
            }
        }
        return row!;
    }

    // The line of a generated row, like fit_lms_line would set it (but with chosen values).
    private static void SetRowLine(ref Rng g, TO_ROW row, int bas, int sl)
    {
        float m = (float)sl / 1000.0f;
        float c = (float)bas;
        float err = (float)g.Range(0, 30) / 10.0f;
        row.set_line(m, c, err);
        row.set_parallel_line(m, c, err);
    }

    private static void SuiteHeightModes(List<string> output)
    {
        Rng g = new Rng { state = 0x1001UL };
        List<string> l = new List<string>();
        for (int c = 0; c < 400; ++c)
        {
            int mn = g.Range(0, 40);
            int mx = mn + g.Range(1, 50);
            STATS st = new STATS(mn, mx);
            int piles = g.Range(1, 25);
            for (int i = 0; i < piles; ++i)
            {
                int v = g.Range(mn, mx);
                int cnt = g.Range(1, 30);
                st.add(v, cnt);
            }
            int maxmodes = g.Range(1, 12);
            int[] modes = new int[12];
            for (int i = 0; i < 12; ++i)
            {
                modes[i] = -1;
            }
            int n = Makerow.compute_height_modes(st, mn, mx, modes, maxmodes);
            string s = N(c) + " " + N(n);
            for (int i = 0; i < maxmodes; ++i)
            {
                s += " " + N(modes[i]);
            }
            l.Add(s);
        }
        Emit(output, "hmodes", l);
    }

    private static void SuiteXheightModes(List<string> output, string name, (string, string)[] settings, ulong seed)
    {
        Engine e = new Engine();
        e.Set(settings);
        Rng g = new Rng { state = seed };
        List<string> l = new List<string>();
        for (int c = 0; c < 600; ++c)
        {
            int mn = g.Range(2, 20);
            int mx = mn + g.Range(5, 60);
            STATS h = new STATS(mn, mx);
            STATS fl = new STATS(mn, mx);
            int nm = g.Range(1, 5);
            for (int i = 0; i < nm; ++i)
            {
                int v = g.Range(mn, mx);
                int cnt = g.Range(2, 40);
                h.add(v, cnt);
                if (g.Ri(3) == 0)
                {
                    int fc = g.Range(0, cnt);
                    fl.add(v, fc);
                }
                if (g.Ri(2) == 0)
                {
                    // An ascender pile at about 1.4 times the height.
                    int a = v + v * g.Range(25, 90) / 100;
                    int acnt = g.Range(1, 12);
                    if (a <= mx)
                    {
                        h.add(a, acnt);
                    }
                }
            }
            int noise = g.Range(0, 10);
            for (int i = 0; i < noise; ++i)
            {
                int v = g.Range(mn, mx);
                int cnt = g.Range(1, 4);
                h.add(v, cnt);
            }
            bool cap_only = g.Ri(4) == 0;
            float xh = (g.Ri(5) == 0) ? 5.5f : 0.0f;
            float asc = (g.Ri(5) == 0) ? 3.0f : 0.0f;
            int r = e.Tx.makerow.compute_xheight_from_modes(h, fl, cap_only, mn, mx, ref xh, ref asc);
            l.Add(N(c) + " " + N(r) + " " + F(xh) + " " + F(asc) + " " + StatsText(h, mn, mx) + " " +
                  StatsText(fl, mn, mx));
        }
        Emit(output, name, l);
    }

    // Row-level functions on generated rows, for several settings of the spline parameters.
    private static void SuiteRows(List<string> output, string name, (string, string)[] settings, ulong seed,
                                  bool medianwin_ok)
    {
        Engine e = new Engine();
        e.Set(settings);
        Makerow mr = e.Tx.makerow;
        Rng g = new Rng { state = seed };
        List<string> l = new List<string>();
        for (int c = 0; c < 160; ++c)
        {
            int n = g.Range(1, 60);
            int bas = g.Range(100, 400);
            int sl = g.Range(-60, 60);
            int xh = g.Range(8, 30);
            int ls = g.Range(10, 50);
            TO_ROW row = GenRow(ref g, n, bas, sl, xh, ls, true, g.Range(0, 50));
            SetRowLine(ref g, row, bas, sl);
            TO_BLOCK block = new TO_BLOCK();
            block.line_size = (float)ls;
            string tag = "c" + N(c) + " ";
            // fit_lms_line and fit_parallel_lms on the row.
            Makerow.fit_lms_line(row);
            l.Add(tag + "lms " + RowLine(row));
            float gradient = (float)g.Range(-30, 30) / 1000.0f;
            mr.fit_parallel_lms(gradient, row);
            l.Add(tag + "plms " + RowLine(row));
            SetRowLine(ref g, row, bas, sl);
            // segment_baseline and linear_spline_baseline.
            {
                int[] xs = new int[n + 2];
                Array.Fill(xs, -1);
                bool nc = mr.segment_baseline(row, block, out int segments, xs);
                string s = tag + "seg " + B(nc) + " " + N(segments);
                for (int i = 0; i <= segments && i < n + 2; ++i)
                {
                    s += " " + N(xs[i]);
                }
                l.Add(s);
            }
            if (medianwin_ok)
            {
                int[] xs = new int[n + 2];
                Array.Fill(xs, -1);
                int segments = -1;
                double[] coeffs = mr.linear_spline_baseline(row, ref segments, xs);
                string s = tag + "lin " + N(segments);
                for (int i = 0; i <= segments && i < n + 2; ++i)
                {
                    s += " " + N(xs[i]);
                }
                for (int i = 0; i < segments * 3; ++i)
                {
                    s += " " + D(coeffs[i]);
                }
                l.Add(s);
            }
            mr.make_baseline_spline(row, block);
            l.Add(tag + "spl " + SplineText(row.baseline));
            // The x-height stages.
            mr.get_min_max_xheight((int)block.line_size, out int min_height, out int max_height);
            STATS heights = new STATS(min_height, max_height);
            STATS floating = new STATS(min_height, max_height);
            mr.fill_heights(row, gradient, min_height, max_height, heights, floating);
            l.Add(tag + "fill " + N(min_height) + " " + N(max_height) + " " +
                  StatsText(heights, min_height, max_height) + " " + StatsText(floating, min_height, max_height));
            float xheight = 0.0f;
            float ascrise = 0.0f;
            int ev = mr.compute_xheight_from_modes(heights, floating, c % 5 == 0, min_height, max_height,
                                                   ref xheight, ref ascrise);
            l.Add(tag + "xm " + N(ev) + " " + F(xheight) + " " + F(ascrise));
            row.xheight = xheight > 0 ? xheight : (float)xh;
            int dd = mr.compute_row_descdrop(row, gradient, ev, heights);
            l.Add(tag + "dd " + N(dd) + " " + StatsText(heights, min_height, max_height));
            e.Tx.compute_row_xheight(row, new FCOORD(1.0f, 0.0f), gradient, (int)block.line_size);
            l.Add(tag + "rx " + RowLine(row));
            float bxh = (float)g.Range(8, 28) + 0.5f;
            float basc = (float)g.Range(4, 14) + 0.25f;
            float bdesc = -(float)g.Range(2, 9) - 0.75f;
            mr.correct_row_xheight(row, bxh, basc, bdesc);
            l.Add(tag + "crx " + RowLine(row));
        }
        Emit(output, name, l);
    }

    // correct_row_xheight and get_row_category on rows with chosen values.
    private static void SuiteCorrect(List<string> output)
    {
        Engine e = new Engine();
        Makerow mr = e.Tx.makerow;
        Rng g = new Rng { state = 0x2002UL };
        float[] kXh = { 0.0f, -1.0f, 12.0f, 14.5f, 20.0f, 27.3f, 17.0f };
        float[] kAsc = { 0.0f, 8.0f, 5.0f, 6.5f };
        float[] kDesc = { 0.0f, -4.0f, 3.0f, -2.5f };
        List<string> l = new List<string>();
        for (int c = 0; c < 600; ++c)
        {
            TO_ROW row = new TO_ROW();
            row.xheight = kXh[g.Ri(7)];
            row.ascrise = kAsc[g.Ri(4)];
            row.descdrop = kDesc[g.Ri(4)];
            float bxh = (float)g.Range(8, 28) + 0.5f;
            float basc = (float)g.Range(4, 14) + 0.25f;
            float bdesc = -(float)g.Range(2, 9) - 0.75f;
            ROW_CATEGORY cat = Makerow.get_row_category(row);
            bool w1 = Makerow.within_error_margin(row.xheight, bxh, 0.1f);
            bool w2 = Makerow.within_error_margin(row.xheight, bxh + basc, 0.2f);
            mr.correct_row_xheight(row, bxh, basc, bdesc);
            l.Add(N(c) + " " + N((int)cat) + B(w1) + B(w2) + " " + F(row.xheight) + " " + F(row.ascrise) + " " +
                  F(row.descdrop) + " " + B(row.all_caps));
        }
        Emit(output, "correct", l);
    }

    // compute_occupation_threshold and compute_dropout_distances on random projections.
    private static void SuiteArrays(List<string> output)
    {
        Engine e = new Engine();
        Makerow mr = e.Tx.makerow;
        Rng g = new Rng { state = 0x3003UL };
        List<string> l = new List<string>();
        for (int c = 0; c < 400; ++c)
        {
            int count = g.Range(1, 120);
            int low = g.Range(1, 30);
            int high = g.Range(1, 30);
            int[] occ = new int[count];
            int cur = g.Range(0, 20);
            for (int i = 0; i < count; ++i)
            {
                cur += g.Range(-8, 8);
                if (cur < 0)
                {
                    cur = 0;
                }
                occ[i] = cur;
            }
            int[] thr = new int[count];
            mr.compute_occupation_threshold(low, high, count, occ, thr);
            ulong h = kBasis;
            for (int i = 0; i < count; ++i)
            {
                Mix(ref h, thr[i]);
            }
            string s = N(c) + " thr " + N(count) + " " + Hex64(h);
            Makerow.compute_dropout_distances(occ, thr, count);
            h = kBasis;
            for (int i = 0; i < count; ++i)
            {
                Mix(ref h, thr[i]);
            }
            s += " drop " + Hex64(h);
            for (int i = 0; i < Math.Min(count, 6); ++i)
            {
                s += " " + N(thr[i]);
            }
            l.Add(s);
        }
        Emit(output, "arrays", l);
    }

    // find_best_dropout_row: rows with chosen intercepts and believability.
    private static void SuiteDropout(List<string> output)
    {
        Rng g = new Rng { state = 0x4004UL };
        List<string> l = new List<string>();
        for (int c = 0; c < 200; ++c)
        {
            int nrows = g.Range(1, 8);
            TO_ROW_LIST rows = new TO_ROW_LIST();
            TO_ROW_IT it = new TO_ROW_IT(rows);
            int y = g.Range(200, 400);
            for (int i = 0; i < nrows; ++i)
            {
                TO_ROW r = new TO_ROW();
                int nb = g.Range(0, 5);
                for (int b = 0; b < nb; ++b)
                {
                    BLOBNBOX bb = MkBlob(b * 10, y, b * 10 + 8, y + 10);
                    BLOBNBOX_IT bit = new BLOBNBOX_IT(r.blob_list());
                    bit.AddToEnd(bb);
                }
                float err = (float)g.Range(0, 20) / 10.0f;
                r.set_parallel_line(0.0f, (float)y, err);
                it.AddToEnd(r);
                y -= g.Range(0, 30);
            }
            it.MoveToFirst();
            for (int i = 0; i < nrows; ++i, it.Forward())
            {
                int distance = g.Range(-14, 14);
                float limit = (float)g.Range(2, 20);
                int line_index = (int)MathF.Floor(it.Data().intercept());
                bool r = Makerow.find_best_dropout_row(it.Data(), distance, limit, line_index, it, false);
                l.Add(N(c) + " " + N(i) + " " + N(distance) + " " + F(limit) + " " + B(r));
            }
        }
        Emit(output, "dropout", l);
    }

    // most_overlapping_row on lists of rows.
    private static void SuiteOverlap(List<string> output)
    {
        Engine e = new Engine();
        Makerow mr = e.Tx.makerow;
        Rng g = new Rng { state = 0x5005UL };
        List<string> l = new List<string>();
        for (int c = 0; c < 300; ++c)
        {
            int nrows = g.Range(1, 6);
            TO_ROW_LIST rows = new TO_ROW_LIST();
            TO_ROW_IT it = new TO_ROW_IT(rows);
            int top = g.Range(150, 250);
            for (int i = 0; i < nrows; ++i)
            {
                TO_ROW r = new TO_ROW();
                int nb = g.Range(1, 3);
                int left = g.Range(0, 100);
                for (int b = 0; b < nb; ++b)
                {
                    BLOBNBOX bb = MkBlob(left, 10, left + 5, 20);
                    left += g.Range(-20, 40);
                    if (left < 0)
                    {
                        left = 0;
                    }
                    BLOBNBOX_IT bit = new BLOBNBOX_IT(r.blob_list());
                    bit.AddToEnd(bb);
                }
                int height = g.Range(8, 40);
                r.set_limits((float)(top - height), (float)top);
                it.AddToEnd(r);
                top -= g.Range(5, 45);
            }
            int pos = g.Ri(nrows);
            it.MoveToFirst();
            for (int i = 0; i < pos; ++i)
            {
                it.Forward();
            }
            float btop = (float)g.Range(100, 260);
            float bbottom = btop - (float)g.Range(3, 40);
            float rowsize = (float)g.Range(15, 60);
            TO_ROW best = it.Data();
            OVERLAP_STATE res = mr.most_overlapping_row(it, ref best, btop, bbottom, rowsize, false);
            int best_idx = -1;
            int cur_idx = -1;
            int idx = 0;
            TO_ROW_IT scan = new TO_ROW_IT(rows);
            string s = N(c) + " " + N((int)res);
            for (scan.MarkCyclePt(); !scan.CycledList(); scan.Forward(), ++idx)
            {
                if (ReferenceEquals(scan.Data(), best))
                {
                    best_idx = idx;
                }
                if (ReferenceEquals(scan.Data(), it.Data()))
                {
                    cur_idx = idx;
                }
                List<BLOBNBOX> v = ListToVector(scan.Data().blob_list());
                string lefts = "";
                foreach (BLOBNBOX b in v)
                {
                    lefts += "," + N(b.bounding_box().left());
                }
                s += " [" + F(scan.Data().min_y()) + " " + F(scan.Data().max_y()) + lefts + "]";
            }
            s += " best " + N(best_idx) + " cur " + N(cur_idx);
            l.Add(s);
        }
        Emit(output, "overlap", l);
    }

    // mark_repeated_chars, then compute_row_xheight (which skips the repeated sets) on rows of blobs of
    // a page with leader flags.
    private static void SuiteRepeated(List<string> output, List<C_BLOB> pool)
    {
        Engine e = new Engine();
        Rng g = new Rng { state = 0x6006UL };
        List<string> l = new List<string>();
        for (int c = 0; c < 200; ++c)
        {
            int n = g.Range(2, 30);
            TO_ROW? row = null;
            int x = 0;
            int run = 0;
            for (int i = 0; i < n; ++i)
            {
                BLOBNBOX b;
                int pick = g.Ri(pool.Count);
                bool nocblob = g.Ri(12) == 0;
                if (nocblob)
                {
                    b = MkBlob(x, 100, x + 6, 112);
                }
                else
                {
                    b = new BLOBNBOX(C_BLOB.deep_copy(pool[pick]));
                }
                TBOX bx = b.bounding_box();
                int w = bx.width();
                int hh = bx.height();
                b.set_bounding_box(MkBox(x, 100, x + w, 100 + hh));
                if (run == 0 && g.Ri(3) == 0)
                {
                    run = g.Range(1, 9);
                }
                if (run > 0)
                {
                    b.set_flow(BlobTextFlowType.BTFT_LEADER);
                    --run;
                }
                if (i > 0 && g.Ri(10) == 0)
                {
                    b.joined = true;
                }
                if (row == null)
                {
                    row = new TO_ROW(b, (float)(100 + hh), 100.0f, 20.0f);
                }
                else
                {
                    row.add_blob(b, (float)(100 + hh), 100.0f, 20.0f);
                }
                x += w + g.Range(1, 5);
            }
            row!.set_line(0.0f, 100.0f, 0.5f);
            row.set_parallel_line(0.0f, 100.0f, 0.5f);
            TO_BLOCK block = new TO_BLOCK();
            block.line_size = 24.0f;
            e.Tx.makerow.make_baseline_spline(row, block);
            string tag = N(c) + " ";
            Makerow.mark_repeated_chars(row);
            l.Add(tag + "mark " + RowLine(row));
            row.clear_rep_chars_marked();
            e.Tx.compute_row_xheight(row, new FCOORD(1.0f, 0.0f), 0.0f, 24);
            l.Add(tag + "rx " + RowLine(row));
        }
        Emit(output, "repeated", l);
    }

    // A block of generated rows (with the leftovers of the other lists).
    private static TO_BLOCK GenBlock(ref Rng g, int nrows, int left, bool with_spacing)
    {
        int right = left + 700;
        TO_BLOCK tb = new TO_BLOCK(new BLOCK("", true, 0, 0, (short)left, 0, (short)right, 500));
        int xh = g.Range(10, 24);
        int spacing = xh * 2 + g.Range(6, 24);
        int sl = g.Range(-25, 25);
        tb.line_size = (float)(xh * 2);
        tb.line_spacing = (float)spacing;
        tb.max_blob_size = tb.line_spacing * 1.3f;
        TO_ROW_IT row_it = new TO_ROW_IT(tb.get_rows());
        int bas = 420;
        for (int r = 0; r < nrows; ++r)
        {
            int n = g.Range(3, 40);
            TO_ROW row = GenRow(ref g, n, bas, sl, xh, xh * 2, true, left + g.Range(0, 30));
            float m = (float)sl / 1000.0f;
            float err = (float)g.Range(0, 30) / 10.0f;
            row.set_line(m, (float)bas, err);
            row.set_parallel_line(m, (float)bas, err);
            row_it.AddToEnd(row);
            bas -= spacing + (with_spacing ? g.Range(-3, 3) : 0);
            if (g.Ri(6) == 0)
            {
                bas -= g.Range(0, 2 * spacing);
            }
        }
        // Leftover blobs in the lists of the block.
        BLOBNBOX_IT bit = new BLOBNBOX_IT(tb.blobs);
        int nb = g.Range(0, 12);
        for (int i = 0; i < nb; ++i)
        {
            int x = left + g.Range(0, 600);
            int y = g.Range(60, 440);
            int w = g.Range(3, 30);
            int h = g.Range(3, 3 * xh);
            bit.AddToEnd(MkBlob(x, y, x + w, y + h));
        }
        BLOBNBOX_IT nit = new BLOBNBOX_IT(tb.noise_blobs);
        nb = g.Range(0, 6);
        for (int i = 0; i < nb; ++i)
        {
            int x = left + g.Range(0, 600);
            int y = g.Range(60, 440);
            nit.AddToEnd(MkBlob(x, y, x + 2, y + 2));
        }
        BLOBNBOX_IT sit = new BLOBNBOX_IT(tb.small_blobs);
        nb = g.Range(0, 6);
        for (int i = 0; i < nb; ++i)
        {
            int x = left + g.Range(0, 600);
            int y = g.Range(60, 440);
            sit.AddToEnd(MkBlob(x, y, x + 4, y + 5));
        }
        BLOBNBOX_IT lit = new BLOBNBOX_IT(tb.large_blobs);
        nb = g.Range(0, 4);
        for (int i = 0; i < nb; ++i)
        {
            int x = left + g.Range(0, 500);
            int y = g.Range(60, 440);
            int lw = g.Range(60, 150);
            int lh = g.Range(20, 90);
            lit.AddToEnd(MkBlob(x, y, x + lw, y + lh));
        }
        return tb;
    }

    private static void SuiteBlocks(List<string> output)
    {
        Engine e = new Engine();
        e.Set(kNoOldBaselines);
        Makerow mr = e.Tx.makerow;
        Rng g = new Rng { state = 0x7007UL };
        for (int c = 0; c < 80; ++c)
        {
            int nrows = g.Range(1, 7);
            TO_BLOCK tb = GenBlock(ref g, nrows, g.Range(0, 40), true);
            string name = "blk" + N(c);
            List<string> l = new List<string>();
            float gradient = (float)g.Range(-25, 25) / 1000.0f;
            // deskew_block_coords, compute_line_occupation, compute_occupation_threshold,
            // compute_dropout_distances.
            TBOX bb = Makerow.deskew_block_coords(tb, gradient);
            l.Add("deskew " + BoxText(bb));
            int min_y = bb.bottom() - 1;
            int max_y = bb.top() + 1;
            int count = max_y - min_y + 1;
            int[] occ = new int[count];
            int[] deltas = new int[count];
            Makerow.compute_line_occupation(tb, gradient, min_y, max_y, occ, deltas);
            ulong h1 = kBasis;
            ulong h2 = kBasis;
            for (int i = 0; i < count; ++i)
            {
                Mix(ref h1, occ[i]);
                Mix(ref h2, deltas[i]);
            }
            l.Add("occ " + N(count) + " " + Hex64(h1) + " " + Hex64(h2));
            mr.compute_occupation_threshold(
                (int)Math.Ceiling(tb.line_spacing * (CCStructBase.kDescenderFraction + CCStructBase.kAscenderFraction)),
                (int)Math.Ceiling(tb.line_spacing * (CCStructBase.kXHeightFraction + CCStructBase.kAscenderFraction)),
                count, occ, deltas);
            Makerow.compute_dropout_distances(occ, deltas, count);
            h2 = kBasis;
            for (int i = 0; i < count; ++i)
            {
                Mix(ref h2, deltas[i]);
            }
            l.Add("dist " + Hex64(h2));
            Emit(output, name + ":pre", l);
            // compute_row_stats on a copy of the stages: adjust_row_limits first.
            Makerow.adjust_row_limits(tb);
            EmitBlock(output, name + ":adj", tb);
            mr.compute_row_stats(tb, true);
            EmitBlock(output, name + ":crs", tb);
            // The rest of cleanup_rows_making on this block.
            FCOORD rotation = new FCOORD(1.0f, 0.0f);
            ICOORD page_tr = new ICOORD(800, 520);
            mr.cleanup_rows_making(page_tr, tb, gradient, rotation, tb.block!.pdblk.bounding_box().left(), true);
            EmitBlock(output, name + ":clean", tb);
            // The x-heights.
            e.Tx.make_spline_rows(tb, gradient, true);
            EmitBlock(output, name + ":spl", tb);
            e.Tx.compute_block_xheight(tb, gradient);
            EmitBlock(output, name + ":xh", tb);
        }
    }

    // compute_page_skew on several blocks, some of them not text.
    private static void SuiteSkew(List<string> output)
    {
        Rng g = new Rng { state = 0x8008UL };
        List<string> l = new List<string>();
        for (int variant = 0; variant < 3; ++variant)
        {
            (string, string)[] s = kNoSettings;
            if (variant == 1)
            {
                s = new[] { ("textord_biased_skewcalc", "0") };
            }
            else if (variant == 2)
            {
                s = new[] { ("textord_biased_skewcalc", "0"), ("textord_min_blobs_in_row", "30"),
                            ("textord_skew_ile", "0.8") };
            }
            Engine e = new Engine();
            e.Set(s);
            for (int c = 0; c < 80; ++c)
            {
                int nblocks = g.Range(1, 4);
                TO_BLOCK_LIST tbs = new TO_BLOCK_LIST();
                TO_BLOCK_IT it = new TO_BLOCK_IT(tbs);
                for (int b = 0; b < nblocks; ++b)
                {
                    int nrows = g.Range(0, 5);
                    TO_BLOCK tb = GenBlock(ref g, nrows, 0, true);
                    int kind = g.Ri(4);
                    if (kind == 1)
                    {
                        tb.block!.pdblk.set_poly_block(new POLY_BLOCK(MkBox(0, 0, 700, 500), PolyBlockType.PT_FLOWING_IMAGE));
                    }
                    else if (kind == 2)
                    {
                        tb.block!.pdblk.set_poly_block(new POLY_BLOCK(MkBox(0, 0, 700, 500), PolyBlockType.PT_FLOWING_TEXT));
                    }
                    it.AddToEnd(tb);
                }
                e.Tx.makerow.compute_page_skew(tbs, out float m, out float err);
                l.Add(N(variant) + " " + N(c) + " " + F(m) + " " + F(err));
            }
        }
        Emit(output, "skew", l);
    }


    // find_best_dropout_row with rows of equal intercept and equal believability: the "other is more
    // believable" test is on the edge.
    private static void SuiteDropoutEq(List<string> output)
    {
        Rng g = new Rng { state = 0x9009UL };
        List<string> l = new List<string>();
        int[] kDist = { 0, 0, 1, -1, 2, -2 };
        for (int c = 0; c < 80; ++c)
        {
            int nrows = g.Range(2, 4);
            TO_ROW_LIST rows = new TO_ROW_LIST();
            TO_ROW_IT it = new TO_ROW_IT(rows);
            int y = g.Range(100, 300);
            int nb0 = g.Range(1, 3);
            float err0 = (float)g.Range(0, 4) / 2.0f;
            for (int i = 0; i < nrows; ++i)
            {
                TO_ROW r = new TO_ROW();
                int nb = nb0;
                if (g.Ri(3) == 0)
                {
                    nb = g.Range(1, 3);
                }
                float err = err0;
                if (g.Ri(3) == 0)
                {
                    err = (float)g.Range(0, 4) / 2.0f;
                }
                for (int b = 0; b < nb; ++b)
                {
                    BLOBNBOX_IT bit = new BLOBNBOX_IT(r.blob_list());
                    bit.AddToEnd(MkBlob(b * 10, y, b * 10 + 8, y + 10));
                }
                int yy = y;
                if (g.Ri(4) == 0)
                {
                    yy = y - 1;
                }
                r.set_parallel_line(0.0f, (float)yy, err);
                it.AddToEnd(r);
            }
            it.MoveToFirst();
            for (int i = 0; i < nrows; ++i, it.Forward())
            {
                int distance = kDist[g.Ri(6)];
                int line_index = (int)MathF.Floor(it.Data().intercept());
                bool r = Makerow.find_best_dropout_row(it.Data(), distance, 5.0f, line_index, it, false);
                l.Add(N(c) + " " + N(i) + " " + N(distance) + " " + B(r));
            }
        }
        Emit(output, "dropout_eq", l);
    }

    // expand_rows on two or three rows with integer limits and intercepts, so that the limits of a
    // neighbour are often exactly the limit of the row that is expanded.
    private static void SuiteExpandEq(List<string> output)
    {
        Engine e = new Engine();
        Rng g = new Rng { state = 0xA00AUL };
        for (int part = 0; part < 6; ++part)
        {
            List<string> l = new List<string>();
            for (int c = 0; c < 400; ++c)
            {
                int lq = g.Range(3, 5);
                int L = 4 * lq;
                int nrows = g.Range(2, 3);
                TO_BLOCK tb = new TO_BLOCK(new BLOCK("", true, 0, 0, 0, 0, 300, 200));
                tb.line_size = (float)L;
                tb.line_spacing = (float)(2 * L);
                tb.max_blob_size = (float)(3 * L);
                TO_ROW_IT row_it = new TO_ROW_IT(tb.get_rows());
                int cy = g.Range(60, 100);
                int[] sv = { 0, 0, 0 };
                for (int k = 0; k < nrows; ++k)
                {
                    if (part < 4)
                    {
                        sv[k] = 4 * g.Range(lq, lq + 3 + part);
                    }
                    else
                    {
                        sv[k] = 4 * g.Range(lq, lq + (part == 4 ? 1 : 0));
                    }
                }
                for (int k = 0; k < nrows; ++k)
                {
                    int s = sv[k];
                    int bot;
                    if (part < 4)
                    {
                        bot = cy + g.Range(-4, 4);
                    }
                    else if (part == 4)
                    {
                        bot = cy - g.Range(0, 2);
                    }
                    else
                    {
                        bot = cy + g.Range(1, 3);
                    }
                    TO_ROW? row = null;
                    for (int j = 0; j < 2; ++j)
                    {
                        int h = g.Range(5, 12);
                        BLOBNBOX b = MkBlob(10 + 30 * j, bot, 20 + 30 * j, bot + h);
                        if (row == null)
                        {
                            row = new TO_ROW(b, (float)(bot + h), (float)bot, (float)L);
                        }
                        else
                        {
                            row.add_blob(b, (float)(bot + h), (float)bot, (float)L);
                        }
                    }
                    row!.set_limits((float)(cy - s / 2), (float)(cy + s / 2));
                    row.set_parallel_line(0.0f, (float)cy, 0.0f);
                    row_it.AddToEnd(row);
                    if (part < 4)
                    {
                        cy -= g.Range(4, 16 + 4 * part);
                    }
                    else if (part == 4)
                    {
                        cy -= g.Range(0, 2);
                    }
                    else if (k + 1 < nrows)
                    {
                        if (g.Ri(2) == 0)
                        {
                            cy -= (s + 3 * sv[k + 1]) / 4;
                        }
                        else
                        {
                            cy -= g.Range(4, 16);
                        }
                    }
                }
                e.Tx.makerow.expand_rows(new ICOORD(300, 200), tb, 0.0f, new FCOORD(1.0f, 0.0f), 0, false);
                foreach (string t in BlockLines(tb))
                {
                    l.Add(N(c) + " " + t);
                }
            }
            Emit(output, "expand_eq" + N(part), l);
        }
    }

    // dot_of_i with a threshold height that is an integer: the heights of the outline pieces next to the
    // dot are compared with it, equal or not. Rows of a few boxes, an "i" made of a blob of the page and
    // a dot over it.
    private static void SuiteDotOfI(List<string> output, List<C_BLOB> pool)
    {
        Rng g = new Rng { state = 0xB00BUL };
        List<string> l = new List<string>();
        for (int c = 0; c < 400; ++c)
        {
            int pick = g.Ri(pool.Count);
            int dx = g.Range(-2, 6);
            int w = g.Range(2, 6);
            int above = g.Range(2, 4);
            string s = N(c);
            for (int k = 1; k <= 10; ++k)
            {
                BLOBNBOX ib = new BLOBNBOX(C_BLOB.deep_copy(pool[pick]));
                TBOX ibox = ib.bounding_box();
                int dl = ibox.left() + dx;
                int db = ibox.top() + above;
                TO_BLOCK tb = new TO_BLOCK(new BLOCK("", true, 0, 0, 0, 0, 400, 400));
                TO_ROW? row = null;
                for (int f = 0; f < 3; ++f)
                {
                    BLOBNBOX fb = MkBlob(f, 100, f + 8, 112);
                    if (row == null)
                    {
                        row = new TO_ROW(fb, 112.0f, 100.0f, 24.0f);
                    }
                    else
                    {
                        row.add_blob(fb, 112.0f, 100.0f, 24.0f);
                    }
                }
                row!.add_blob(ib, (float)ibox.top(), (float)ibox.bottom(), 24.0f);
                BLOBNBOX dot = MkBlob(dl, db, dl + w, db + 2);
                row.add_blob(dot, (float)(db + 2), (float)db, 24.0f);
                int t5 = Math.Min(db, (int)ibox.top()) - 5 * k;
                row.set_line(0.0f, (float)t5, 0.0f);
                TO_ROW_IT rit = new TO_ROW_IT(tb.get_rows());
                rit.AddToEnd(row);
                Makerow.vigorous_noise_removal(tb);
                s += " " + N(row.blob_list().Length());
            }
            l.Add(s);
        }
        Emit(output, "doti", l);
    }

    private static List<string> RunStandalone(List<C_BLOB> pool)
    {
        List<string> output = new List<string>();
        SuiteHeightModes(output);
        SuiteXheightModes(output, "xmodes", kNoSettings, 0x1101UL);
        SuiteXheightModes(output, "xmodes2",
                          new[]
                          {
                              ("textord_xheight_mode_fraction", "0.15"), ("textord_ascheight_mode_fraction", "0.03"),
                              ("textord_ascx_ratio_min", "1.1"), ("textord_ascx_ratio_max", "2.2"),
                          },
                          0x1102UL);
        SuiteRows(output, "rows", kNoOldBaselines, 0x1201UL, true);
        SuiteRows(output, "rows_w3",
                  new[] { ("textord_old_baselines", "0"), ("textord_spline_medianwin", "3"), ("textord_spline_minblobs", "3") },
                  0x1202UL, true);
        SuiteRows(output, "rows_w2",
                  new[]
                  {
                      ("textord_old_baselines", "0"), ("textord_spline_medianwin", "2"),
                      ("textord_spline_minblobs", "2"), ("textord_spline_shift_fraction", "0.003"),
                  },
                  0x1203UL, true);
        SuiteRows(output, "rows_curve",
                  new[]
                  {
                      ("textord_old_baselines", "0"), ("textord_parallel_baselines", "0"),
                      ("textord_spline_shift_fraction", "0.005"),
                  },
                  0x1204UL, true);
        SuiteRows(output, "rows_straight",
                  new[] { ("textord_old_baselines", "0"), ("textord_straight_baselines", "1"), ("textord_lms_line_trials", "5") },
                  0x1205UL, true);
        SuiteRows(output, "rows_w0", new[] { ("textord_old_baselines", "0"), ("textord_spline_medianwin", "0") },
                  0x1206UL, false);
        SuiteRows(output, "rows_nofix",
                  new[] { ("textord_old_baselines", "0"), ("textord_fix_xheight_bug", "0"), ("textord_single_height_mode", "1") },
                  0x1207UL, true);
        SuiteCorrect(output);
        SuiteArrays(output);
        SuiteDropout(output);
        SuiteOverlap(output);
        SuiteRepeated(output, pool);
        SuiteBlocks(output);
        SuiteSkew(output);
        SuiteDropoutEq(output);
        SuiteExpandEq(output);
        SuiteDotOfI(output, pool);
        return output;
    }

    // ---- driver -------------------------------------------------------------------------------------------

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
                // For debugging a mismatch: TESS_MAKEROW_ACTUAL names a file for the lines of the port.
                string? dump = Env("TESS_MAKEROW_ACTUAL");
                if (dump != null)
                {
                    File.WriteAllLines(dump, actual);
                }
                Assert.Fail($"{what}: line {i} (file line {pos + 1}) differs.\nexpected: {expected[pos]}\nactual:   {actual[i]}");
            }
            pos++;
        }
    }

    [Fact]
    public void MakerowMatchesNative()
    {
        string? expectedPath = Env("TESS_MAKEROW_EXPECTED");
        string? reference = Env("TESS_MAKEROW_REFERENCE");
        string? binarize = Env("TESS_BINARIZE_REFERENCE");
        if (expectedPath == null || reference == null || binarize == null)
        {
            Assert.False(IsCi(),
                "TESS_MAKEROW_EXPECTED, TESS_MAKEROW_REFERENCE and TESS_BINARIZE_REFERENCE must be set in CI.");
            return;
        }
        Assert.True(File.Exists(expectedPath), $"Missing makerow reference: {expectedPath}");
        full = Env("TESS_MAKEROW_FULL") != null;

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
                List<string> actual = RunImage(key, bin);
                lines += actual.Count;
                Compare(actual, expected, ref pos, key);
                images++;
            }
            else if (line == "STANDALONE")
            {
                pos++;
                // The blobs of the synthetic page "page_mid" are the pool of the random suites.
                Pix poolPage = Pix.Read(Path.Combine(reference, "synthetic", "page_mid.pnm"));
                BLOCK blk = FullBlock(poolPage.Width, poolPage.Height);
                new EdgBlob(new LstmParams().GlobalParams).extract_edges(new Image(poolPage), blk);
                List<C_BLOB> pool = new List<C_BLOB>();
                C_BLOB_IT pit = new C_BLOB_IT(blk.blob_list());
                for (pit.MarkCyclePt(); !pit.CycledList(); pit.Forward())
                {
                    pool.Add(pit.Data());
                }
                Assert.True(pool.Count > 10, "The pool of blobs is too small.");
                Compare(RunStandalone(pool), expected, ref pos, "standalone");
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
