// Differential test for textord/topitch (compute_fixed_pitch and everything it calls), textord/pithsync
// (check_pitch_sync2, check_pitch_sync3, FPCUTPT) and textord/pitsync1 (check_pitch_sync, FPSEGPT,
// make_illegal_segment) against the real upstream code (tests/native/topitch/harness.cpp).
//
// The native harness runs the real TextordPage (find_components, make_rows or make_single_row, the
// baselines) on every page and writes the state of the TO_BLOCKs just BEFORE the real
// compute_fixed_pitch to states/<name>.txt: every TO_ROW with its blobs and outlines, the text flow
// of the blobs and the baseline spline. This test rebuilds identical TO_ROWs from the state (the hash
// of every blob is checked), so it does not depend on the ports of makerow and baselinedetect, and
// then repeats every scenario of the harness on the port: compute_fixed_pitch under many parameter
// sets (the decisions of the blocks and rows, the character cells, the repeated char words and the
// blobs that are left), and direct calls of compute_pitch_sd, tune_row_pitch, tune_row_pitch2,
// check_pitch_sync, check_pitch_sync2 and check_pitch_sync3 on the rows, with the cut points bit by
// bit. Every scenario must write the identical lines (sections "S name count hash" with the lines; a
// long section is shortened to its first 12 and last 4 lines, the hash covers all of them). The
// scenario code is mirrored from the harness: keep both files in step.
//
// The pages are the synthetic ones of the harness (proportional and monospaced), the binarized pages
// and blocks of the corpus and pages with a monospaced font (DejaVu Sans Mono) rendered by
// tests/native/topitch/make_mono_pages.py.
//
// TESS_TOPITCH_EXPECTED names the harness output, TESS_TOPITCH_REFERENCE the directory with the
// states. In CI a missing reference is a failure; locally the test is skipped.
// TESS_TOPITCH_FULL=1 (together with the harness variable TOPITCH_FULL) writes every line of every
// section, for debugging a mismatch.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using Xunit;
using Xunit.Abstractions;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using FPSEGPT_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.Textord.FPSEGPT>.Iterator;
using FPSEGPT_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.Textord.FPSEGPT>;
using ICOORDELT_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>.Iterator;
using ICOORDELT_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>;
using TO_BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>.Iterator;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;
using TO_ROW_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>.Iterator;
using WERD_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.WERD>.Iterator;

namespace Tesseract.Tests.Textord;

public sealed class TopPitchDifferentialTests
{
    private const ulong kBasis = 14695981039346656037UL;

    private readonly ITestOutputHelper output;

    public TopPitchDifferentialTests(ITestOutputHelper output)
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
        internal int Flow;
        internal int RepSet;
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
        internal int NumRep;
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
                Flow = PI(t[7]),
                RepSet = PI(t[8]),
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
                NumRep = PI(t[23]),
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

        internal float Gradient;
        internal bool TestingOn;

        internal List<SBlock> Read()
        {
            string[] gr = Next("GR");
            Gradient = PF(gr[1]);
            TestingOn = gr[2] == "1";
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
        b.set_flow((BlobTextFlowType)s.Flow);
        b.set_repeated_set(s.RepSet);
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
        r.set_num_repeated_sets(s.NumRep);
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


    // ---- a fresh engine of the port with parameters ------------------------------------------------

    private sealed class Engine
    {
        internal readonly LstmParams Params = new LstmParams();
        internal readonly TopPitch Pitch;
        internal readonly PithSync Sync;
        internal readonly PitSync1 Sync1;

        internal Engine()
        {
            Pitch = new TopPitch(Params.GlobalParams);
            Sync = new PithSync(Params.GlobalParams);
            Sync1 = new PitSync1(Params.GlobalParams);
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

        internal double ProjectionScale =>
            ParamsLookup.FindDouble(Params.GlobalParams, "textord_projection_scale").Value;
    }

    private static readonly (string Name, string Value, string Def)[] NoSettings =
        Array.Empty<(string, string, string)>();

    // ---- lists of the objects ------------------------------------------------------------------------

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

    // ---- dumps of the results ----------------------------------------------------------------------------

    private static string D(double d) => Hex64(DBits(d));

    private static string CellsText(ICOORDELT_LIST cells)
    {
        StringBuilder s = new StringBuilder();
        ICOORDELT_IT it = new ICOORDELT_IT(cells);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            if (s.Length > 0)
            {
                s.Append(',');
            }
            s.Append(N(it.Data().x())).Append(':').Append(N(it.Data().y()));
        }
        return s.Length == 0 ? "-" : s.ToString();
    }

    private static string SegsText(FPSEGPT_LIST segs)
    {
        StringBuilder s = new StringBuilder();
        FPSEGPT_IT it = new FPSEGPT_IT(segs);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            FPSEGPT p = it.Data();
            s.Append(' ').Append(N(p.position())).Append(',').Append(B(p.faked)).Append(',')
                .Append(N(p.fake_count)).Append(',').Append(N(p.cheap_cuts())).Append(',')
                .Append(D(p.cost_function())).Append(',').Append(D(p.sum())).Append(',').Append(D(p.squares()));
        }
        return s.Length == 0 ? " -" : s.ToString();
    }

