// Differential test for textord/wordseg (make_single_word, set_row_spaces, row_words, row_words2,
// make_real_words, make_rep_words, make_real_word), textord/tospace (to_spacing and everything it
// calls, make_prop_words, make_blob_words, make_a_word_break and the blob measures) and
// textord/gap_map (GAPMAP) against the real upstream code (tests/native/tospace/harness.cpp).
//
// The native harness runs the real TextordPage (find_components, make_rows or make_single_row, the
// baselines, the real compute_fixed_pitch) on every page and writes the state of the TO_BLOCKs at
// that point to states/<name>.txt: every TO_ROW with its blobs and outlines and its repeated char
// words. This test rebuilds identical TO_ROWs from the state (the hash of every blob is checked), so
// it does not depend on the ports of makerow, baselinedetect and topitch, and then repeats every
// scenario of the harness on the port: the words made by to_spacing and make_real_words under many
// parameter sets, and direct calls of the functions. Every scenario must write the identical lines
// (sections "S name count hash" with the lines; a long section is shortened to its first 12 and last
// 4 lines, the hash covers all of them). The scenario code is mirrored from the harness: keep both
// files in step.
//
// The calls that the port does not have yet are not made: compute_fixed_pitch (the state already
// has its result) and fixed_pitch_words (a block with a row that the real make_real_words gives to
// it is written as "BKSKIP" by the harness and is skipped here).
//
// TESS_TOSPACE_EXPECTED names the harness output, TESS_TOSPACE_REFERENCE the directory with the
// states. In CI a missing reference is a failure; locally the test is skipped.
// TESS_TOSPACE_FULL=1 (together with the harness variable TOSPACE_FULL) writes every line of every
// section, for debugging a mismatch.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using Xunit.Abstractions;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using CCStructBase = Tesseract.CCStruct.CCStruct;
using ROW_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ROW>.Iterator;
using TextordClass = Tesseract.Textord.Textord;
using TO_BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>.Iterator;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;
using TO_ROW_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>.Iterator;
using WERD_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.WERD>.Iterator;

namespace Tesseract.Tests.Textord;

public sealed class TospaceDifferentialTests
{
    private const ulong kBasis = 14695981039346656037UL;

    private readonly ITestOutputHelper output;

    public TospaceDifferentialTests(ITestOutputHelper output)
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

    // ---- outlines, blobs and words --------------------------------------------------------------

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

