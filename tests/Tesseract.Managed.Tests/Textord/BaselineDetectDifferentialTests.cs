// Differential test for textord/baselinedetect (BaselineRow, BaselineBlock, BaselineDetect) and the
// calls it makes into makerow (separate_underlines, pre_associate_blobs, vigorous_noise_removal,
// make_spline_rows, compute_row_xheight, compute_block_xheight) and underlin
// (restore_underlined_blobs) against the real upstream code
// (tests/native/baselinedetect/harness.cpp).
//
// The native harness runs the real TextordPage (find_components, make_rows or make_single_row) on
// every page, stops it at the constructor of BaselineDetect and writes the state of the TO_BLOCKs at
// that point to states/<name>.txt: every TO_BLOCK, TO_ROW and BLOBNBOX with all their members and the
// outlines of the blobs. This test rebuilds identical TO_BLOCKs from the state (the hash of every
// blob is checked, and the state written again from the rebuilt objects must equal the file), so it
// does not depend on the ports of makerow and the layout stages. Then it repeats every scenario of
// the harness on the port: the constructor, ComputeStraightBaselines (both values of
// use_box_bottoms), ComputeBaselineSplinesAndXheights (enable_splines, remove_noise and
// textord_old_baselines true and false), other parameters, another page skew and direct calls of
// the static and private members. The result of a scenario is the members of every BaselineBlock
// and BaselineRow and the whole state of the TO_BLOCKs again, by bits. Every scenario must write
// the identical lines (sections "S name count hash" with the lines; a long section is shortened to
// its first 12 and last 4 lines, the hash covers all of them). The scenario code is mirrored from
// the harness: keep both files in step.
//
// The scenarios with textord_old_baselines true (names ending in "_o1") need textord/oldbasel, which
// is a separate port: while Makerow has no make_old_baselines the port throws NotImplementedException
// there and the section is skipped (the number of skipped sections is written to the test output).
//
// TESS_BASELINEDETECT_EXPECTED names the harness output, TESS_BASELINEDETECT_REFERENCE the directory
// with the states. In CI a missing reference is a failure; locally the test is skipped.
// TESS_BASELINEDETECT_FULL=1 (together with the harness variable BASELINEDETECT_FULL) writes every
// line of every section, for debugging a mismatch.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using Xunit.Abstractions;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using CCStructBase = Tesseract.CCStruct.CCStruct;
using TextordClass = Tesseract.Textord.Textord;
using TO_BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>.Iterator;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;
using TO_ROW_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>.Iterator;
using WERD_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.WERD>.Iterator;

namespace Tesseract.Tests.Textord;

public sealed class BaselineDetectDifferentialTests
{
    private const ulong kBasis = 14695981039346656037UL;

    private readonly ITestOutputHelper output;

    public BaselineDetectDifferentialTests(ITestOutputHelper output)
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

    private static Rng MakeRng(ulong seed, int config, int scenario)
    {
        unchecked
        {
            ulong sd = seed * 1000 + (ulong)config * 100 + (ulong)scenario;
            Rng g = new Rng { state = sd * 0x9E3779B97F4A7C15UL + 0x1234567UL };
            g.Next();
            g.Next();
            return g;
        }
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

    private static string D(double d) => Hex64(DBits(d));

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

    // ---- reflection on the private members that have no setter ------------------------------------

    private static T GetField<T>(object o, string name)
    {
        FieldInfo? f = o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.True(f != null, "no field " + name + " in " + o.GetType().Name);
        return (T)f!.GetValue(o)!;
    }

    private static void SetField(object o, string name, object value)
    {
        FieldInfo? f = o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.True(f != null, "no field " + name + " in " + o.GetType().Name);
        f!.SetValue(o, value);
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

    private static void WriteOutline(List<string> s, C_OUTLINE o)
    {
        int children = 0;
        C_OUTLINE_IT it = new C_OUTLINE_IT(o.child());
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            ++children;
        }
        StringBuilder t = new StringBuilder();
        t.Append("O ").Append(N(o.start_pos().x())).Append(' ').Append(N(o.start_pos().y())).Append(' ')
            .Append(N(o.pathlength())).Append(' ').Append(N(FlagsToUlong(o))).Append(' ');
        if (o.pathlength() == 0)
        {
            t.Append('-');
        }
        for (int i = 0; i < o.pathlength(); ++i)
        {
            t.Append((char)('0' + o.chain_code(i)));
        }
        t.Append(' ').Append(N(children));
        s.Add(t.ToString());
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            WriteOutline(s, it.Data());
        }
    }

    private static long FlagsToUlong(C_OUTLINE o)
    {
        long v = 0;
        for (int bit = 0; bit < 16; ++bit)
        {
            if (o.flag((C_OUTLINE_FLAGS)bit))
            {
                v |= 1L << bit;
            }
        }
        return v;
    }