    private static ulong BoxesHash(TO_ROW r)
    {
        ulong h = kBasis;
        foreach (BLOBNBOX b in BoxesOf(r))
        {
            TBOX bb = b.bounding_box();
            Mix(ref h, bb.left());
            Mix(ref h, bb.bottom());
            Mix(ref h, bb.right());
            Mix(ref h, bb.top());
            Mix(ref h, b.joined_to_prev() ? 1 : 0);
            Mix(ref h, b.repeated_set());
        }
        return h;
    }

    // The decisions of the blocks and rows after compute_fixed_pitch.
    private static void ResultLines(List<string> l, TO_BLOCK_LIST blks)
    {
        List<TO_BLOCK> tbs = BlocksOf(blks);
        for (int bi = 0; bi < tbs.Count; ++bi)
        {
            TO_BLOCK t = tbs[bi];
            l.Add("K " + N(bi) + " " + N((int)t.pitch_decision) + " " + F(t.fixed_pitch) + " " + F(t.kern_size) +
                  " " + F(t.space_size) + " " + N(t.min_space) + " " + N(t.max_nonspace) + " " + F(t.pr_space) +
                  " " + F(t.pr_nonsp));
            List<TO_ROW> rows = RowsOf(t);
            for (int ri = 0; ri < rows.Count; ++ri)
            {
                TO_ROW r = rows[ri];
                string id = N(bi) + " " + N(ri);
                l.Add("R " + id + " " + N((int)r.pitch_decision) + " " + F(r.fixed_pitch) + " " + F(r.fp_space) +
                      " " + F(r.fp_nonsp) + " " + F(r.pr_space) + " " + F(r.pr_nonsp) + " " + F(r.kern_size) + " " +
                      F(r.space_size) + " " + N(r.min_space) + " " + N(r.max_nonspace) + " " +
                      N(r.space_threshold) + " " + B(r.used_dm_model) + " " + N(r.projection_left) + " " +
                      N(r.projection_right) + " " + N(r.projection.get_total()) + " " + N(r.rep_words.Length()) +
                      " " + B(r.rep_chars_marked()) + " " + N(r.num_repeated_sets()) + " " +
                      N(r.blob_list().Length()) + " " + N(r.char_cells.Length()) + " " + Hex64(BoxesHash(r)));
                if (!r.char_cells.Empty())
                {
                    l.Add("CE " + id + " " + CellsText(r.char_cells));
                }
                WERD_IT wit = new WERD_IT(r.rep_words);
                for (wit.MarkCyclePt(); !wit.CycledList(); wit.Forward())
                {
                    l.Add("RW " + id + " " + WordLine(wit.Data()));
                }
            }
        }
    }

    // ---- the scenarios -----------------------------------------------------------------------------------

    private sealed class Scenario
    {
        internal readonly string Name;
        internal readonly (string Name, string Value, string Def)[] Settings;
        internal readonly bool Fuzz;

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
    }