    private static ulong CblobsHash(C_BLOB_LIST list)
    {
        ulong h = kBasis;
        C_BLOB_IT it = new C_BLOB_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            Mix(ref h, (long)BlobHash(it.Data()));
            TBOX b = it.Data().bounding_box();
            Mix(ref h, b.left());
            Mix(ref h, b.bottom());
            Mix(ref h, b.right());
            Mix(ref h, b.top());
        }
        return h;
    }

    private static string WordLine(WERD w)
    {
        StringBuilder s = new StringBuilder();
        s.Append("W ").Append(N(w.cblob_list().Length())).Append(' ').Append(Hex64(CblobsHash(w.cblob_list())))
            .Append(' ').Append(N(w.rej_cblob_list().Length())).Append(' ')
            .Append(Hex64(CblobsHash(w.rej_cblob_list()))).Append(' ');
        for (int f = 0; f <= (int)WERD_FLAGS.W_INVERSE; ++f)
        {
            s.Append(B(w.flag((WERD_FLAGS)f)));
        }
        s.Append(' ').Append(N((int)w.space())).Append(' ').Append(BoxText(w.bounding_box()));
        return s.ToString();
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

    // ---- the state of the TO_BLOCKs ---------------------------------------------------------------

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
        internal TBOX Box;
        internal bool Joined;
        internal bool Reduced;
        internal TBOX Red;
        internal bool Owns;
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
        internal string Bools = "";
        internal int ProjectionLeft;
        internal int ProjectionRight;
        internal int Pitch;
        internal float FixedPitch;
        internal float FpSpace;
        internal float FpNonsp;
        internal float PrSpace;
        internal float PrNonsp;
        internal float Spacing;
        internal float Xheight;
        internal int XheightEvidence;
        internal float Ascrise;
        internal float Descdrop;
        internal float BodySize;
        internal int MinSpace;
        internal int MaxNonspace;
        internal int SpaceThreshold;
        internal float KernSize;
        internal float SpaceSize;
        internal int Segments;
        internal int[] Xcoords = Array.Empty<int>();
        internal QUAD_COEFFS[] Quads = Array.Empty<QUAD_COEFFS>();
        internal readonly List<SWerd> Reps = new List<SWerd>();
        internal readonly List<SBlob> Blobs = new List<SBlob>();
    }

    private sealed class SBlock
    {
        internal int Pitch;
        internal float LineSpacing;
        internal float LineSize;
        internal float MaxBlobSize;
        internal float BaselineOffset;
        internal float Xheight;
        internal float FixedPitch;
        internal float KernSize;
        internal float SpaceSize;
        internal int MinSpace;
        internal int MaxNonspace;
        internal float FpSpace;
        internal float FpNonsp;
        internal float PrSpace;
        internal float PrNonsp;
        internal int KeyRow;
        internal TBOX Box;
        internal int PolyType;
        internal TBOX PolyBox;
        internal readonly List<SRow> Rows = new List<SRow>();
    }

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
            SBlob b = new SBlob
            {
                Box = PBox(t[1]),
                Joined = t[2] == "1",
                Reduced = t[3] == "1",
                Red = PBox(t[4]),
                Owns = t[5] == "1",
            };
            if (t[6] == "1")
            {
                b.Cblob = ReadCblob();
            }
            return b;
        }

        private SRow ReadRow()
        {
            string[] t = Next("TR");
            SRow r = new SRow
            {
                Bools = t[1],
                ProjectionLeft = PI(t[2]),
                ProjectionRight = PI(t[3]),
                Pitch = PI(t[4]),
                FixedPitch = PF(t[5]),
                FpSpace = PF(t[6]),
                FpNonsp = PF(t[7]),
                PrSpace = PF(t[8]),
                PrNonsp = PF(t[9]),
                Spacing = PF(t[10]),
                Xheight = PF(t[11]),
                XheightEvidence = PI(t[12]),
                Ascrise = PF(t[13]),
                Descdrop = PF(t[14]),
                BodySize = PF(t[15]),
                MinSpace = PI(t[16]),
                MaxNonspace = PI(t[17]),
                SpaceThreshold = PI(t[18]),
                KernSize = PF(t[19]),
                SpaceSize = PF(t[20]),
            };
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
                string[] b = Next("TB");
                SBlock blk = new SBlock
                {
                    Pitch = PI(b[1]),
                    LineSpacing = PF(b[2]),
                    LineSize = PF(b[3]),
                    MaxBlobSize = PF(b[4]),
                    BaselineOffset = PF(b[5]),
                    Xheight = PF(b[6]),
                    FixedPitch = PF(b[7]),
                    KernSize = PF(b[8]),
                    SpaceSize = PF(b[9]),
                    MinSpace = PI(b[10]),
                    MaxNonspace = PI(b[11]),
                    FpSpace = PF(b[12]),
                    FpNonsp = PF(b[13]),
                    PrSpace = PF(b[14]),
                    PrNonsp = PF(b[15]),
                    KeyRow = PI(b[16]),
                    Box = PBox(b[17]),
                    PolyType = PI(b[18]),
                };
                if (blk.PolyType >= 0)
                {
                    blk.PolyBox = PBox(b[19]);
                }
                int rows = PI(b[20]);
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

    // ---- rebuilding the objects ---------------------------------------------------------------------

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
        BLOBNBOX b = s.Cblob != null ? new BLOBNBOX(BuildCblob(s.Cblob)) : new BLOBNBOX();
        b.set_bounding_box(s.Box);
        b.joined = s.Joined;
        b.set_reduced_box(s.Red);
        b.reduced = s.Reduced;
        b.owns_cblob_ = s.Owns;
        return b;
    }

    private static TO_ROW BuildRow(SRow s)
    {
        TO_ROW r = new TO_ROW();
        r.merged = s.Bools[0] == '1';
        r.all_caps = s.Bools[1] == '1';
        r.used_dm_model = s.Bools[2] == '1';
        r.projection_left = s.ProjectionLeft;
        r.projection_right = s.ProjectionRight;
        r.pitch_decision = (PITCH_TYPE)s.Pitch;
        r.fixed_pitch = s.FixedPitch;
        r.fp_space = s.FpSpace;
        r.fp_nonsp = s.FpNonsp;
        r.pr_space = s.PrSpace;
        r.pr_nonsp = s.PrNonsp;
        r.spacing = s.Spacing;
        r.xheight = s.Xheight;
        r.xheight_evidence = s.XheightEvidence;
        r.ascrise = s.Ascrise;
        r.descdrop = s.Descdrop;
        r.body_size = s.BodySize;
        r.min_space = s.MinSpace;
        r.max_nonspace = s.MaxNonspace;
        r.space_threshold = s.SpaceThreshold;
        r.kern_size = s.KernSize;
        r.space_size = s.SpaceSize;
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
            BLOCK blk = new BLOCK("", true, 0, 0, s.Box.left(), s.Box.bottom(), s.Box.right(), s.Box.top());
            if (s.PolyType >= 0)
            {
                blk.pdblk.set_poly_block(new POLY_BLOCK(s.PolyBox, (PolyBlockType)s.PolyType));
            }
            TO_BLOCK tb = new TO_BLOCK(blk);
            tb.pitch_decision = (PITCH_TYPE)s.Pitch;
            tb.line_spacing = s.LineSpacing;
            tb.line_size = s.LineSize;
            tb.max_blob_size = s.MaxBlobSize;
            tb.baseline_offset = s.BaselineOffset;
            tb.xheight = s.Xheight;
            tb.fixed_pitch = s.FixedPitch;
            tb.kern_size = s.KernSize;
            tb.space_size = s.SpaceSize;
            tb.min_space = s.MinSpace;
            tb.max_nonspace = s.MaxNonspace;
            tb.fp_space = s.FpSpace;
            tb.fp_nonsp = s.FpNonsp;
            tb.pr_space = s.PrSpace;
            tb.pr_nonsp = s.PrNonsp;
            TO_ROW_IT rit = new TO_ROW_IT(tb.get_rows());
            int index = 0;
            foreach (SRow sr in s.Rows)
            {
                TO_ROW r = BuildRow(sr);
                rit.AddToEnd(r);
                if (index == s.KeyRow)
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

    private sealed class Scenario
    {
        internal readonly string Name;
        internal readonly (string Name, string Value, string Def)[] Settings;
        internal readonly bool Fuzz;
        internal readonly int RepMode;

        internal Scenario(string name, params (string, string, string)[] settings)
        {
            Name = name;
            Settings = settings;
        }

        internal Scenario(string name, bool fuzz)
        {
            Name = name;
            Settings = Array.Empty<(string, string, string)>();
            Fuzz = fuzz;
        }

        internal Scenario(string name, int repMode, params (string, string, string)[] settings)
        {
            Name = name;
            Settings = settings;
            RepMode = repMode;
        }
    }

    // Mirrors kFuzz of the harness: the parameters of the random scenarios and the values they take.
    private static readonly (string Name, string[] Values)[] FuzzParams =
    {
        ("tosp_old_to_method", new[] { "0", "1" }),
        ("tosp_old_to_constrain_sp_kn", new[] { "0", "1" }),
        ("tosp_only_use_prop_rows", new[] { "0", "1" }),
        ("tosp_force_wordbreak_on_punct", new[] { "0", "1" }),
        ("tosp_use_pre_chopping", new[] { "0", "1" }),
        ("tosp_old_to_bug_fix", new[] { "0", "1" }),
        ("tosp_block_use_cert_spaces", new[] { "0", "1" }),
        ("tosp_row_use_cert_spaces", new[] { "0", "1" }),
        ("tosp_narrow_blobs_not_cert", new[] { "0", "1" }),
        ("tosp_row_use_cert_spaces1", new[] { "0", "1" }),
        ("tosp_recovery_isolated_row_stats", new[] { "0", "1" }),
        ("tosp_only_small_gaps_for_kern", new[] { "0", "1" }),
        ("tosp_all_flips_fuzzy", new[] { "0", "1" }),
        ("tosp_fuzzy_limit_all", new[] { "0", "1" }),
        ("tosp_stats_use_xht_gaps", new[] { "0", "1" }),
        ("tosp_use_xht_gaps", new[] { "0", "1" }),
        ("tosp_only_use_xht_gaps", new[] { "0", "1" }),
        ("tosp_rule_9_test_punct", new[] { "0", "1" }),
        ("tosp_flip_fuzz_kn_to_sp", new[] { "0", "1" }),
        ("tosp_flip_fuzz_sp_to_kn", new[] { "0", "1" }),
        ("tosp_improve_thresh", new[] { "0", "1" }),
        ("gapmap_use_ends", new[] { "0", "1" }),
        ("gapmap_no_isolated_quanta", new[] { "0", "1" }),
        ("tosp_enough_space_samples_for_median", new[] { "1", "2", "3", "6" }),
        ("tosp_redo_kern_limit", new[] { "3", "10", "30" }),
        ("tosp_few_samples", new[] { "5", "40", "100" }),
        ("tosp_short_row", new[] { "5", "20", "60" }),
        ("tosp_sanity_method", new[] { "0", "1", "2" }),
        ("tosp_threshold_bias1", new[] { "0", "0.3", "0.7" }),
        ("tosp_threshold_bias2", new[] { "0", "0.5", "1.5", "2.5" }),
        ("tosp_narrow_fraction", new[] { "0.1", "0.3", "0.6" }),
        ("tosp_narrow_aspect_ratio", new[] { "0.2", "0.48", "0.9" }),
        ("tosp_wide_fraction", new[] { "0", "0.3", "0.52", "0.8" }),
        ("tosp_wide_aspect_ratio", new[] { "0", "0.6", "1.5" }),
        ("tosp_fuzzy_space_factor", new[] { "0.3", "0.6", "1.0" }),
        ("tosp_fuzzy_space_factor1", new[] { "0.3", "0.5", "0.8" }),
        ("tosp_fuzzy_space_factor2", new[] { "0.5", "0.72", "1.1" }),
        ("tosp_gap_factor", new[] { "0.5", "0.83", "1.2" }),
        ("tosp_kern_gap_factor1", new[] { "1", "2", "4" }),
        ("tosp_kern_gap_factor2", new[] { "0.8", "1.3", "3" }),
        ("tosp_kern_gap_factor3", new[] { "0", "1.5", "2.5", "5" }),
        ("tosp_ignore_big_gaps", new[] { "-1", "0", "1.2", "2.5", "1000" }),
        ("tosp_ignore_very_big_gaps", new[] { "1.5", "3.5", "10" }),
        ("tosp_rep_space", new[] { "0.5", "1.6", "5" }),
        ("tosp_enough_small_gaps", new[] { "0.3", "0.65", "0.95" }),
        ("tosp_table_kn_sp_ratio", new[] { "1", "2.25", "4" }),
        ("tosp_table_xht_sp_ratio", new[] { "0.1", "0.33", "0.8" }),
        ("tosp_table_fuzzy_kn_sp_ratio", new[] { "0", "1.5", "3", "6" }),
        ("tosp_fuzzy_kn_fraction", new[] { "0", "0.2", "0.5", "0.9" }),
        ("tosp_fuzzy_sp_fraction", new[] { "0", "0.2", "0.5", "0.9" }),
        ("tosp_min_sane_kn_sp", new[] { "1", "1.5", "3" }),
        ("tosp_init_guess_kn_mult", new[] { "1.2", "2.2", "4" }),
        ("tosp_init_guess_xht_mult", new[] { "0.1", "0.28", "0.5" }),
        ("tosp_max_sane_kn_thresh", new[] { "1", "5", "10" }),
        ("tosp_flip_caution", new[] { "0", "1.5", "5" }),
        ("tosp_large_kerning", new[] { "0.05", "0.19", "0.5" }),
        ("tosp_dont_fool_with_small_kerns", new[] { "-1", "0", "1", "3" }),
        ("tosp_near_lh_edge", new[] { "0", "0.2", "0.6" }),
        ("tosp_silly_kn_sp_gap", new[] { "0.05", "0.2", "0.5" }),
        ("tosp_pass_wide_fuzz_sp_to_context", new[] { "0", "0.4", "0.75", "1.5" }),
    };

    // 4 to 10 random parameters of FuzzParams, and the forced proportional words.
    private static (string Name, string Value, string Def)[] FuzzSettings(ref Rng g)
    {
        List<(string, string, string)> s = new List<(string, string, string)>();
        s.Add(("textord_force_make_prop_words", "1", "0"));
        int k = g.Range(4, 10);
        for (int i = 0; i < k; ++i)
        {
            int p = g.Ri(FuzzParams.Length);
            int v = g.Ri(FuzzParams[p].Values.Length);
            s.Add((FuzzParams[p].Name, FuzzParams[p].Values[v], ""));
        }
        return s.ToArray();
    }

    // Mirrors kWordScenarios of the harness.
    private static readonly Scenario[] WordScenarios =
    {
        new Scenario("base"),
        new Scenario("force", ("textord_force_make_prop_words", "1", "0")),
        new Scenario("chop", ("textord_chopper_test", "1", "0")),
        new Scenario("oldto",
            ("textord_force_make_prop_words", "1", "0"),
            ("tosp_old_to_method", "1", "0"),
            ("tosp_old_to_constrain_sp_kn", "1", "0"),
            ("tosp_old_to_bug_fix", "1", "0")),
        new Scenario("prechop",
            ("textord_force_make_prop_words", "1", "0"),
            ("tosp_use_pre_chopping", "1", "0"),
            ("tosp_improve_thresh", "1", "0")),
        new Scenario("noxht",
            ("textord_force_make_prop_words", "1", "0"),
            ("tosp_stats_use_xht_gaps", "0", "1"),
            ("tosp_use_xht_gaps", "0", "1"),
            ("tosp_only_small_gaps_for_kern", "1", "0"),
            ("tosp_threshold_bias1", "0.4", "0"),
            ("tosp_threshold_bias2", "0.5", "0"),
            ("tosp_sanity_method", "0", "1")),
        new Scenario("flips",
            ("textord_force_make_prop_words", "1", "0"),
            ("tosp_force_wordbreak_on_punct", "1", "0"),
            ("tosp_all_flips_fuzzy", "1", "0"),
            ("tosp_flip_fuzz_sp_to_kn", "0", "1"),
            ("tosp_flip_fuzz_kn_to_sp", "0", "1"),
            ("tosp_rule_9_test_punct", "1", "0"),
            ("tosp_only_use_xht_gaps", "1", "0"),
            ("tosp_dont_fool_with_small_kerns", "1.5", "-1"),
            ("tosp_row_use_cert_spaces1", "0", "1"),
            ("tosp_recovery_isolated_row_stats", "0", "1")),
        new Scenario("gapmap",
            ("textord_force_make_prop_words", "1", "0"),
            ("gapmap_use_ends", "1", "0"),
            ("gapmap_no_isolated_quanta", "1", "0"),
            ("tosp_ignore_big_gaps", "0", "-1"),
            ("tosp_only_use_prop_rows", "0", "1")),
        new Scenario("certs",
            ("textord_force_make_prop_words", "1", "0"),
            ("tosp_ignore_big_gaps", "1.5", "-1"),
            ("tosp_wide_aspect_ratio", "0.7", "0"),
            ("tosp_narrow_blobs_not_cert", "0", "1"),
            ("tosp_block_use_cert_spaces", "0", "1"),
            ("tosp_row_use_cert_spaces", "0", "1"),
            ("tosp_fuzzy_limit_all", "0", "1"),
            ("tosp_near_lh_edge", "0.3", "0"),
            ("tosp_flip_caution", "3", "0")),
        new Scenario("widefrac",
            ("textord_force_make_prop_words", "1", "0"),
            ("tosp_wide_fraction", "0", "0.52"),
            ("tosp_use_pre_chopping", "1", "0"),
            ("tosp_old_to_method", "1", "0"),
            ("tosp_ignore_big_gaps", "1000", "-1")),
        new Scenario("bias2",
            ("textord_force_make_prop_words", "1", "0"),
            ("tosp_threshold_bias2", "2.5", "0"),
            ("tosp_rep_space", "5", "1.6"),
            ("tosp_pass_wide_fuzz_sp_to_context", "0", "0.75")),
        new Scenario("repbol", 1, ("textord_force_make_prop_words", "1", "0")),
        new Scenario("repeol", 2, ("textord_force_make_prop_words", "1", "0")),
        new Scenario("fuzz0", true),
        new Scenario("fuzz1", true),
        new Scenario("fuzz2", true),
        new Scenario("fuzz3", true),
        new Scenario("fuzz4", true),
        new Scenario("fuzz5", true),
        new Scenario("fuzz6", true),
        new Scenario("fuzz7", true),
        new Scenario("fuzz8", true),
        new Scenario("fuzz9", true),
    };

    // ---- helpers of the scenarios -------------------------------------------------------------------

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

    private static string SpacingText(TO_ROW r)
    {
        return N(r.min_space) + " " + N(r.max_nonspace) + " " + N(r.space_threshold) + " " + F(r.space_size) +
               " " + F(r.kern_size);
    }

    private static string ToRowResult(TO_ROW r)
    {
        return "TRR " + N((int)r.pitch_decision) + " " + SpacingText(r) + " " + F(r.pr_space) + " " +
               F(r.pr_nonsp) + " " + F(r.fixed_pitch) + " " + F(r.xheight) + " " +
               N(r.blob_list().Length()) + " " + N(r.rep_words.Length());
    }

    // Does the real make_real_words give a row of the block to fixed_pitch_words?
    private static bool BlockHasFixedRow(Engine e, TO_BLOCK tb)
    {
        Wordseg ws = e.Tx.wordseg;
        if (ws.textord_chopper_test.Value || ws.textord_force_make_prop_words.Value)
        {
            return false;
        }
        POLY_BLOCK? pb = tb.block!.pdblk.poly_block();
        if (pb != null && !pb.IsText())
        {
            return false;
        }
        foreach (TO_ROW r in RowsOf(tb))
        {
            if (!r.blob_list().Empty() &&
                (r.pitch_decision == PITCH_TYPE.PITCH_DEF_FIXED || r.pitch_decision == PITCH_TYPE.PITCH_CORR_FIXED))
            {
                return true;
            }
        }
        return false;
    }

    private static void ResultLines(List<string> l, List<TO_BLOCK> tbs, List<bool> skipped)
    {
        for (int i = 0; i < tbs.Count; ++i)
        {
            TO_BLOCK tb = tbs[i];
            if (skipped[i])
            {
                l.Add("BKSKIP " + N(i));
                continue;
            }
            l.Add("BK " + N(i));
            foreach (TO_ROW r in RowsOf(tb))
            {
                l.Add(ToRowResult(r));
            }
            BLOCK blk = tb.block!;
            l.Add("RB " + B(blk.prop()) + " " + N(blk.fixed_pitch()) + " " + N(blk.kern()) + " " +
                  N(blk.space()) + " " + N(blk.row_list().Length()));
            ROW_IT ri = new ROW_IT(blk.row_list());
            for (ri.MarkCyclePt(); !ri.CycledList(); ri.Forward())
            {
                l.Add(RowLine(ri.Data()));
                WERD_IT wi = new WERD_IT(ri.Data().word_list());
                for (wi.MarkCyclePt(); !wi.CycledList(); wi.Forward())
                {
                    l.Add(WordLine(wi.Data()));
                }
            }
        }
    }

    private static string GapMapText(int i, GAPMAP gm)
    {
        var s = gm.Snapshot();
        ulong h = kBasis;
        if (s.map != null)
        {
            for (int k = 0; k <= s.map_max; ++k)
            {
                Mix(ref h, s.map[k]);
            }
        }
        return "GM " + N(i) + " " + N(s.total_rows) + " " + N(s.min_left) + " " + N(s.max_right) + " " +
               N(s.bucket_size) + " " + N(s.map_max) + " " + B(s.any_tabs) + " " + Hex64(h);
    }

    // Rows with repeated char words in places that the layout of the pages does not give: with mode 1 the
    // blobs up to the end of the second repeated word are cut off, so that the row starts after two of
    // them (the repeated word at the start of the row, followed by another); with mode 2 the blobs from
    // the start of the last but one repeated word on are cut off, so that two of them are after the
    // last blob. Only rows with at least three repeated words are changed.
    private static void MutateReps(List<TO_BLOCK> tbs, int mode)
    {
        foreach (TO_BLOCK tb in tbs)
        {
            foreach (TO_ROW row in RowsOf(tb))
            {
                if (row.rep_words.Length() < 3 || row.blob_list().Empty())
                {
                    continue;
                }
                List<WERD> reps = new List<WERD>();
                WERD_IT wit = new WERD_IT(row.rep_words);
                for (wit.MarkCyclePt(); !wit.CycledList(); wit.Forward())
                {
                    reps.Add(wit.Data());
                }
                int limit = mode == 1 ? reps[1].bounding_box().right() : reps[reps.Count - 2].bounding_box().left();
                BLOBNBOX_IT it = new BLOBNBOX_IT(row.blob_list());
                for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
                {
                    TBOX b = it.Data().bounding_box();
                    bool cut = mode == 1 ? b.left() <= limit : b.right() >= limit;
                    if (cut)
                    {
                        it.Extract();
                    }
                }
                BLOBNBOX_IT first = new BLOBNBOX_IT(row.blob_list());
                while (!first.Empty())
                {
                    first.MoveToFirst();
                    if (!first.Data().joined_to_prev())
                    {
                        break;
                    }
                    first.Extract();
                }
            }
        }
    }

    // The gap map, the block statistics and the queries of table_gap.
    private static void Observe(List<string> output, string prefix, Engine e, List<TO_BLOCK> tbs, ref Rng g)
    {
        List<string> l = new List<string>();
        for (int i = 0; i < tbs.Count; ++i)
        {
            GAPMAP gm = new GAPMAP(tbs[i], e.Params.GlobalParams);
            l.Add(GapMapText(i, gm));
            e.Tx.block_spacing_stats(tbs[i], gm, out bool oldProp, out short spaceW, out short nonW);
            l.Add("BS " + N(i) + " " + B(oldProp) + " " + N(spaceW) + " " + N(nonW));
            TBOX bb = tbs[i].block!.pdblk.bounding_box();
            for (int q = 0; q < 12; ++q)
            {
                int left = g.Range(bb.left() - 10, bb.right());
                int width = g.Range(0, 60);
                bool r = gm.table_gap((short)left, (short)(left + width));
                l.Add("TG " + N(i) + " " + N(left) + " " + N(left + width) + " " + B(r));
            }
        }
        Emit(output, prefix + "obs", l);
    }

    // ---- the scenarios of the words -------------------------------------------------------------------

    private static void RunWordScenario(List<string> output, List<SBlock> state, Scenario s, ulong seed,
                                        int configIndex, int idx)
    {
        Engine e = new Engine();
        Rng g = MakeRng(seed, configIndex, idx);
        e.Set(s.Fuzz ? FuzzSettings(ref g) : s.Settings, true);
        TO_BLOCK_LIST blocks = BuildBlocks(state);
        List<TO_BLOCK> tbs = BlocksOf(blocks);
        if (s.RepMode != 0)
        {
            MutateReps(tbs, s.RepMode);
        }
        List<bool> skipped = new List<bool>();
        foreach (TO_BLOCK tb in tbs)
        {
            skipped.Add(BlockHasFixedRow(e, tb));
        }
        string prefix = s.Name + ".";
        Observe(output, prefix, e, tbs, ref g);
        // make_words after the unported compute_fixed_pitch: to_spacing and make_real_words.
        e.Tx.to_spacing(blocks);
        for (int i = 0; i < tbs.Count; ++i)
        {
            if (!skipped[i])
            {
                e.Tx.wordseg.make_real_words(e.Tx, tbs[i]);
            }
        }
        List<string> l = new List<string>();
        ResultLines(l, tbs, skipped);
        Emit(output, prefix + "words", l);
    }

    // ---- the direct calls -------------------------------------------------------------------------------

    private static TBOX RndBox(ref Rng g)
    {
        int l = g.Range(0, 500);
        int b = g.Range(-10, 60);
        int w = g.Range(1, 30);
        int h = g.Range(1, 40);
        return MkBox(l, b, l + w, b + h);
    }

    private static void DirectRows(List<string> output, Engine e, List<TO_BLOCK> tbs)
    {
        List<string> l = new List<string>();
        int[] widths = { 20, 60, 150 };
        (string, string, string)[][] variants =
        {
            Array.Empty<(string, string, string)>(),
            new[]
            {
                ("textord_words_initial_lower", "0.1", "0.25"),
                ("textord_words_initial_upper", "0.5", "0.15"),
                ("words_initial_lower", "0.1", "0.25"),
                ("words_initial_upper", "0.5", "0.15"),
            },
            new[]
            {
                ("textord_words_min_minspace", "0.05", "0.3"),
                ("textord_words_minlarge", "1.0", "0.75"),
                ("textord_wordstats_smooth_factor", "0.3", "0.05"),
                ("textord_words_definite_spread", "0.1", "0.3"),
                ("textord_spacesize_ratioprop", "1.2", "2.0"),
            },
            new[]
            {
                ("textord_words_min_minspace", "0.8", "0.3"),
                ("textord_words_minlarge", "0.1", "0.75"),
                ("textord_words_initial_lower", "0.6", "0.25"),
                ("textord_words_initial_upper", "0.05", "0.15"),
                ("words_initial_lower", "0.6", "0.25"),
                ("words_initial_upper", "0.05", "0.15"),
                ("textord_wordstats_smooth_factor", "0", "0.05"),
            },
        };
        for (int v = 0; v < 4; ++v)
        {
            e.Set(variants[v], true);
            // The Wordseg object reads the parameters when it is used, so it is made after the settings.
            Wordseg ws = new Wordseg(e.Params.GlobalParams);
            for (int b = 0; b < tbs.Count; ++b)
            {
                List<TO_ROW> rows = RowsOf(tbs[b]);
                for (int r = 0; r < rows.Count; ++r)
                {
                    foreach (int mw in widths)
                    {
                        int n1 = ws.row_words(tbs[b], rows[r], mw, false);
                        l.Add("RW1 " + N(v) + " " + N(b) + " " + N(r) + " " + N(mw) + " " + N(n1) + " " +
                              SpacingText(rows[r]));
                        int n2 = ws.row_words2(tbs[b], rows[r], mw, false);
                        l.Add("RW2 " + N(v) + " " + N(b) + " " + N(r) + " " + N(mw) + " " + N(n2) + " " +
                              SpacingText(rows[r]));
                    }
                }
                ws.set_row_spaces(tbs[b], false);
                for (int r = 0; r < rows.Count; ++r)
                {
                    l.Add("SRS " + N(v) + " " + N(b) + " " + N(r) + " " + SpacingText(rows[r]));
                }
            }
            e.Set(variants[v], false);
        }
        Emit(output, "d_rows.rows", l);
    }

    private static void DirectGapmap(List<string> output, Engine e, List<TO_BLOCK> tbs, ref Rng g)
    {
        List<string> l = new List<string>();
        (string, string, string)[][] variants =
        {
            Array.Empty<(string, string, string)>(),
            new[] { ("gapmap_use_ends", "1", "0") },
            new[] { ("gapmap_use_ends", "1", "0"), ("gapmap_no_isolated_quanta", "1", "0") },
        };
        foreach ((string, string, string)[] v in variants)
        {
            e.Set(v, true);
            for (int i = 0; i < tbs.Count; ++i)
            {
                GAPMAP gm = new GAPMAP(tbs[i], e.Params.GlobalParams);
                l.Add(GapMapText(i, gm));
                TBOX bb = tbs[i].block!.pdblk.bounding_box();
                for (int q = 0; q < 40; ++q)
                {
                    int left = g.Range(bb.left() - 30, bb.right() + 30);
                    int width = g.Range(0, 90);
                    if (g.Ri(10) == 0)
                    {
                        width = g.Range(0, 3000);
                    }
                    bool r = gm.table_gap((short)left, (short)(left + width));
                    l.Add("TG " + N(i) + " " + N(left) + " " + N(left + width) + " " + B(r));
                }
            }
            e.Set(v, false);
        }
        // Rows whose last blob has been moved: left of the first one (a trailing space from a negative
        // quantum) in a third of the rows, next to the first one in another third or in all of them (a short
        // map, the clipped quanta); then rows with no x-height (the bucket size 1). The first blob of a row
        // is never moved: min_left comes from it, and upstream writes before the map when a blob is left of it.
        for (int mutation = 0; mutation < 4; ++mutation)
        {
            (string, string, string)[] ends = { ("gapmap_use_ends", "1", "0") };
            e.Set(ends, true);
            for (int i = 0; i < tbs.Count; ++i)
            {
                List<TO_ROW> rows = RowsOf(tbs[i]);
                for (int r = 0; r < rows.Count; ++r)
                {
                    List<BLOBNBOX> boxes = BoxesOf(rows[r]);
                    if (boxes.Count == 0)
                    {
                        continue;
                    }
                    if (mutation == 3)
                    {
                        rows[r].xheight = 0.0f;
                    }
                    else if (mutation == 0 && r % 3 == 1)
                    {
                        TBOX first = boxes[0].bounding_box();
                        boxes[boxes.Count - 1].set_bounding_box(
                            MkBox(first.left() - 60, first.bottom(), first.left() - 40, first.top()));
                    }
                    else if ((mutation == 1 && r % 3 == 2) || mutation == 2)
                    {
                        TBOX first = boxes[0].bounding_box();
                        boxes[boxes.Count - 1].set_bounding_box(
                            MkBox(first.left() + 1, first.bottom(), first.left() + 3, first.top()));
                    }
                }
                GAPMAP gm = new GAPMAP(tbs[i], e.Params.GlobalParams);
                l.Add("MU " + N(mutation) + " " + GapMapText(i, gm));
                TBOX bb = tbs[i].block!.pdblk.bounding_box();
                for (int q = 0; q < 20; ++q)
                {
                    int left = g.Range(bb.left() - 100, bb.right() + 30);
                    int width = g.Range(0, 90);
                    bool res = gm.table_gap((short)left, (short)(left + width));
                    l.Add("TG " + N(i) + " " + N(left) + " " + N(left + width) + " " + B(res));
                }
            }
            e.Set(ends, false);
        }
        Emit(output, "d_gapmap.gapmap", l);
    }

    private static string BreakText(bool ret, byte blanks, bool fsp, bool fnon, bool pgws, bool bang)
    {
        return B(ret) + " " + N(blanks) + " " + B(fsp) + B(fnon) + B(pgws) + B(bang);
    }

    private static void DirectBreaks(List<string> output, Engine e, List<TO_BLOCK> tbs, ref Rng g)
    {
        List<TO_ROW> rows = new List<TO_ROW>();
        foreach (TO_BLOCK tb in tbs)
        {
            rows.AddRange(RowsOf(tb));
        }
        List<string> l = new List<string>();
        if (rows.Count == 0)
        {
            Emit(output, "d_breaks.breaks", l);
            return;
        }
        (string, string, string)[][] variants =
        {
            Array.Empty<(string, string, string)>(),
            new[] { ("tosp_old_to_method", "1", "0") },
            new[] { ("tosp_use_xht_gaps", "0", "1"), ("tosp_force_wordbreak_on_punct", "1", "0") },
            new[]
            {
                ("tosp_only_use_xht_gaps", "1", "0"),
                ("tosp_all_flips_fuzzy", "1", "0"),
                ("tosp_flip_fuzz_sp_to_kn", "0", "1"),
                ("tosp_flip_fuzz_kn_to_sp", "0", "1"),
                ("tosp_rule_9_test_punct", "1", "0"),
                ("tosp_dont_fool_with_small_kerns", "1.5", "-1"),
                ("tosp_flip_caution", "3", "0"),
            },
            new[] { ("tosp_all_flips_fuzzy", "1", "0") },
            new[] { ("tosp_pass_wide_fuzz_sp_to_context", "0", "0.75"), ("tosp_kern_gap_factor3", "0", "2.5") },
        };
        for (int v = 0; v < 6; ++v)
        {
            e.Set(variants[v], true);
            for (int n = 0; n < 600; ++n)
            {
                TO_ROW row = rows[g.Ri(rows.Count)];
                // Sometimes the row has no space size or a small one.
                int spaceMode = g.Ri(6);
                float savedSpace = row.space_size;
                if (spaceMode == 0)
                {
                    row.space_size = 0.0f;
                }
                else if (spaceMode == 1)
                {
                    row.space_size = 1.0f;
                }
                int realGap = g.Range(-3, 70);
                int withinGap = g.Ri(3) == 0 ? realGap : g.Range(-3, 70);
                int prevGap = g.Ri(8) == 0 ? short.MaxValue : g.Range(-3, 70);
                int nextGap = g.Ri(8) == 0 ? short.MaxValue : g.Range(-3, 70);
                TBOX blobBox = RndBox(ref g);
                TBOX prevBox = g.Ri(10) == 0 ? new TBOX() : RndBox(ref g);
                TBOX nextBox = g.Ri(10) == 0 ? new TBOX() : RndBox(ref g);
                byte blanks = (byte)g.Range(0, 5);
                bool fsp = g.Ri(2) == 1;
                bool fnon = g.Ri(2) == 1;
                bool pgws = g.Ri(2) == 1;
                bool bang = g.Ri(12) == 0;
                bool ret = e.Tx.make_a_word_break(row, blobBox, (short)prevGap, prevBox, (short)realGap,
                                                  (short)withinGap, nextBox, (short)nextGap, ref blanks,
                                                  ref fsp, ref fnon, ref pgws, ref bang);
                row.space_size = savedSpace;
                l.Add("MB " + N(v) + " " + N(n) + " " + BreakText(ret, blanks, fsp, fnon, pgws, bang));
            }
            e.Set(variants[v], false);
        }
        Emit(output, "d_breaks.breaks", l);
    }

    private static void DirectBlobs(List<string> output, Engine e, List<TO_BLOCK> tbs, ref Rng g)
    {
        List<string> l = new List<string>();
        for (int b = 0; b < tbs.Count && b < 3; ++b)
        {
            List<TO_ROW> rows = RowsOf(tbs[b]);
            for (int r = 0; r < rows.Count && r < 30; ++r)
            {
                List<BLOBNBOX> boxes = BoxesOf(rows[r]);
                for (int i = 0; i < boxes.Count && i < 30; ++i)
                {
                    BLOBNBOX bn = boxes[i];
                    TBOX bb = bn.bounding_box();
                    string t = "BB " + N(b) + " " + N(r) + " " + N(i) + " " + B(e.Tx.narrow_blob(rows[r], bb)) +
                               B(e.Tx.wide_blob(rows[r], bb)) + B(e.Tx.suspected_punct_blob(rows[r], bb));
                    if (bn.cblob() != null)
                    {
                        TBOX rb = e.Tx.reduced_box_for_blob(bn, rows[r], out short lax);
                        t += " " + BoxText(rb) + " " + N(lax);
                    }
                    l.Add(t);
                }
                // reduced_box_next and box_next along the row (the first sets the cached reduced boxes).
                if (!rows[r].blob_list().Empty())
                {
                    BLOBNBOX_IT it = new BLOBNBOX_IT(rows[r].blob_list());
                    it.MarkCyclePt();
                    int count = 0;
                    do
                    {
                        TBOX bx = e.Tx.reduced_box_next(rows[r], it);
                        if (count < 40)
                        {
                            l.Add("RN " + N(b) + " " + N(r) + " " + N(count) + " " + BoxText(bx));
                        }
                        ++count;
                    }
                    while (!it.CycledList());
                    BLOBNBOX_IT it2 = new BLOBNBOX_IT(rows[r].blob_list());
                    it2.MarkCyclePt();
                    count = 0;
                    do
                    {
                        TBOX bx = BlobBoxFunctions.box_next(it2);
                        if (count < 40)
                        {
                            l.Add("XN " + N(b) + " " + N(r) + " " + N(count) + " " + BoxText(bx));
                        }
                        ++count;
                    }
                    while (!it2.CycledList());
                }
                WERD_IT wit = new WERD_IT(rows[r].rep_words);
                for (wit.MarkCyclePt(); !wit.CycledList(); wit.Forward())
                {
                    l.Add("FM " + N(b) + " " + N(r) + " " + F(e.Tx.find_mean_blob_spacing(wit.Data())));
                }
            }
        }
        l.Add("FM0 " + F(e.Tx.find_mean_blob_spacing(new WERD())));
        // ignore_big_gap with the four kinds of tosp_ignore_big_gaps.
        string[] values = { "-1", "0", "1.5", "1000" };
        foreach (string v in values)
        {
            (string, string, string)[] s = { ("tosp_ignore_big_gaps", v, "-1") };
            e.Set(s, true);
            for (int b = 0; b < tbs.Count; ++b)
            {
                List<TO_ROW> rows = RowsOf(tbs[b]);
                if (rows.Count == 0)
                {
                    continue;
                }
                GAPMAP gm = new GAPMAP(tbs[b], e.Params.GlobalParams);
                for (int q = 0; q < 25; ++q)
                {
                    TO_ROW row = rows[g.Ri(rows.Count)];
                    int rowLength = g.Range(0, 4000);
                    int left = g.Range(0, 800);
                    int right = left + g.Range(-2, 120);
                    bool res = e.Tx.ignore_big_gap(row, rowLength, gm, (short)left, (short)right);
                    l.Add("IG " + v + " " + N(b) + " " + N(q) + " " + B(res));
                }
            }
            e.Set(s, false);
        }
        Emit(output, "d_blobs.blobs", l);
    }

    private static void DirectRealwords(List<string> output, Engine e, List<TO_BLOCK> tbs, ref Rng g)
    {
        List<string> l = new List<string>();
        for (int b = 0; b < tbs.Count; ++b)
        {
            foreach (TO_ROW r in RowsOf(tbs[b]))
            {
                if (!r.rep_words.Empty())
                {
                    ROW? row = Wordseg.make_rep_words(r, tbs[b]);
                    l.Add("MR " + N(b) + " " + (row != null ? RowLine(row) : "-"));
                    if (row != null)
                    {
                        WERD_IT wi = new WERD_IT(row.word_list());
                        for (wi.MarkCyclePt(); !wi.CycledList(); wi.Forward())
                        {
                            l.Add(WordLine(wi.Data()));
                        }
                    }
                    break;
                }
            }
            foreach (TO_ROW r in RowsOf(tbs[b]))
            {
                if (r.rep_words.Empty())
                {
                    ROW? row = Wordseg.make_rep_words(r, tbs[b]);
                    l.Add("MR0 " + N(b) + " " + (row != null ? RowLine(row) : "-"));
                    break;
                }
            }
        }
        for (int b = 0; b < tbs.Count; ++b)
        {
            foreach (TO_ROW r in RowsOf(tbs[b]))
            {
                if (r.blob_list().Empty())
                {
                    ROW? p = e.Tx.make_prop_words(r);
                    ROW? q = e.Tx.make_blob_words(r);
                    l.Add("MP0 " + N(b) + " " + (p != null ? RowLine(p) : "-") + " " +
                          (q != null ? RowLine(q) : "-"));
                    break;
                }
            }
        }
        int done = 0;
        for (int b = 0; b < tbs.Count && done < 6; ++b)
        {
            foreach (TO_ROW r in RowsOf(tbs[b]))
            {
                if (r.blob_list().Empty() || done >= 6)
                {
                    continue;
                }
                BLOBNBOX_IT it = new BLOBNBOX_IT(r.blob_list());
                List<BLOBNBOX> boxes = BoxesOf(r);
                bool usable = !boxes[0].joined_to_prev();
                foreach (BLOBNBOX bn in boxes)
                {
                    usable = usable && bn.cblob() != null;
                }
                if (!usable)
                {
                    continue;
                }
                ++done;
                int at = 0;
                bool bol = true;
                while (at < boxes.Count)
                {
                    int end = Math.Min(boxes.Count, at + g.Range(1, 4));
                    while (end < boxes.Count && boxes[end].joined_to_prev())
                    {
                        ++end;
                    }
                    int n = end - at;
                    byte blanks = (byte)g.Range(0, 3);
                    WERD w = Wordseg.make_real_word(it, n, bol, blanks);
                    l.Add("RWD " + N(b) + " " + N(n) + " " + WordLine(w));
                    at = end;
                    bol = false;
                }
            }
        }
        Emit(output, "d_realwords.realwords", l);
    }

    // improve_row_threshold, old_to_method and stats_count_under on random rows and histograms.
    private static List<string> RunStandalone()
    {
        List<string> output = new List<string>();
        Engine e = new Engine();
        Rng g = MakeRng(777, 0, 0);
        List<string> l = new List<string>();
        string[] bias2v = { "0", "0.5", "1.5" };
        string[] sanev = { "0", "1", "2" };
        string[] enoughv = { "1", "3" };
        string[] redov = { "3", "10" };
        for (int t = 0; t < 3000; ++t)
        {
            string bug = g.Ri(2) == 1 ? "1" : "0";
            string constrain = g.Ri(2) == 1 ? "1" : "0";
            string bias2 = bias2v[g.Ri(3)];
            string small = g.Ri(2) == 1 ? "1" : "0";
            string sane = sanev[g.Ri(3)];
            string enough = enoughv[g.Ri(2)];
            string redo = redov[g.Ri(2)];
            (string, string, string)[] v =
            {
                ("tosp_old_to_bug_fix", bug, "0"),
                ("tosp_old_to_constrain_sp_kn", constrain, "0"),
                ("tosp_threshold_bias2", bias2, "0"),
                ("tosp_only_small_gaps_for_kern", small, "0"),
                ("tosp_sanity_method", sane, "1"),
                ("tosp_enough_space_samples_for_median", enough, "3"),
                ("tosp_redo_kern_limit", redo, "10"),
            };
            e.Set(v, true);
            int xh = g.Range(4, 30);
            int kn10 = g.Range(1, 100);
            int sp10 = g.Range(30, 300);
            int thr = g.Range(0, 40);
            int nk = g.Range(0, 70);
            int nsp = g.Range(0, 12);
            int bsw = g.Range(-1, 40);
            int bnw = g.Range(0, 10);
            STATS all = new STATS(0, 127);
            STATS spaces = new STATS(0, 127);
            STATS smalls = new STATS(0, 127);
            for (int i = 0; i < nk; ++i)
            {
                int value = g.Range(0, 9);
                smalls.add(value, 1);
                all.add(value, 1);
            }
            for (int i = 0; i < nsp; ++i)
            {
                int value = g.Range(9, 40);
                spaces.add(value, 1);
                all.add(value, 1);
            }
            TO_ROW row = new TO_ROW();
            row.xheight = (float)xh;
            row.kern_size = (float)kn10 / 10.0f;
            row.space_size = (float)sp10 / 10.0f;
            row.space_threshold = thr;
            e.Tx.improve_row_threshold(row, all);
            string t1 = N(row.space_threshold);
            e.Tx.old_to_method(row, all, spaces, smalls, (short)bsw, (short)bnw);
            l.Add("ST " + N(t) + " " + t1 + " " + N(row.space_threshold) + " " + F(row.space_size) + " " +
                  F(row.kern_size) + " " + N(e.Tx.stats_count_under(all, (short)thr)));
            e.Set(v, false);
        }
        Emit(output, "stats", l);
        return output;
    }

    private static void DirectSingle(List<string> output, List<TO_BLOCK> tbs, bool oneBlob)
    {
        List<string> l = new List<string>();
        if (tbs.Count > 0)
        {
            Wordseg.make_single_word(oneBlob, tbs[0].get_rows(), tbs[0].block!.row_list());
            BLOCK blk = tbs[0].block!;
            l.Add("RB " + N(blk.row_list().Length()));
            ROW_IT ri = new ROW_IT(blk.row_list());
            for (ri.MarkCyclePt(); !ri.CycledList(); ri.Forward())
            {
                l.Add(RowLine(ri.Data()));
                WERD_IT wi = new WERD_IT(ri.Data().word_list());
                for (wi.MarkCyclePt(); !wi.CycledList(); wi.Forward())
                {
                    l.Add(WordLine(wi.Data()));
                }
            }
            foreach (TO_ROW r in RowsOf(tbs[0]))
            {
                l.Add("TRR " + N(r.blob_list().Length()));
            }
        }
        Emit(output, oneBlob ? "d_single_one.single_one" : "d_single_all.single_all", l);
    }

    // ---- the configurations of a page ----------------------------------------------------------------------

    private static List<string> ReadStateLines(string path)
    {
        Assert.True(File.Exists(path), "Missing state " + path);
        return new List<string>(File.ReadAllLines(path));
    }

    private static List<string> RunConfig(string states, string key, string cfg, int configIndex, ulong seed)
    {
        List<string> output = new List<string>();
        output.Add("C " + cfg);
        string name = key + "." + cfg;
        List<string> stateLines = ReadStateLines(Path.Combine(states, name + ".txt"));
        output.Add("STATE " + name + " " + N(stateLines.Count) + " " + Hex64(HashLines(stateLines)));
        List<SBlock> state = new StateReader(stateLines.ToArray()).Read();
        if (cfg == "w8" || cfg == "w10")
        {
            // make_single_word with the state after make_single_row.
            Engine e = new Engine();
            TO_BLOCK_LIST blocks = BuildBlocks(state);
            List<TO_BLOCK> tbs = BlocksOf(blocks);
            bool oneBlob = cfg == "w10";
            Wordseg.make_single_word(oneBlob, tbs[0].get_rows(), tbs[0].block!.row_list());
            List<string> l = new List<string>();
            ROW_IT ri = new ROW_IT(tbs[0].block!.row_list());
            for (ri.MarkCyclePt(); !ri.CycledList(); ri.Forward())
            {
                l.Add(RowLine(ri.Data()));
                WERD_IT wi = new WERD_IT(ri.Data().word_list());
                for (wi.MarkCyclePt(); !wi.CycledList(); wi.Forward())
                {
                    l.Add(WordLine(wi.Data()));
                }
            }
            foreach (TO_ROW r in RowsOf(tbs[0]))
            {
                l.Add("TRR " + N(r.blob_list().Length()));
            }
            Emit(output, oneBlob ? "single_one" : "single_all", l);
            GC.KeepAlive(e);
            return output;
        }
        int scn = 0;
        foreach (Scenario s in WordScenarios)
        {
            RunWordScenario(output, state, s, seed, configIndex, scn++);
        }
        // The direct calls: a fresh engine and fresh objects for each.
        for (int d = 0; d < 7; ++d)
        {
            Engine e = new Engine();
            TO_BLOCK_LIST blocks = BuildBlocks(state);
            List<TO_BLOCK> tbs = BlocksOf(blocks);
            Rng g = MakeRng(seed, configIndex, scn++);
            switch (d)
            {
                case 0:
                    DirectRows(output, e, tbs);
                    break;
                case 1:
                    DirectGapmap(output, e, tbs, ref g);
                    break;
                case 2:
                    e.Tx.to_spacing(blocks);
                    DirectBreaks(output, e, tbs, ref g);
                    break;
                case 3:
                    DirectBlobs(output, e, tbs, ref g);
                    break;
                case 4:
                    DirectRealwords(output, e, tbs, ref g);
                    break;
                case 5:
                    DirectSingle(output, tbs, true);
                    break;
                default:
                    DirectSingle(output, tbs, false);
                    break;
            }
        }
        return output;
    }

    // ---- driver ---------------------------------------------------------------------------------------------------------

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
    public void TospaceMatchesNative()
    {
        string? expectedPath = Env("TESS_TOSPACE_EXPECTED");
        string? reference = Env("TESS_TOSPACE_REFERENCE");
        if (expectedPath == null || reference == null)
        {
            Assert.False(IsCi(), "TESS_TOSPACE_EXPECTED and TESS_TOSPACE_REFERENCE must be set in CI.");
            return;
        }
        Assert.True(File.Exists(expectedPath), $"Missing tospace reference: {expectedPath}");
        full = Env("TESS_TOSPACE_FULL") != null;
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
                string[] names = { "c1", "c2", "c3", "c4", "w8", "w10", "r1", "r2", "r3" };
                int configIndex = 0;
                foreach (string cfg in names)
                {
                    bool small = (long)w * h <= 1500000;
                    if (configIndex >= 3 && !small)
                    {
                        break;
                    }
                    List<string> actual = RunConfig(states, key, cfg, configIndex, seed);
                    lines += actual.Count;
                    Compare(actual, expected, ref pos, key + "." + cfg);
                    configIndex++;
                    configs++;
                }
                images++;
            }
            else if (line == "STANDALONE")
            {
                List<string> actual = RunStandalone();
                actual.Insert(0, "STANDALONE");
                Compare(actual, expected, ref pos, "standalone");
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
            // 6 synthetic pages, 7 pages and 8 blocks of the corpus, thresholding method 0.
            Assert.Equal(21, images);
        }
        output.WriteLine($"images {images}, configurations {configs}, result lines {lines}");
    }
}