    private static void WriteCblob(List<string> s, C_BLOB blob)
    {
        int outlines = 0;
        C_OUTLINE_IT it = new C_OUTLINE_IT(blob.out_list());
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            ++outlines;
        }
        s.Add("CB " + N(outlines) + " " + Hex64(BlobHash(blob)));
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            WriteOutline(s, it.Data());
        }
    }

    private static void WriteWerd(List<string> s, WERD w)
    {
        StringBuilder t = new StringBuilder("WD ");
        for (int f = 0; f <= (int)WERD_FLAGS.W_INVERSE; ++f)
        {
            t.Append(B(w.flag((WERD_FLAGS)f)));
        }
        t.Append(' ').Append(N((int)w.space())).Append(' ').Append(N(w.cblob_list().Length())).Append(' ')
            .Append(N(w.rej_cblob_list().Length()));
        s.Add(t.ToString());
        C_BLOB_IT it = new C_BLOB_IT(w.cblob_list());
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            WriteCblob(s, it.Data());
        }
        C_BLOB_IT rit = new C_BLOB_IT(w.rej_cblob_list());
        for (rit.MarkCyclePt(); !rit.CycledList(); rit.Forward())
        {
            WriteCblob(s, rit.Data());
        }
    }

    // ---- the state of the TO_BLOCKs (written as in the harness) -------------------------------------------

    private static List<TO_ROW> RowsOf(TO_BLOCK tb)
    {
        List<TO_ROW> v = new List<TO_ROW>();
        TO_ROW_IT it = new TO_ROW_IT(tb.get_rows());
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            v.Add(it.Data());
        }
        return v;
    }

    private static List<BLOBNBOX> BoxesOf(TO_ROW row)
    {
        List<BLOBNBOX> v = new List<BLOBNBOX>();
        BLOBNBOX_IT it = new BLOBNBOX_IT(row.blob_list());
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            v.Add(it.Data());
        }
        return v;
    }

    private static List<TO_BLOCK> BlocksOf(TO_BLOCK_LIST blocks)
    {
        List<TO_BLOCK> v = new List<TO_BLOCK>();
        TO_BLOCK_IT it = new TO_BLOCK_IT(blocks);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            v.Add(it.Data());
        }
        return v;
    }

    private static void WriteBlobnboxLine(List<string> s, BLOBNBOX b, bool fullOutlines)
    {
        C_BLOB? cb = b.cblob();
        StringBuilder t = new StringBuilder();
        t.Append("BN ").Append(BoxText(b.bounding_box())).Append(' ').Append(BoxText(b.reduced_box())).Append(' ')
            .Append(B(b.joined_to_prev())).Append(' ').Append(B(b.red_box_set())).Append(' ').Append(B(b.owns_cblob_))
            .Append(' ').Append(cb != null ? "1" : "0").Append(' ')
            .Append(cb != null ? Hex64(BlobHash(cb)) : "-").Append(' ').Append(N(b.enclosed_area())).Append(' ')
            .Append(N(b.repeated_set())).Append(' ').Append(N((int)b.left_tab_type())).Append(' ')
            .Append(N((int)b.right_tab_type())).Append(' ').Append(N((int)b.region_type())).Append(' ')
            .Append(N((int)b.flow())).Append(' ').Append(N((int)b.special_text_type())).Append(' ')
            .Append(N(b.left_rule())).Append(' ').Append(N(b.right_rule())).Append(' ')
            .Append(N(b.left_crossing_rule())).Append(' ').Append(N(b.right_crossing_rule())).Append(' ')
            .Append(N(b.base_char_top())).Append(' ').Append(N(b.base_char_bottom())).Append(' ')
            .Append(N(b.baseline_position())).Append(' ').Append(N(b.line_crossings())).Append(' ')
            .Append(F(b.horz_stroke_width())).Append(' ').Append(F(b.vert_stroke_width())).Append(' ')
            .Append(F(b.area_stroke_width())).Append(' ').Append(B(b.horz_possible())).Append(B(b.vert_possible()))
            .Append(B(b.leader_on_left())).Append(B(b.leader_on_right())).Append(' ')
            .Append(b.owner() != null ? "1" : "0").Append(' ').Append(b.base_char_blob() != null ? "1" : "0");
        s.Add(t.ToString());
        if (fullOutlines && cb != null)
        {
            WriteCblob(s, cb);
        }
    }

    private static void WriteBlobList(List<string> s, string name, BLOBNBOX_LIST list, bool fullOutlines)
    {
        s.Add("LS " + name + " " + N(list.Length()));
        BLOBNBOX_IT it = new BLOBNBOX_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            WriteBlobnboxLine(s, it.Data(), fullOutlines);
        }
    }

    private static void WriteToRow(List<string> s, TO_ROW r, bool fullOutlines)
    {
        StringBuilder t = new StringBuilder();
        t.Append("TR ").Append(B(r.merged)).Append(B(r.all_caps)).Append(B(r.used_dm_model)).Append(' ')
            .Append(N(r.projection_left)).Append(' ').Append(N(r.projection_right)).Append(' ')
            .Append(N((int)r.pitch_decision)).Append(' ').Append(F(r.fixed_pitch)).Append(' ')
            .Append(F(r.fp_space)).Append(' ').Append(F(r.fp_nonsp)).Append(' ').Append(F(r.pr_space)).Append(' ')
            .Append(F(r.pr_nonsp)).Append(' ').Append(F(r.spacing)).Append(' ').Append(F(r.xheight)).Append(' ')
            .Append(N(r.xheight_evidence)).Append(' ').Append(F(r.ascrise)).Append(' ').Append(F(r.descdrop))
            .Append(' ').Append(F(r.body_size)).Append(' ').Append(N(r.min_space)).Append(' ')
            .Append(N(r.max_nonspace)).Append(' ').Append(N(r.space_threshold)).Append(' ').Append(F(r.kern_size))
            .Append(' ').Append(F(r.space_size)).Append(' ').Append(N(r.rep_words.Length())).Append(' ')
            .Append(N(r.blob_list().Length())).Append(' ').Append(F(r.min_y())).Append(' ').Append(F(r.max_y()))
            .Append(' ').Append(F(r.initial_min_y())).Append(' ').Append(F(r.line_m())).Append(' ')
            .Append(F(r.line_c())).Append(' ').Append(F(r.line_error())).Append(' ').Append(F(r.parallel_c()))
            .Append(' ').Append(F(r.parallel_error())).Append(' ').Append(F(r.intercept())).Append(' ')
            .Append(F(r.believability())).Append(' ').Append(N(r.num_repeated_sets()));
        s.Add(t.ToString());
        QSPLINE q = r.baseline;
        StringBuilder sp = new StringBuilder("SP " + N(q.segments));
        for (int i = 0; q.segments > 0 && i <= q.segments; ++i)
        {
            sp.Append(' ').Append(N(q.xcoords![i]));
        }
        for (int i = 0; i < q.segments; ++i)
        {
            sp.Append(' ').Append(Hex64(DBits(q.quadratics![i].a))).Append(' ')
                .Append(Hex32(FBits(q.quadratics[i].b))).Append(' ').Append(Hex32(FBits(q.quadratics[i].c)));
        }
        s.Add(sp.ToString());
        WERD_IT wit = new WERD_IT(r.rep_words);
        for (wit.MarkCyclePt(); !wit.CycledList(); wit.Forward())
        {
            WriteWerd(s, wit.Data());
        }
        foreach (BLOBNBOX b in BoxesOf(r))
        {
            WriteBlobnboxLine(s, b, fullOutlines);
        }
    }

    private static List<string> WriteState(TO_BLOCK_LIST blocks, bool fullOutlines)
    {
        List<string> s = new List<string>();
        List<TO_BLOCK> tbs = BlocksOf(blocks);
        s.Add("TBS " + N(tbs.Count));
        foreach (TO_BLOCK t in tbs)
        {
            List<TO_ROW> rows = RowsOf(t);
            int key = -1;
            for (int i = 0; i < rows.Count; ++i)
            {
                if (ReferenceEquals(rows[i], t.key_row))
                {
                    key = i;
                }
            }
            BLOCK blk = t.block!;
            POLY_BLOCK? pb = blk.pdblk.poly_block();
            StringBuilder h = new StringBuilder();
            h.Append("TB ").Append(N((int)t.pitch_decision)).Append(' ').Append(F(t.line_spacing)).Append(' ')
                .Append(F(t.line_size)).Append(' ').Append(F(t.max_blob_size)).Append(' ')
                .Append(F(t.baseline_offset)).Append(' ').Append(F(t.xheight)).Append(' ').Append(F(t.fixed_pitch))
                .Append(' ').Append(F(t.kern_size)).Append(' ').Append(F(t.space_size)).Append(' ')
                .Append(N(t.min_space)).Append(' ').Append(N(t.max_nonspace)).Append(' ').Append(F(t.fp_space))
                .Append(' ').Append(F(t.fp_nonsp)).Append(' ').Append(F(t.pr_space)).Append(' ')
                .Append(F(t.pr_nonsp)).Append(' ').Append(N(key)).Append(' ')
                .Append(BoxText(blk.pdblk.bounding_box())).Append(' ')
                .Append(pb != null ? N((int)pb.isA()) : "-1").Append(' ')
                .Append(pb != null ? BoxText(pb.bounding_box()) : "-").Append(' ').Append(N(rows.Count)).Append(' ')
                .Append(F(blk.classify_rotation().x())).Append(' ').Append(F(blk.classify_rotation().y())).Append(' ')
                .Append(F(blk.re_rotation().x())).Append(' ').Append(F(blk.re_rotation().y())).Append(' ')
                .Append(F(blk.skew().x())).Append(' ').Append(F(blk.skew().y())).Append(' ')
                .Append(B(blk.right_to_left())).Append(' ').Append(N(blk.x_height())).Append(' ')
                .Append(N(blk.row_list().Length()));
            s.Add(h.ToString());
            WriteBlobList(s, "blobs", t.blobs, fullOutlines);
            WriteBlobList(s, "underlines", t.underlines, fullOutlines);
            WriteBlobList(s, "noise", t.noise_blobs, fullOutlines);
            WriteBlobList(s, "small", t.small_blobs, fullOutlines);
            WriteBlobList(s, "large", t.large_blobs, fullOutlines);
            WriteBlobList(s, "smallword", t.small_word_blobs, fullOutlines);
            foreach (TO_ROW r in rows)
            {
                WriteToRow(s, r, fullOutlines);
            }
        }
        return s;
    }

    // ---- the members of the BaselineDetect object -------------------------------------------------------------

    private static string RowMembers(int i, int j, BaselineRow row)
    {
        StringBuilder s = new StringBuilder();
        s.Append("BR ").Append(N(i)).Append(' ').Append(N(j)).Append(' ').Append(BoxText(row.bounding_box())).Append(' ')
            .Append(F(row.baseline_pt1().x())).Append(' ').Append(F(row.baseline_pt1().y())).Append(' ')
            .Append(F(row.baseline_pt2().x())).Append(' ').Append(F(row.baseline_pt2().y())).Append(' ')
            .Append(N(row.displacement_modes().Count));
        foreach (double d in row.displacement_modes())
        {
            s.Append(' ').Append(D(d));
        }
        s.Append(' ').Append(D(row.disp_quant_factor())).Append(' ').Append(D(row.fit_halfrange())).Append(' ')
            .Append(D(row.max_baseline_error())).Append(' ').Append(D(row.baseline_error())).Append(' ')
            .Append(B(row.good_baseline())).Append(' ').Append(D(row.BaselineAngle())).Append(' ')
            .Append(D(row.StraightYAtX(0.0))).Append(' ').Append(D(row.StraightYAtX(1000.5)));
        return s.ToString();
    }

    private static void WriteDetect(List<string> s, BaselineDetect bd, FCOORD pageSkew, int debug)
    {
        s.Add("BD " + N(bd.blocks().Count) + " " + F(pageSkew.x()) + " " + F(pageSkew.y()) + " " + N(debug));
        for (int i = 0; i < bd.blocks().Count; ++i)
        {
            BaselineBlock bb = bd.blocks()[i];
            s.Add("BB " + N(i) + " " + B(bb.non_text_block()) + B(bb.good_skew_angle()) + " " + D(bb.skew_angle()) +
                  " " + D(bb.line_spacing()) + " " + D(bb.line_offset()) + " " + D(bb.model_error()) + " " +
                  N(bb.rows().Count) + " 0");
            for (int j = 0; j < bb.rows().Count; ++j)
            {
                s.Add(RowMembers(i, j, bb.rows()[j]));
            }
        }
    }

    private static bool HasEmptyRow(TO_BLOCK_LIST blocks)
    {
        foreach (TO_BLOCK tb in BlocksOf(blocks))
        {
            foreach (TO_ROW r in RowsOf(tb))
            {
                if (r.blob_list().Empty())
                {
                    return true;
                }
            }
        }
        return false;
    }

    // ---- reading and rebuilding the state ---------------------------------------------------------------------

    private sealed class SOutline
    {
        internal int X;
        internal int Y;
        internal int Len;
        internal ulong Flags;
        internal string Codes = "";
        internal readonly List<SOutline> Children = new List<SOutline>();
    }

    private sealed class SCblob
    {
        internal ulong Hash;
        internal readonly List<SOutline> Outlines = new List<SOutline>();
    }

    private sealed class SBlob
    {
        internal string[] T = Array.Empty<string>();
        internal SCblob? Cblob;
    }

    private sealed class SWerd
    {
        internal string Flags = "";
        internal int Blanks;
        internal readonly List<SCblob> Blobs = new List<SCblob>();
        internal readonly List<SCblob> Rejects = new List<SCblob>();
    }

    private sealed class SRow
    {
        internal string[] T = Array.Empty<string>();
        internal int Segments;
        internal int[] Xcoords = Array.Empty<int>();
        internal QUAD_COEFFS[] Quads = Array.Empty<QUAD_COEFFS>();
        internal readonly List<SWerd> Reps = new List<SWerd>();
        internal readonly List<SBlob> Blobs = new List<SBlob>();
    }

    private sealed class SBlock
    {
        internal string[] T = Array.Empty<string>();
        internal readonly List<List<SBlob>> Lists = new List<List<SBlob>>();
        internal readonly List<SRow> Rows = new List<SRow>();
    }

    private static readonly string[] kListNames = { "blobs", "underlines", "noise", "small", "large", "smallword" };

    private static float PF(string t) => BitConverter.UInt32BitsToSingle(uint.Parse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    private static double PD(string t) => BitConverter.UInt64BitsToDouble(ulong.Parse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    private static int PI(string t) => int.Parse(t, CultureInfo.InvariantCulture);

    private static TBOX PBox(string t)
    {
        string[] p = t.Split(',');
        return MkBox(PI(p[0]), PI(p[1]), PI(p[2]), PI(p[3]));
    }

    private sealed class StateReader
    {
        private readonly string[] lines;
        private int pos;

        internal StateReader(string[] lines)
        {
            this.lines = lines;
        }

        private string[] Next(string tag)
        {
            Assert.True(pos < lines.Length, "The state ends too early.");
            string[] t = lines[pos++].Split(' ');
            Assert.Equal(tag, t[0]);
            return t;
        }

        private SOutline ReadOutline()
        {
            string[] t = Next("O");
            SOutline o = new SOutline
            {
                X = PI(t[1]),
                Y = PI(t[2]),
                Len = PI(t[3]),
                Flags = ulong.Parse(t[4], CultureInfo.InvariantCulture),
                Codes = t[5] == "-" ? "" : t[5],
            };
            int children = PI(t[6]);
            for (int i = 0; i < children; ++i)
            {
                o.Children.Add(ReadOutline());
            }
            return o;
        }

        private SCblob ReadCblob()
        {
            string[] t = Next("CB");
            SCblob c = new SCblob { Hash = ulong.Parse(t[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture) };
            int n = PI(t[1]);
            for (int i = 0; i < n; ++i)
            {
                c.Outlines.Add(ReadOutline());
            }
            return c;
        }

        private SWerd ReadWerd()
        {
            string[] t = Next("WD");
            SWerd w = new SWerd { Flags = t[1], Blanks = PI(t[2]) };
            int n = PI(t[3]);
            int rej = PI(t[4]);
            for (int i = 0; i < n; ++i)
            {
                w.Blobs.Add(ReadCblob());
            }
            for (int i = 0; i < rej; ++i)
            {
                w.Rejects.Add(ReadCblob());
            }
            return w;
        }

        private SBlob ReadBlobnbox()
        {
            string[] t = Next("BN");
            SBlob b = new SBlob { T = t };
            if (t[6] == "1")
            {
                b.Cblob = ReadCblob();
            }
            return b;
        }

        private SRow ReadRow()
        {
            string[] t = Next("TR");
            SRow r = new SRow { T = t };
            int reps = PI(t[21]);
            int blobs = PI(t[22]);
            string[] sp = Next("SP");
            r.Segments = PI(sp[1]);
            if (r.Segments > 0)
            {
                r.Xcoords = new int[r.Segments + 1];
                for (int i = 0; i <= r.Segments; ++i)
                {
                    r.Xcoords[i] = PI(sp[2 + i]);
                }
                r.Quads = new QUAD_COEFFS[r.Segments];
                int at = 3 + r.Segments;
                for (int i = 0; i < r.Segments; ++i)
                {
                    r.Quads[i] = new QUAD_COEFFS(PD(sp[at]), PF(sp[at + 1]), PF(sp[at + 2]));
                    at += 3;
                }
            }
            for (int i = 0; i < reps; ++i)
            {
                r.Reps.Add(ReadWerd());
            }
            for (int i = 0; i < blobs; ++i)
            {
                r.Blobs.Add(ReadBlobnbox());
            }
            return r;
        }

        internal List<SBlock> Read()
        {
            string[] t = Next("TBS");
            int n = PI(t[1]);
            List<SBlock> blocks = new List<SBlock>();
            for (int i = 0; i < n; ++i)
            {
                SBlock blk = new SBlock { T = Next("TB") };
                foreach (string name in kListNames)
                {
                    string[] ls = Next("LS");
                    Assert.Equal(name, ls[1]);
                    List<SBlob> list = new List<SBlob>();
                    int count = PI(ls[2]);
                    for (int k = 0; k < count; ++k)
                    {
                        list.Add(ReadBlobnbox());
                    }
                    blk.Lists.Add(list);
                }
                int rows = PI(blk.T[20]);
                for (int r = 0; r < rows; ++r)
                {
                    blk.Rows.Add(ReadRow());
                }
                blocks.Add(blk);
            }
            Assert.Equal(lines.Length, pos);
            return blocks;
        }
    }

    private static C_OUTLINE BuildOutline(SOutline s)
    {
        DIR128[] steps = new DIR128[s.Len];
        for (int i = 0; i < s.Len; ++i)
        {
            steps[i] = new DIR128((short)((s.Codes[i] - '0') << (7 - 2)));
        }
        C_OUTLINE o = new C_OUTLINE(new ICOORD((short)s.X, (short)s.Y), steps, (short)s.Len);
        for (int bit = 0; bit < 16; ++bit)
        {
            o.set_flag((C_OUTLINE_FLAGS)bit, (s.Flags & (1UL << bit)) != 0);
        }
        C_OUTLINE_IT it = new C_OUTLINE_IT(o.child());
        foreach (SOutline c in s.Children)
        {
            it.AddToEnd(BuildOutline(c));
        }
        return o;
    }

    private static C_BLOB BuildCblob(SCblob s)
    {
        C_BLOB blob = new C_BLOB();
        C_OUTLINE_IT it = new C_OUTLINE_IT(blob.out_list());
        foreach (SOutline o in s.Outlines)
        {
            it.AddToEnd(BuildOutline(o));
        }
        Assert.Equal(s.Hash, BlobHash(blob));
        return blob;
    }

    private static WERD BuildWerd(SWerd s)
    {
        WERD w = new WERD();
        C_BLOB_IT it = new C_BLOB_IT(w.cblob_list());
        foreach (SCblob c in s.Blobs)
        {
            it.AddToEnd(BuildCblob(c));
        }
        C_BLOB_IT rit = new C_BLOB_IT(w.rej_cblob_list());
        foreach (SCblob c in s.Rejects)
        {
            rit.AddToEnd(BuildCblob(c));
        }
        w.set_blanks((byte)s.Blanks);
        for (int f = 0; f <= (int)WERD_FLAGS.W_INVERSE; ++f)
        {
            w.set_flag((WERD_FLAGS)f, s.Flags[f] == '1');
        }
        return w;
    }

    private static BLOBNBOX BuildBlobnbox(SBlob s)
    {
        string[] t = s.T;
        BLOBNBOX b = s.Cblob != null ? new BLOBNBOX(BuildCblob(s.Cblob)) : new BLOBNBOX();
        b.set_bounding_box(PBox(t[1]));
        b.set_reduced_box(PBox(t[2]));
        b.joined = t[3] == "1";
        b.reduced = t[4] == "1";
        b.owns_cblob_ = t[5] == "1";
        SetField(b, "area", PI(t[8]));
        b.set_repeated_set(PI(t[9]));
        b.set_left_tab_type((TabType)PI(t[10]));
        b.set_right_tab_type((TabType)PI(t[11]));
        b.set_region_type((BlobRegionType)PI(t[12]));
        b.set_flow((BlobTextFlowType)PI(t[13]));
        b.set_special_text_type((BlobSpecialTextType)PI(t[14]));
        b.set_left_rule(PI(t[15]));
        b.set_right_rule(PI(t[16]));
        b.set_left_crossing_rule(PI(t[17]));
        b.set_right_crossing_rule(PI(t[18]));
        SetField(b, "base_char_top_", (short)PI(t[19]));
        SetField(b, "base_char_bottom_", (short)PI(t[20]));
        b.baseline_y_ = (short)PI(t[21]);
        b.set_line_crossings(PI(t[22]));
        b.set_horz_stroke_width(PF(t[23]));
        b.set_vert_stroke_width(PF(t[24]));
        SetField(b, "area_stroke_width_", PF(t[25]));
        b.set_horz_possible(t[26][0] == '1');
        b.set_vert_possible(t[26][1] == '1');
        b.set_leader_on_left(t[26][2] == '1');
        b.set_leader_on_right(t[26][3] == '1');
        return b;
    }

    private static TO_ROW BuildRow(SRow s)
    {
        string[] t = s.T;
        TO_ROW r = new TO_ROW();
        r.merged = t[1][0] == '1';
        r.all_caps = t[1][1] == '1';
        r.used_dm_model = t[1][2] == '1';
        r.projection_left = PI(t[2]);
        r.projection_right = PI(t[3]);
        r.pitch_decision = (PITCH_TYPE)PI(t[4]);
        r.fixed_pitch = PF(t[5]);
        r.fp_space = PF(t[6]);
        r.fp_nonsp = PF(t[7]);
        r.pr_space = PF(t[8]);
        r.pr_nonsp = PF(t[9]);
        r.spacing = PF(t[10]);
        r.xheight = PF(t[11]);
        r.xheight_evidence = PI(t[12]);
        r.ascrise = PF(t[13]);
        r.descdrop = PF(t[14]);
        r.body_size = PF(t[15]);
        r.min_space = PI(t[16]);
        r.max_nonspace = PI(t[17]);
        r.space_threshold = PI(t[18]);
        r.kern_size = PF(t[19]);
        r.space_size = PF(t[20]);
        SetField(r, "y_min", PF(t[23]));
        SetField(r, "y_max", PF(t[24]));
        SetField(r, "initial_y_min", PF(t[25]));
        SetField(r, "m", PF(t[26]));
        SetField(r, "c", PF(t[27]));
        SetField(r, "error", PF(t[28]));
        SetField(r, "para_c", PF(t[29]));
        SetField(r, "para_error", PF(t[30]));
        SetField(r, "y_origin", PF(t[31]));
        SetField(r, "credibility", PF(t[32]));
        r.set_num_repeated_sets(PI(t[33]));
        r.baseline.segments = s.Segments;
        if (s.Segments > 0)
        {
            r.baseline.xcoords = (int[])s.Xcoords.Clone();
            r.baseline.quadratics = (QUAD_COEFFS[])s.Quads.Clone();
        }
        WERD_IT wit = new WERD_IT(r.rep_words);
        foreach (SWerd w in s.Reps)
        {
            wit.AddToEnd(BuildWerd(w));
        }
        BLOBNBOX_IT bit = new BLOBNBOX_IT(r.blob_list());
        foreach (SBlob b in s.Blobs)
        {
            bit.AddToEnd(BuildBlobnbox(b));
        }
        return r;
    }

    private static TO_BLOCK_LIST BuildBlocks(List<SBlock> state)
    {
        TO_BLOCK_LIST list = new TO_BLOCK_LIST();
        TO_BLOCK_IT it = new TO_BLOCK_IT(list);
        foreach (SBlock s in state)
        {
            string[] b = s.T;
            TBOX box = PBox(b[17]);
            BLOCK blk = new BLOCK("", true, 0, 0, box.left(), box.bottom(), box.right(), box.top());
            int polyType = PI(b[18]);
            if (polyType >= 0)
            {
                blk.pdblk.set_poly_block(new POLY_BLOCK(PBox(b[19]), (PolyBlockType)polyType));
            }
            blk.set_classify_rotation(new FCOORD(PF(b[21]), PF(b[22])));
            blk.set_re_rotation(new FCOORD(PF(b[23]), PF(b[24])));
            blk.set_skew(new FCOORD(PF(b[25]), PF(b[26])));
            blk.set_right_to_left(b[27] == "1");
            blk.set_xheight(PI(b[28]));
            TO_BLOCK tb = new TO_BLOCK(blk);
            tb.pitch_decision = (PITCH_TYPE)PI(b[1]);
            tb.line_spacing = PF(b[2]);
            tb.line_size = PF(b[3]);
            tb.max_blob_size = PF(b[4]);
            tb.baseline_offset = PF(b[5]);
            tb.xheight = PF(b[6]);
            tb.fixed_pitch = PF(b[7]);
            tb.kern_size = PF(b[8]);
            tb.space_size = PF(b[9]);
            tb.min_space = PI(b[10]);
            tb.max_nonspace = PI(b[11]);
            tb.fp_space = PF(b[12]);
            tb.fp_nonsp = PF(b[13]);
            tb.pr_space = PF(b[14]);
            tb.pr_nonsp = PF(b[15]);
            BLOBNBOX_LIST[] lists = { tb.blobs, tb.underlines, tb.noise_blobs, tb.small_blobs, tb.large_blobs, tb.small_word_blobs };
            for (int li = 0; li < lists.Length; ++li)
            {
                BLOBNBOX_IT bit = new BLOBNBOX_IT(lists[li]);
                foreach (SBlob sb in s.Lists[li])
                {
                    bit.AddToEnd(BuildBlobnbox(sb));
                }
            }
            TO_ROW_IT rit = new TO_ROW_IT(tb.get_rows());
            int index = 0;
            int keyRow = PI(b[16]);
            foreach (SRow sr in s.Rows)
            {
                TO_ROW r = BuildRow(sr);
                rit.AddToEnd(r);
                if (index == keyRow)
                {
                    tb.key_row = r;
                }
                ++index;
            }
            it.AddToEnd(tb);
        }
        return list;
    }

    // ---- a fresh engine of the port with parameters ------------------------------------------------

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

        internal void Set(IEnumerable<(string Name, string Value, string Def)> settings, bool set)
        {
            foreach ((string name, string value, string def) in settings)
            {
                bool ok = ParamUtils.SetParam(name, set ? value : def, SetParamConstraint.None,
                                              Params.GlobalParams, Params.MemberParams);
                Assert.True(ok, "cannot set parameter " + name);
            }
        }
    }

    private static readonly (string Name, string Value, string Def)[] NoSettings =
        Array.Empty<(string, string, string)>();

    // ---- the scenarios (mirrored from the harness) ----------------------------------------------------------------

    private sealed class Scn
    {
        internal string Name = "";
        internal int Kind;
        internal bool UseBoxBottoms;
        internal bool EnableSplines;
        internal bool RemoveNoise;
        internal bool OldBaselines;
        internal (string Name, string Value, string Def)[] Settings = NoSettings;
        internal int Direct;
    }

    private static readonly (string, string, string)[] kFuzzA =
    {
        ("textord_min_blob_height_fraction", "0.5", "0.75"),
        ("textord_underline_width", "1.5", "2.0"),
        ("textord_max_blob_overlaps", "2", "4"),
        ("textord_chop_width", "1.0", "1.5"),
        ("textord_spline_minblobs", "4", "8"),
        ("textord_spline_medianwin", "4", "6"),
    };

    private static readonly (string, string, string)[] kFuzzB =
    {
        ("textord_spline_shift_fraction", "0.05", "0.02"),
        ("textord_xheight_mode_fraction", "0.3", "0.4"),
        ("textord_xheight_error_margin", "0.2", "0.1"),
        ("textord_lms_line_trials", "6", "12"),
        ("textord_min_xheight", "6", "10"),
        ("textord_new_initial_xheight", "0", "1"),
        ("textord_fix_xheight_bug", "0", "1"),
        ("textord_ascx_ratio_min", "1.1", "1.25"),
        ("textord_descx_ratio_max", "0.8", "0.6"),
    };

    private static readonly Scn[] kScenarios =
    {
        new Scn { Name = "ctor", Kind = 0 },
        new Scn { Name = "st1", Kind = 1, UseBoxBottoms = true },
        new Scn { Name = "st0", Kind = 1 },
        new Scn { Name = "sp_b1_s0", Kind = 2, UseBoxBottoms = true },
        new Scn { Name = "sp_b0_s0", Kind = 2 },
        new Scn { Name = "sp_b1_s1_n0_o0", Kind = 2, UseBoxBottoms = true, EnableSplines = true },
        new Scn { Name = "sp_b1_s1_n1_o0", Kind = 2, UseBoxBottoms = true, EnableSplines = true, RemoveNoise = true },
        new Scn { Name = "sp_b0_s1_n0_o0", Kind = 2, EnableSplines = true },
        new Scn { Name = "sp_b0_s1_n1_o0", Kind = 2, EnableSplines = true, RemoveNoise = true },
        new Scn { Name = "sp_b1_s1_n0_o1", Kind = 2, UseBoxBottoms = true, EnableSplines = true, OldBaselines = true },
        new Scn { Name = "sp_b0_s1_n1_o1", Kind = 2, EnableSplines = true, RemoveNoise = true, OldBaselines = true },
        new Scn
        {
            Name = "restore0", Kind = 2, UseBoxBottoms = true, EnableSplines = true, RemoveNoise = true,
            Settings = new[] { ("textord_restore_underlines", "0", "1") },
        },
        new Scn { Name = "fuzzA", Kind = 2, EnableSplines = true, RemoveNoise = true, Settings = kFuzzA },
        new Scn { Name = "fuzzB", Kind = 2, UseBoxBottoms = true, EnableSplines = true, Settings = kFuzzB },
        new Scn { Name = "pageskew", Kind = 4, UseBoxBottoms = true, EnableSplines = true },
        new Scn { Name = "d_sme", Kind = 3, Direct = 1 },
        new Scn { Name = "d_fls", Kind = 3, Direct = 2 },
        new Scn { Name = "d_rows", Kind = 3, UseBoxBottoms = true, Direct = 3 },
        new Scn { Name = "d_adj", Kind = 3, UseBoxBottoms = true, Direct = 4 },
    };

    private static (string Name, string Value, string Def)[] WithOldBaselines(Scn s)
    {
        List<(string Name, string Value, string Def)> v = new List<(string, string, string)>(s.Settings);
        v.Add(("textord_old_baselines", s.OldBaselines ? "1" : "0", "1"));
        return v.ToArray();
    }

    private static void DirectSme(List<string> os, Rng g)
    {
        List<string> l = new List<string>();
        for (int i = 0; i < 300; ++i)
        {
            double perp = g.Range(-300000, 300000) / 100.0;
            double spacing = g.Range(300, 20000) / 100.0;
            double offset = g.Range(-1500, 1500) / 100.0;
            l.Add(D(BaselineBlock.SpacingModelError(perp, spacing, offset)));
        }
        Emit(os, "d_sme", l);
    }

    private static void DirectFls(List<string> os, BaselineDetect bd, Rng g)
    {
        List<string> l = new List<string>();
        if (bd.blocks().Count == 0)
        {
            l.Add("NOBLOCK");
            Emit(os, "d_fls", l);
            return;
        }
        BaselineBlock bb = bd.blocks()[0];
        for (int iter = 0; iter < 120; ++iter)
        {
            int n = g.Range(0, 14);
            double basePos = g.Range(-50000, 50000) / 100.0;
            double gap = g.Range(2000, 12000) / 100.0;
            List<double> positions = new List<double>();
            double at = basePos;
            for (int i = 0; i < n; ++i)
            {
                positions.Add(at + g.Range(-250, 250) / 100.0);
                at += gap * (g.Ri(5) == 0 ? 2 : 1);
            }
            double mIn = iter % 9 == 0 ? 0.0 : gap * (90 + g.Range(0, 20)) / 100.0;
            double r = bb.FitLineSpacingModel(positions, mIn, out double mOut, out double cOut, out int idx);
            l.Add("F " + N(n) + " " + D(mIn) + " " + D(r) + " " + D(mOut) + " " + D(cOut) + " " + N(idx));
            double r2 = bb.FitLineSpacingModel(positions, mIn, out double m2, out double c2, out _);
            l.Add("G " + D(r2) + " " + D(m2) + " " + D(c2));
        }
        Emit(os, "d_fls", l);
    }

    private static void DirectRows(List<string> os, BaselineDetect bd, Rng g)
    {
        List<string> l = new List<string>();
        for (int i = 0; i < bd.blocks().Count; ++i)
        {
            BaselineBlock bb = bd.blocks()[i];
            for (int j = 0; j < bb.rows().Count; ++j)
            {
                BaselineRow r = bb.rows()[j];
                StringBuilder s = new StringBuilder("RW " + N(i) + " " + N(j));
                for (int k = 0; k < 3; ++k)
                {
                    float dx = 1.0f - g.Range(0, 30) / 10000.0f;
                    float dy = g.Range(-300, 300) / 10000.0f;
                    FCOORD dir = new FCOORD(dx, dy);
                    s.Append(' ').Append(D(r.PerpDisp(dir)));
                }
                foreach (double x in new[] { -50.5, 0.0, 17.0, 640.25 })
                {
                    s.Append(' ').Append(D(r.StraightYAtX(x)));
                }
                for (int k = 0; k < 2; ++k)
                {
                    float px = g.Range(0, 90000) / 100.0f;
                    float py = g.Range(0, 60000) / 100.0f;
                    FCOORD pt = new FCOORD(px, py);
                    s.Append(' ').Append(F(r.PerpDistanceFromBaseline(pt)));
                }
                if (j + 1 < bb.rows().Count)
                {
                    s.Append(' ').Append(D(r.SpaceBetween(bb.rows()[j + 1])));
                }
                l.Add(s.ToString());
            }
        }
        Emit(os, "d_rows", l);
    }

    private static void DirectAdj(List<string> os, BaselineDetect bd, Rng g)
    {
        List<string> l = new List<string>();
        for (int i = 0; i < bd.blocks().Count; ++i)
        {
            BaselineBlock bb = bd.blocks()[i];
            for (int j = 0; j < bb.rows().Count; ++j)
            {
                BaselineRow r = bb.rows()[j];
                FCOORD dir = new FCOORD(1.0f, g.Range(-40, 40) / 1000.0f);
                r.AdjustBaselineToParallel(0, dir);
                double spacing = g.Range(500, 6000) / 100.0;
                double offset = g.Range(0, 1000) / 100.0;
                double ret = r.AdjustBaselineToGrid(0, dir, spacing, offset);
                l.Add("AD " + D(spacing) + " " + D(offset) + " " + D(ret));
                l.Add(RowMembers(i, j, r));
            }
        }
        Emit(os, "d_adj", l);
    }

    private sealed class SkipOldBaselines : Exception
    {
    }

    // Runs one scenario on the port and returns its sections; throws SkipOldBaselines when the port has
    // no make_old_baselines yet.
    private static List<string> RunScenario(Scn s, List<SBlock> state, ICOORD pageTr, FCOORD skew, bool emptyRow,
                                            Rng g)
    {
        List<string> os = new List<string>();
        Engine e = new Engine();
        TO_BLOCK_LIST blocks = BuildBlocks(state);
        if (emptyRow && s.Kind != 0 && s.Direct != 1 && s.Direct != 2)
        {
            Emit(os, s.Name, new List<string> { "SKIP empty_row" });
            return os;
        }
        e.Set(WithOldBaselines(s), true);
        FCOORD otherSkew = new FCOORD(0.9998f, 0.02f);
        FCOORD used = s.Kind == 4 ? otherSkew : skew;
        BaselineDetect bd = new BaselineDetect(0, used, blocks, e.Params.GlobalParams);
        try
        {
            switch (s.Kind)
            {
                case 0:
                    break;
                case 1:
                    bd.ComputeStraightBaselines(s.UseBoxBottoms);
                    break;
                case 2:
                case 4:
                    bd.ComputeStraightBaselines(s.UseBoxBottoms);
                    bd.ComputeBaselineSplinesAndXheights(pageTr, s.EnableSplines, s.RemoveNoise, false, e.Tx);
                    break;
                default:
                    if (s.Direct == 3 || s.Direct == 4)
                    {
                        bd.ComputeStraightBaselines(s.UseBoxBottoms);
                    }
                    break;
            }
        }
        catch (NotImplementedException ex) when (s.OldBaselines && ex.Message.Contains("oldbasel", StringComparison.Ordinal))
        {
            throw new SkipOldBaselines();
        }
        if (s.Kind == 3)
        {
            switch (s.Direct)
            {
                case 1:
                    DirectSme(os, g);
                    break;
                case 2:
                    DirectFls(os, bd, g);
                    break;
                case 3:
                    DirectRows(os, bd, g);
                    break;
                default:
                    DirectAdj(os, bd, g);
                    break;
            }
        }
        List<string> res = new List<string>();
        WriteDetect(res, bd, used, 0);
        res.AddRange(WriteState(blocks, false));
        Emit(os, s.Name + ".state", res);
        return os;
    }

    // ---- the configurations of a page ----------------------------------------------------------------------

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

    // Skips the sections of the reference that start at pos and end before the line that starts with
    // "S " followed by a name that is not one of the scenario's sections: here simply one section.
    private static void SkipSection(string[] expected, ref int pos, string what)
    {
        Assert.True(pos < expected.Length && expected[pos].StartsWith("S ", StringComparison.Ordinal),
                    $"{what}: no section at file line {pos + 1}.");
        string[] t = expected[pos].Split(' ');
        int count = PI(t[2]);
        pos += 1 + (count <= 40 ? count : 16);
    }

    private static int skipped;

    private static void RunConfig(string states, string key, string cfg, int configIndex, ulong seed, int imageWidth,
                                  int imageHeight, string[] expected, ref int pos, ref long lines)
    {
        Compare(new List<string> { "C " + cfg }, expected, ref pos, key);
        string name = key + "." + cfg;
        string path = Path.Combine(states, name + ".txt");
        Assert.True(File.Exists(path), "Missing state " + path);
        string[] stateLines = File.ReadAllLines(path);
        Compare(new List<string> { "STATE " + name + " " + N(stateLines.Length) + " " + Hex64(HashLines(new List<string>(stateLines))) },
                expected, ref pos, name);
        List<SBlock> state = new StateReader(stateLines).Read();
        // The state written again from the rebuilt objects is the state of the file.
        List<string> again = WriteState(BuildBlocks(state), true);
        Assert.Equal(stateLines.Length, again.Count);
        for (int i = 0; i < again.Count; ++i)
        {
            Assert.True(stateLines[i] == again[i], $"{name}: the rebuilt state differs at line {i + 1}.\nfile:    {stateLines[i]}\nrebuilt: {again[i]}");
        }
        ICOORD pageTr = new ICOORD((short)imageWidth, (short)imageHeight);
        bool emptyRow = HasEmptyRow(BuildBlocks(state));
        FCOORD skew = new FCOORD(1.0f, 0.0f);
        int idx = 0;
        foreach (Scn s in kScenarios)
        {
            Rng g = MakeRng(seed, configIndex, idx++);
            string what = name + " " + s.Name;
            List<string> actual;
            try
            {
                actual = RunScenario(s, state, pageTr, skew, emptyRow, g);
            }
            catch (SkipOldBaselines)
            {
                SkipSection(expected, ref pos, what);
                ++skipped;
                continue;
            }
            lines += actual.Count;
            Compare(actual, expected, ref pos, what);
        }
    }

    [Fact]
    public void BaselineDetectMatchesNative()
    {
        string? expectedPath = Env("TESS_BASELINEDETECT_EXPECTED");
        string? reference = Env("TESS_BASELINEDETECT_REFERENCE");
        if (expectedPath == null || reference == null)
        {
            Assert.False(IsCi(), "TESS_BASELINEDETECT_EXPECTED and TESS_BASELINEDETECT_REFERENCE must be set in CI.");
            return;
        }
        Assert.True(File.Exists(expectedPath), $"Missing baselinedetect reference: {expectedPath}");
        full = Env("TESS_BASELINEDETECT_FULL") != null;
        skipped = 0;
        string states = Path.Combine(reference, "states");

        string[] expected = File.ReadAllLines(expectedPath);
        int pos = 0;
        int images = 0;
        int configs = 0;
        long lines = 0;
        bool ended = false;
        while (pos < expected.Length && !ended)
        {
            string line = expected[pos];
            if (line.StartsWith("I ", StringComparison.Ordinal))
            {
                string[] t = line.Split(' ');
                string key = t[1];
                int w = int.Parse(t[2], CultureInfo.InvariantCulture);
                int h = int.Parse(t[3], CultureInfo.InvariantCulture);
                ulong seed = ulong.Parse(t[4], CultureInfo.InvariantCulture);
                Compare(new List<string> { "I " + key + " " + N(w) + " " + N(h) + " " + N((long)seed) }, expected,
                        ref pos, key);
                string[] names = { "c1", "c2", "c5", "c4", "w8", "w10", "c13", "r1", "r3" };
                int configIndex = 0;
                foreach (string cfg in names)
                {
                    bool small = (long)w * h <= 1500000;
                    if (configIndex >= 3 && !small)
                    {
                        break;
                    }
                    RunConfig(states, key, cfg, configIndex, seed, w, h, expected, ref pos, ref lines);
                    configIndex++;
                    configs++;
                }
                images++;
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
        Assert.True(images >= 11, $"Only {images} images in the reference.");
        if (IsCi())
        {
            // 11 synthetic pages, 7 pages and 8 blocks of the corpus, thresholding method 0.
            Assert.Equal(26, images);
        }
        output.WriteLine($"images {images}, configurations {configs}, result lines {lines}, skipped sections (old baselines) {skipped}");
    }
}