    // Mirrors kFuzz of the harness: the parameters of the random scenarios and the values they take.
    private static readonly (string Name, string[] Values)[] FuzzParams =
    {
        ("pitsync_linear_version", new[] { "0", "1", "2", "3", "4", "5", "6", "7" }),
        ("textord_fast_pitch_test", new[] { "0", "1" }),
        ("textord_blockndoc_fixed", new[] { "0", "1" }),
        ("textord_pitch_scalebigwords", new[] { "0", "1" }),
        ("textord_pitch_range", new[] { "1", "2", "3", "5" }),
        ("textord_projection_scale", new[] { "0.05", "0.2", "0.6" }),
        ("textord_balance_factor", new[] { "0", "0.5", "1", "2" }),
        ("words_default_fixed_limit", new[] { "0.1", "0.3", "0.6" }),
        ("words_default_fixed_space", new[] { "0.5", "0.75", "1" }),
        ("textord_words_pitchsd_threshold", new[] { "0.1", "0.2", "0.5" }),
        ("textord_words_def_fixed", new[] { "0.01", "0.016", "0.05" }),
        ("textord_words_def_prop", new[] { "0.05", "0.09", "0.3" }),
        ("textord_fpiqr_ratio", new[] { "1", "1.5", "3" }),
        ("textord_max_pitch_iqr", new[] { "0.1", "0.2", "0.8" }),
        ("textord_words_veto_power", new[] { "1", "5", "10" }),
        ("textord_pitch_rowsimilarity", new[] { "0.05", "0.08", "0.3" }),
        ("pitsync_joined_edge", new[] { "0.5", "0.75", "1" }),
        ("textord_dotmatrix_gap", new[] { "1", "3", "8" }),
        ("textord_words_maxspace", new[] { "1.5", "3.5", "6" }),
        ("textord_wordstats_smooth_factor", new[] { "0.05", "0.1", "0.3" }),
        ("textord_min_xheight", new[] { "2", "10", "20" }),
        ("words_initial_lower", new[] { "0.25", "0.5", "0.8" }),
        ("words_initial_upper", new[] { "0.6", "1", "1.5" }),
        ("textord_words_min_minspace", new[] { "0.2", "0.5", "0.9" }),
        ("textord_words_default_maxspace", new[] { "1.5", "3.5", "6" }),
    };

    // 4 to 10 random parameters of FuzzParams.
    private static (string Name, string Value, string Def)[] FuzzSettings(ref Rng g)
    {
        List<(string, string, string)> s = new List<(string, string, string)>();
        int k = g.Range(4, 10);
        for (int i = 0; i < k; ++i)
        {
            int p = g.Ri(FuzzParams.Length);
            int v = g.Ri(FuzzParams[p].Values.Length);
            s.Add((FuzzParams[p].Name, FuzzParams[p].Values[v], ""));
        }
        return s.ToArray();
    }

    private static readonly Scenario[] PitchScenarios =
    {
        new("base"),
        new("v0", ("pitsync_linear_version", "0", "6")),
        new("v1", ("pitsync_linear_version", "1", "6")),
        new("v2", ("pitsync_linear_version", "2", "6")),
        new("v3", ("pitsync_linear_version", "3", "6")),
        new("v4", ("pitsync_linear_version", "4", "6")),
        new("v5", ("pitsync_linear_version", "5", "6")),
        new("v7", ("pitsync_linear_version", "7", "6")),
        new("fast", ("textord_fast_pitch_test", "1", "0")),
        new("fast5", ("textord_fast_pitch_test", "1", "0"), ("pitsync_linear_version", "5", "6")),
        new("fast1", ("textord_fast_pitch_test", "1", "0"), ("pitsync_linear_version", "1", "6")),
        new("fast0", ("textord_fast_pitch_test", "1", "0"), ("pitsync_linear_version", "0", "6")),
        new("doc", ("textord_blockndoc_fixed", "1", "0")),
        new("doc_fast", ("textord_blockndoc_fixed", "1", "0"), ("textord_fast_pitch_test", "1", "0")),
        new("doc_v1", ("textord_blockndoc_fixed", "1", "0"), ("pitsync_linear_version", "1", "6")),
        new("scale", ("textord_pitch_scalebigwords", "1", "0"), ("pitsync_linear_version", "0", "6")),
        new("scale5", ("textord_pitch_scalebigwords", "1", "0"), ("pitsync_linear_version", "5", "6")),
        new("bal0", ("textord_balance_factor", "0", "1")),
        new("bal2", ("textord_balance_factor", "2", "1"), ("pitsync_linear_version", "1", "6")),
        new("range1", ("textord_pitch_range", "1", "2"), ("pitsync_linear_version", "1", "6")),
        new("range5", ("textord_pitch_range", "5", "2"), ("pitsync_linear_version", "5", "6")),
        new("allprop", ("textord_all_prop", "1", "0")),
        new("fuzz0", true),
        new("fuzz1", true),
        new("fuzz2", true),
        new("fuzz3", true),
        new("fuzz4", true),
        new("fuzz5", true),
        new("fuzz6", true),
        new("fuzz7", true),
    };

    // ---- the direct calls --------------------------------------------------------------------------------------

    private readonly record struct Combo(string Version, string Fast);

    // Rows with blobs and a positive x-height, at most `limit` of every block.
    private static List<((int Block, int Row) Id, TO_ROW Row)> UsableRows(List<TO_BLOCK> tbs, int limit)
    {
        List<((int Block, int Row) Id, TO_ROW Row)> v = new List<((int Block, int Row) Id, TO_ROW Row)>();
        for (int bi = 0; bi < tbs.Count; ++bi)
        {
            List<TO_ROW> rows = RowsOf(tbs[bi]);
            int taken = 0;
            for (int ri = 0; ri < rows.Count && taken < limit; ++ri)
            {
                TO_ROW r = rows[ri];
                if (r.xheight > 0 && !r.blob_list().Empty() && r.projection.get_total() > 0)
                {
                    v.Add(((bi, ri), r));
                    ++taken;
                }
            }
        }
        return v;
    }

    private static string RowId((int Block, int Row) id) => N(id.Block) + " " + N(id.Row);

    private static void SetCombo(Engine e, string version, string fast)
    {
        e.Set(new (string, string, string)[] { ("pitsync_linear_version", version, ""),
                                                ("textord_fast_pitch_test", fast, "") }, true);
    }

    // The three pitches tried on a row.
    private static float[] RowPitches(TO_ROW row)
    {
        float xh = row.xheight;
        return new[] { row.fixed_pitch > 0 ? row.fixed_pitch : xh * 0.7f, xh * 0.5f + 1.0f, xh + 3.0f };
    }

    // compute_pitch_sd, tune_row_pitch and tune_row_pitch2 on every row.
    private static void DirectTune(List<string> l, Engine e, List<TO_BLOCK> tbs)
    {
        Combo[] combos =
        {
            new("6", "0"), new("5", "0"), new("4", "0"), new("3", "0"), new("2", "0"), new("1", "0"),
            new("0", "0"), new("7", "0"), new("6", "1"), new("5", "1"), new("1", "1"),
        };
        Combo[] tuneCombos = { new("6", "0"), new("5", "0"), new("1", "0"), new("0", "0"), new("6", "1"), new("1", "1") };
        Combo[] tune2Combos = { new("6", "0"), new("1", "0"), new("5", "1") };
        foreach (((int Block, int Row) Id, TO_ROW Row) entry in UsableRows(tbs, 6))
        {
            TO_ROW row = entry.Row;
            string id = RowId(entry.Id);
            float[] pitches = RowPitches(row);
            for (int pi = 0; pi < 3; ++pi)
            {
                float p = pitches[pi];
                float space = p * 0.6f;
                foreach (Combo c in combos)
                {
                    SetCombo(e, c.Version, c.Fast);
                    float spSd = 0.0f;
                    short mc = 0;
                    ICOORDELT_LIST cells = new ICOORDELT_LIST();
                    float sd = e.Pitch.compute_pitch_sd(row, row.projection, row.projection_left,
                        row.projection_right, space, p, ref spSd, ref mc, cells, false);
                    l.Add("CPS " + id + " " + N(pi) + " " + c.Version + c.Fast + " " + F(sd) + " " + F(spSd) + " " +
                          N(mc) + " " + CellsText(cells));
                    cells.Clear();
                }
                foreach (Combo c in tuneCombos)
                {
                    SetCombo(e, c.Version, c.Fast);
                    float ip = p;
                    float spSd = 0.0f;
                    short mc = 0;
                    ICOORDELT_LIST cells = new ICOORDELT_LIST();
                    float sd = e.Pitch.tune_row_pitch(row, row.projection, row.projection_left,
                        row.projection_right, space, ref ip, ref spSd, ref mc, cells, false);
                    l.Add("TRP " + id + " " + N(pi) + " " + c.Version + c.Fast + " " + F(sd) + " " + F(ip) + " " +
                          F(spSd) + " " + N(mc) + " " + CellsText(cells));
                    cells.Clear();
                }
                foreach (Combo c in tune2Combos)
                {
                    SetCombo(e, c.Version, c.Fast);
                    float ip = p;
                    float spSd = 0.0f;
                    short mc = 0;
                    ICOORDELT_LIST cells = new ICOORDELT_LIST();
                    float sd = e.Pitch.tune_row_pitch2(row, row.projection, row.projection_left,
                        row.projection_right, space, ref ip, ref spSd, ref mc, cells, false);
                    l.Add("TP2 " + id + " " + N(pi) + " " + c.Version + c.Fast + " " + F(sd) + " " + F(ip) + " " +
                          F(spSd) + " " + N(mc) + " " + CellsText(cells));
                    cells.Clear();
                }
            }
        }
    }

    // check_pitch_sync, check_pitch_sync2 and check_pitch_sync3 on the whole blob list of the rows.
    private static void DirectSync(List<string> l, Engine e, List<TO_BLOCK> tbs)
    {
        Combo[] sync2Combos = { new("1", "0"), new("6", "0"), new("6", "1") };
        foreach (((int Block, int Row) Id, TO_ROW Row) entry in UsableRows(tbs, 4))
        {
            TO_ROW row = entry.Row;
            string id = RowId(entry.Id);
            float[] pitches = RowPitches(row);
            short count = (short)row.blob_list().Length();
            float scale = (float)(row.xheight * e.ProjectionScale);
            for (int pi = 0; pi < 3; ++pi)
            {
                short p = (short)pitches[pi];
                foreach (short err in new short[] { 2, 1, 3 })
                {
                    BLOBNBOX_IT it = new BLOBNBOX_IT(row.blob_list());
                    {
                        FPSEGPT_LIST segs = new FPSEGPT_LIST();
                        double s = e.Sync1.check_pitch_sync(it, count, p, err, row.projection, segs);
                        l.Add("SY1 " + id + " " + N(p) + " " + N(err) + " " + D(s) + SegsText(segs));
                    }
                    foreach (Combo c in sync2Combos)
                    {
                        SetCombo(e, c.Version, c.Fast);
                        for (int range = 0; range < 3; ++range)
                        {
                            short start = (short)(range == 0 ? 0 : (range == 1 ? 2 : 7));
                            short end = (short)(range == 0 ? 0 : (range == 1 ? 3 : 1));
                            FPSEGPT_LIST segs = new FPSEGPT_LIST();
                            double s = e.Sync.check_pitch_sync2(it, count, p, err, row.projection,
                                row.projection_left, row.projection_right, scale, out short occ, segs, start, end);
                            l.Add("SY2 " + id + " " + N(p) + " " + N(err) + " " + c.Version + c.Fast + " " +
                                  N(start) + " " + N(end) + " " + D(s) + " " + N(occ) + SegsText(segs));
                        }
                    }
                    foreach (short zero in new short[] { 0, 1 })
                    {
                        for (short fast = 0; fast < 2; ++fast)
                        {
                            SetCombo(e, "6", fast != 0 ? "1" : "0");
                            FPSEGPT_LIST segs = new FPSEGPT_LIST();
                            double s = e.Sync.check_pitch_sync3(row.projection_left, row.projection_right, zero, p,
                                err, row.projection, scale, out short occ, segs, (short)(fast != 0 ? 3 : 0),
                                (short)(fast != 0 ? 4 : 0));
                            l.Add("SY3 " + id + " " + N(p) + " " + N(err) + " " + N(zero) + " " + N(fast) + " " +
                                  D(s) + " " + N(occ) + SegsText(segs));
                        }
                    }
                    SetCombo(e, "6", "0");
                }
            }
        }
    }

    // ---- standalone rows ----------------------------------------------------------------------------------------

    // The native harness runs every call in a child process: an ASSERT_HOST ends it and the result is
    // "ASSERT". The port throws a TessErrorException for the same assert.
    private static string Guarded(Func<string> fn)
    {
        try
        {
            return fn();
        }
        catch (TessErrorException)
        {
            return "ASSERT";
        }
    }

    // A blob that is a filled rectangle: the outline walks right, up, left and down.
    private static C_BLOB MakeRectBlob(int left, int bottom, int right, int top)
    {
        List<DIR128> steps = new List<DIR128>();
        for (int x = left; x < right; ++x)
        {
            steps.Add(new DIR128((short)(2 << (7 - 2))));
        }
        for (int y = bottom; y < top; ++y)
        {
            steps.Add(new DIR128((short)(3 << (7 - 2))));
        }
        for (int x = right; x > left; --x)
        {
            steps.Add(new DIR128((short)(0 << (7 - 2))));
        }
        for (int y = top; y > bottom; --y)
        {
            steps.Add(new DIR128((short)(1 << (7 - 2))));
        }
        C_BLOB blob = new C_BLOB();
        C_OUTLINE_IT it = new C_OUTLINE_IT(blob.out_list());
        it.AddToEnd(new C_OUTLINE(new ICOORD((short)left, (short)bottom), steps.ToArray(), (short)steps.Count));
        return blob;
    }

    // Mirrors run_standalone of the harness.
    private static List<string> RunStandalone()
    {
        List<string> l = new List<string>();
        Engine e = new Engine();
        int[] pitches = { 3, 4, 5, 7, 10, 14, 20, 30 };
        int[] errors = { 0, 1, 2, 3, 5 };
        for (int k = 0; k < 40; ++k)
        {
            Rng g = MakeRng(777, 50, k);
            TO_ROW row = new TO_ROW();
            row.xheight = 10.0f;
            row.set_limits(0.0f, 12.0f);
            BLOBNBOX_IT blobIt = new BLOBNBOX_IT(row.blob_list());
            int n = g.Range(2, 12);
            int x = g.Range(0, 10);
            for (int i = 0; i < n; ++i)
            {
                int left = i == 0 ? x : x + g.Range(0, 24);
                int w = g.Range(2, 40);
                int h = g.Range(6, 14);
                blobIt.AddToEnd(new BLOBNBOX(MakeRectBlob(left, 0, left + w, h)));
                x = left + w;
            }
            row.compute_vertical_projection();
            foreach (int pitch in pitches)
            {
                foreach (int err in errors)
                {
                    string id = N(k) + " " + N(pitch) + " " + N(err);
                    l.Add("A " + id + " " + Guarded(() =>
                    {
                        BLOBNBOX_IT it = new BLOBNBOX_IT(row.blob_list());
                        FPSEGPT_LIST segs = new FPSEGPT_LIST();
                        double s = e.Sync1.check_pitch_sync(it, (short)n, (short)pitch, (short)err, row.projection, segs);
                        return D(s) + SegsText(segs);
                    }));
                    foreach (int version in new[] { 1, 6 })
                    {
                        string v = N(version);
                        l.Add("B " + id + " " + v + " " + Guarded(() =>
                        {
                            SetCombo(e, v, "0");
                            BLOBNBOX_IT it = new BLOBNBOX_IT(row.blob_list());
                            FPSEGPT_LIST segs = new FPSEGPT_LIST();
                            double s = e.Sync.check_pitch_sync2(it, (short)n, (short)pitch, (short)err,
                                row.projection, row.projection_left, row.projection_right, 2.0f, out short occ,
                                segs, 0, 0);
                            return D(s) + " " + N(occ) + SegsText(segs);
                        }));
                    }
                    l.Add("C " + id + " " + Guarded(() =>
                    {
                        FPSEGPT_LIST segs = new FPSEGPT_LIST();
                        double s = e.Sync.check_pitch_sync3(row.projection_left, row.projection_right, 0,
                            (short)pitch, (short)err, row.projection, 2.0f, out short occ, segs, 0, 0);
                        return D(s) + " " + N(occ) + SegsText(segs);
                    }));
                }
            }
        }
        List<string> output = new List<string>();
        Emit(output, "standalone", l);
        return output;
    }

    // ---- a configuration of one page ---------------------------------------------------------------------------

    private static readonly (string Name, (string Name, string Value, string Def)[] Pre)[] Configs =
    {
        ("c1", NoSettings),
        ("c2", NoSettings),
        ("c3", new[] { ("textord_all_prop", "1", "0") }),
        ("c4", NoSettings),
        ("r1", NoSettings),
        ("r2", NoSettings),
        ("r3", NoSettings),
    };

    private static List<string> ReadStateLines(string path)
    {
        Assert.True(File.Exists(path), "Missing state " + path);
        return new List<string>(File.ReadAllLines(path));
    }

    private static List<string> RunConfig(string states, string key, int cfgIndex, int configIndex, ulong seed)
    {
        string cfg = Configs[cfgIndex].Name;
        List<string> output = new List<string>();
        output.Add("C " + cfg);
        string name = key + "." + cfg;
        List<string> stateLines = ReadStateLines(Path.Combine(states, name + ".txt"));
        output.Add("STATE " + name + " " + N(stateLines.Count) + " " + Hex64(HashLines(stateLines)));
        StateReader reader = new StateReader(stateLines.ToArray());
        List<SBlock> state = reader.Read();
        float gradient = reader.Gradient;
        bool testingOn = reader.TestingOn;
        int scn = 0;
        foreach (Scenario s in PitchScenarios)
        {
            int idx = scn++;
            Engine e = new Engine();
            Rng g = MakeRng(seed, configIndex, idx);
            e.Set(Configs[cfgIndex].Pre, true);
            e.Set(s.Fuzz ? FuzzSettings(ref g) : s.Settings, true);
            TO_BLOCK_LIST blocks = BuildBlocks(state);
            e.Pitch.compute_fixed_pitch(new ICOORD(0, 0), blocks, gradient, testingOn);
            List<string> l = new List<string>();
            ResultLines(l, blocks);
            Emit(output, "pitch." + s.Name, l);
        }
        for (int d = 0; d < 2; ++d)
        {
            Engine e = new Engine();
            e.Set(Configs[cfgIndex].Pre, true);
            TO_BLOCK_LIST blocks = BuildBlocks(state);
            e.Pitch.compute_fixed_pitch(new ICOORD(0, 0), blocks, gradient, testingOn);
            List<string> l = new List<string>();
            if (d == 0)
            {
                DirectTune(l, e, BlocksOf(blocks));
                Emit(output, "d_tune", l);
            }
            else
            {
                DirectSync(l, e, BlocksOf(blocks));
                Emit(output, "d_sync", l);
            }
        }
        return output;
    }

    // ---- driver ----------------------------------------------------------------------------------------------------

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
    public void TopPitchMatchesNative()
    {
        string? expectedPath = Env("TESS_TOPITCH_EXPECTED");
        string? reference = Env("TESS_TOPITCH_REFERENCE");
        if (expectedPath == null || reference == null)
        {
            Assert.False(IsCi(), "TESS_TOPITCH_EXPECTED and TESS_TOPITCH_REFERENCE must be set in CI.");
            return;
        }
        Assert.True(File.Exists(expectedPath), $"Missing topitch reference: {expectedPath}");
        full = Env("TESS_TOPITCH_FULL") != null;
        string states = Path.Combine(reference, "states");
        string? only = Env("TESS_TOPITCH_ONLY");

        string[] expected = File.ReadAllLines(expectedPath);
        int pos = 0;
        Compare(new List<string> { "TESS_TOPITCH_REFERENCE 2" }, expected, ref pos, "header");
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
                bool small = (long)w * h <= 1500000;
                for (int c = 0; c < Configs.Length; ++c)
                {
                    if (c >= 3 && !small)
                    {
                        break;
                    }
                    List<string> actual = RunConfig(states, key, c, c, seed);
                    lines += actual.Count;
                    Compare(actual, expected, ref pos, key + "." + Configs[c].Name);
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
        if (only == null)
        {
            Assert.True(images >= 9, $"Only {images} images in the reference.");
        }
        if (IsCi())
        {
            // 9 synthetic pages, 7 pages and 8 blocks of the corpus (thresholding method 0) and
            // 5 pages with a monospaced font.
            Assert.Equal(29, images);
        }
        output.WriteLine($"images {images}, configurations {configs}, result lines {lines}");
    }
}
