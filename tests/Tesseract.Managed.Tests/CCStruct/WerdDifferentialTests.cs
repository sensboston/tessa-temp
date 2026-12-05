// Differential test for blobs, words, rows, blocks and paragraphs (C_BLOB, WERD, ROW, BLOCK, PARA,
// ParagraphModel, QSPLINE) against the real upstream stepblob.cpp, werd.cpp, ocrrow.cpp,
// ocrblock.cpp, ocrpara.cpp and quspline.cpp (tests/native/werd/harness.cpp).
//
// The harness reads synthetic page images (written by the harness itself) and the binarized corpus
// pages, runs block_edges over the whole image and builds blobs, words, rows and blocks from the
// outlines with an LCG, applies every operation of the ported files and dumps the structures after
// each operation (sections "S name count hash" with the lines; a long section is shortened to its
// first 12 and last 4 lines, the hash covers all of them). This test repeats every step on the port
// and must write the identical lines. The scenario code is mirrored from the harness: keep both
// files in step.
//
// TESS_WERD_EXPECTED names the harness output, TESS_WERD_REFERENCE the directory with the
// synthetic images, TESS_BINARIZE_REFERENCE the binarized corpus pages. In CI a missing reference
// is a failure; locally the test is skipped. TESS_WERD_FULL=1 (together with the harness variable
// WERD_FULL) writes every line of every section, for debugging a mismatch.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using Xunit.Abstractions;
using BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>.Iterator;
using BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using C_OUTLINE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>;
using ICOORDELT_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>.Iterator;
using ICOORDELT_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>;
using PARA_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.PARA>.Iterator;
using ROW_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ROW>.Iterator;
using ROW_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ROW>;
using WERD_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.WERD>.Iterator;

namespace Tesseract.Tests.CCStruct;

public sealed class WerdDifferentialTests
{
    private const ulong kBasis = 14695981039346656037UL;
    private const int kMaxRenderArea = 40000;
    private const int kMaxRotateSteps = 3000;

    private readonly ITestOutputHelper output;

    public WerdDifferentialTests(ITestOutputHelper output)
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

    private static uint FBits(float f) => BitConverter.SingleToUInt32Bits(f);

    private static ulong DBits(double d) => BitConverter.DoubleToUInt64Bits(d);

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

    private static ulong HashStr(string s)
    {
        ulong h = kBasis;
        foreach (char c in s)
        {
            Mix(ref h, (byte)c);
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

    private static int CountOutlines(C_OUTLINE_LIST list)
    {
        int n = 0;
        C_OUTLINE_IT it = new C_OUTLINE_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            ++n;
            n += CountOutlines(it.Data().child());
        }
        return n;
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

    private static ulong PixHash(Pix pix)
    {
        ulong h = kBasis;
        int w = pix.Width;
        int hh = pix.Height;
        Mix(ref h, w);
        Mix(ref h, hh);
        for (int y = 0; y < hh; ++y)
        {
            for (int x = 0; x < w; ++x)
            {
                pix.GetPixel(x, y, out uint v);
                Mix(ref h, v);
            }
        }
        return h;
    }

    private static string BlobLine(C_BLOB blob)
    {
        StringBuilder s = new StringBuilder();
        TBOX b = blob.bounding_box();
        int top = 0;
        string flags = "";
        C_OUTLINE_IT it = new C_OUTLINE_IT(blob.out_list());
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            ++top;
            if (flags.Length < 8)
            {
                flags += it.Data().flag(C_OUTLINE_FLAGS.COUT_INVERSE) ? '1' : '0';
            }
        }
        s.Append("B ").Append(BoxText(b)).Append(' ').Append(N(blob.area())).Append(' ')
            .Append(N(blob.perimeter())).Append(' ').Append(N(blob.outer_area())).Append(' ')
            .Append(N(blob.count_transitions(1))).Append(' ').Append(N(blob.count_transitions(3)))
            .Append(' ').Append(N(top)).Append(' ').Append(N(CountOutlines(blob.out_list()))).Append(' ')
            .Append(flags).Append(' ').Append(N(blob.EstimateBaselinePosition())).Append(' ')
            .Append(Hex64(BlobHash(blob)));
        return s.ToString();
    }

    private static List<string> BlobLines(C_BLOB_LIST list)
    {
        List<string> lines = new List<string>();
        C_BLOB_IT it = new C_BLOB_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            lines.Add(BlobLine(it.Data()));
        }
        return lines;
    }

    private static ulong BlobListHash(C_BLOB_LIST list)
    {
        ulong h = kBasis;
        C_BLOB_IT it = new C_BLOB_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            Mix(ref h, (long)BlobHash(it.Data()));
        }
        return h;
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

    // ---- words ----------------------------------------------------------------------------------

    private static string WordLine(WERD w)
    {
        StringBuilder s = new StringBuilder();
        ulong hc = kBasis;
        ulong hr = kBasis;
        C_BLOB_IT it = new C_BLOB_IT(w.cblob_list());
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            Mix(ref hc, (long)BlobHash(it.Data()));
        }
        C_BLOB_IT rit = new C_BLOB_IT(w.rej_cblob_list());
        for (rit.MarkCyclePt(); !rit.CycledList(); rit.Forward())
        {
            Mix(ref hr, (long)BlobHash(rit.Data()));
        }
        // std::bitset<16>::to_ulong of the flags and the display flags.
        ulong flags = 0;
        foreach (WERD_FLAGS f in Enum.GetValues<WERD_FLAGS>())
        {
            if (w.flag(f))
            {
                flags |= 1UL << (int)f;
            }
        }
        ulong disp = 0;
        for (int i = 0; i < 16; ++i)
        {
            if (w.display_flag((byte)i))
            {
                disp |= 1UL << i;
            }
        }
        s.Append("W ").Append(N(w.space())).Append(' ').Append(N((long)flags)).Append(' ')
            .Append(N((long)disp)).Append(' ').Append(N(w.script_id())).Append(" [").Append(w.text())
            .Append("] ").Append(BoxText(w.bounding_box())).Append(' ')
            .Append(BoxText(w.true_bounding_box())).Append(' ')
            .Append(BoxText(w.restricted_bounding_box(false, false))).Append(' ')
            .Append(BoxText(w.restricted_bounding_box(false, true))).Append(' ')
            .Append(BoxText(w.restricted_bounding_box(true, false))).Append(' ')
            .Append(N(w.cblob_list().Length())).Append(' ').Append(N(w.rej_cblob_list().Length()))
            .Append(' ').Append(Hex64(hc)).Append(' ').Append(Hex64(hr));
        return s.ToString();
    }

    private static ulong WordHash(WERD w)
    {
        return HashStr(WordLine(w));
    }

    private static List<string> WordLines(List<WERD> words)
    {
        List<string> lines = new List<string>();
        foreach (WERD w in words)
        {
            lines.Add(WordLine(w));
        }
        return lines;
    }

    private static WERD CopyWord(WERD w)
    {
        WERD c = new WERD();
        c.operator_assign(w);
        return c;
    }

    // ---- rows -----------------------------------------------------------------------------------

    private static string SplineText(QSPLINE q)
    {
        StringBuilder s = new StringBuilder();
        s.Append(N(q.segments));
        for (int i = 0; i <= q.segments; ++i)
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
        ulong hw = kBasis;
        WERD_IT it = new WERD_IT(r.word_list());
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            Mix(ref hw, (long)WordHash(it.Data()));
        }
        s.Append("R ").Append(N(r.kern())).Append(' ').Append(N(r.space())).Append(' ')
            .Append(BoxText(b)).Append(' ').Append(Hex32(FBits(r.x_height()))).Append(' ')
            .Append(Hex32(FBits(r.ascenders()))).Append(' ').Append(Hex32(FBits(r.descenders())))
            .Append(' ').Append(Hex32(FBits(r.body_size()))).Append(' ').Append(N(r.lmargin()))
            .Append(' ').Append(N(r.rmargin())).Append(' ').Append(r.has_drop_cap() ? 1 : 0)
            .Append(' ').Append(r.para() != null ? 1 : 0).Append(' ')
            .Append(Hex32(FBits(r.base_line(b.left())))).Append(' ')
            .Append(Hex32(FBits(r.base_line(b.right())))).Append(' ')
            .Append(Hex32(FBits(r.base_line(b.x_middle())))).Append(' ')
            .Append(BoxText(r.restricted_bounding_box(false, false))).Append(' ')
            .Append(BoxText(r.restricted_bounding_box(true, true))).Append(' ')
            .Append(N(r.word_list().Length())).Append(' ').Append(Hex64(hw)).Append(' ')
            .Append(SplineText(r.baseline));
        return s.ToString();
    }

    private static List<string> RowLines(ROW_LIST rows)
    {
        List<string> lines = new List<string>();
        ROW_IT it = new ROW_IT(rows);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            lines.Add(RowLine(it.Data()));
        }
        return lines;
    }

    // ---- blocks ---------------------------------------------------------------------------------

    private static string IcoordeltText(ICOORDELT_LIST list)
    {
        StringBuilder s = new StringBuilder();
        s.Append(N(list.Length()));
        ICOORDELT_IT it = new ICOORDELT_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            s.Append(' ').Append(N(it.Data().x())).Append(',').Append(N(it.Data().y()));
        }
        return s.ToString();
    }

    private static string BlockLine(BLOCK b)
    {
        StringBuilder s = new StringBuilder();
        ulong hr = HashLines(RowLines(b.row_list()));
        s.Append("K [").Append(b.name()).Append("] ").Append(b.prop() ? 1 : 0).Append(' ')
            .Append(N(b.kern())).Append(' ').Append(N(b.space())).Append(' ')
            .Append(N(b.fixed_pitch())).Append(' ').Append(N(b.font())).Append(' ')
            .Append(N(b.x_height())).Append(' ').Append(Hex32(FBits(b.cell_over_xheight()))).Append(' ')
            .Append(b.right_to_left() ? 1 : 0).Append(' ').Append(BoxText(b.pdblk.bounding_box()))
            .Append(" L ").Append(IcoordeltText(b.pdblk.leftside)).Append(" R ")
            .Append(IcoordeltText(b.pdblk.rightside)).Append(" P ");
        POLY_BLOCK? poly = b.pdblk.poly_block();
        if (poly == null)
        {
            s.Append('-');
        }
        else
        {
            s.Append(N((int)poly.isA())).Append(' ').Append(BoxText(poly.bounding_box())).Append(' ')
                .Append(IcoordeltText(poly.points()));
        }
        s.Append(" rot ").Append(FcText(b.re_rotation())).Append(' ').Append(FcText(b.classify_rotation()))
            .Append(' ').Append(FcText(b.skew())).Append(" med ").Append(N(b.median_size().x()))
            .Append(',').Append(N(b.median_size().y())).Append(" n ").Append(N(b.row_list().Length()))
            .Append(' ').Append(N(b.para_list().Length())).Append(' ').Append(N(b.blob_list().Length()))
            .Append(' ').Append(N(b.reject_blobs().Length())).Append(' ').Append(Hex64(hr))
            .Append(" tb ").Append(BoxText(b.restricted_bounding_box(false, false))).Append(' ')
            .Append(BoxText(b.restricted_bounding_box(true, true)));
        return s.ToString();
    }

    // ---- the scenario of one image ----------------------------------------------------------------

    private static readonly FCOORD[] kRotations =
    {
        new FCOORD(0.0f, 1.0f), new FCOORD(-1.0f, 0.0f), new FCOORD(0.0f, -1.0f),
        new FCOORD(1.0f, 0.0f), new FCOORD(0.8f, 0.6f),
    };

    // Operations on single blobs: the first blobs of the list, one operation each.
    private static void BlobOperations(List<string> output, C_BLOB_LIST list, ref Rng g)
    {
        List<C_BLOB> blobs = new List<C_BLOB>();
        C_BLOB_IT it = new C_BLOB_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            blobs.Add(it.Data());
        }
        int n = blobs.Count;
        List<string> lines = new List<string>();
        int count = Math.Min(n, 64);
        for (int k = 0; k < count; ++k)
        {
            int idx = (n / Math.Max(count, 1)) * k;
            C_BLOB c = C_BLOB.deep_copy(blobs[idx]);
            int op = k % 8;
            string extra = "-";
            if (op == 0)
            {
                ICOORD vec = RndVec(ref g, -20, 20);
                c.move(vec);
            }
            else if (op == 1)
            {
                int which = g.Ri(5);
                if (CountSteps(c.out_list()) <= kMaxRotateSteps)
                {
                    c.rotate(kRotations[which]);
                    extra = "r" + N(which);
                }
            }
            else if (op == 2)
            {
                c.ComputeEdgeOffsets(0, null);
                ulong h = kBasis;
                OffsetsHash(c.out_list(), ref h);
                extra = Hex64(h);
            }
            else if (op == 3)
            {
                TBOX b = c.bounding_box();
                if ((long)b.width() * b.height() <= kMaxRenderArea)
                {
                    Image p1 = c.render();
                    Image p2 = c.render_outline();
                    extra = (p1.Pix != null ? Hex64(PixHash(p1.Pix)) : "n") + "," +
                            (p2.Pix != null ? Hex64(PixHash(p2.Pix)) : "n");
                    p1.Destroy();
                    p2.Destroy();
                }
            }
            else if (op == 4)
            {
                C_BLOB t = new C_BLOB();
                t.operator_assign(c);
                c = C_BLOB.deep_copy(t);
                extra = "assign";
            }
            else if (op == 5)
            {
                C_OUTLINE_IT oit = new C_OUTLINE_IT(c.out_list());
                if (!oit.Empty())
                {
                    oit.Data().reverse();
                }
                c.CheckInverseFlagAndDirection();
                extra = "check";
            }
            else if (op == 6)
            {
                C_BLOB fake = C_BLOB.FakeBlob(c.bounding_box());
                c = fake;
                extra = "fake";
            }
            lines.Add("bop " + N(k) + " " + N(idx) + " " + N(op) + " " + extra + " " + BlobLine(c));
        }
        Emit(output, "blob_ops", lines);
    }

    private static void WordsStage(List<string> output, List<WERD> words, ref Rng g)
    {
        int nw = words.Count;
        // Assignment (deep copy), shallow copy, move.
        {
            List<string> a = new List<string>();
            List<string> s = new List<string>();
            List<string> m = new List<string>();
            for (int i = 0; i < nw; ++i)
            {
                WERD c = CopyWord(words[i]);
                a.Add(WordLine(c));
                WERD sh = words[i].shallow_copy();
                s.Add(WordLine(sh));
                ICOORD vec = RndVec(ref g, -30, 30);
                c.move(vec);
                m.Add(WordLine(c));
            }
            Emit(output, "word_assign", a);
            Emit(output, "word_shallow", s);
            Emit(output, "word_move", m);
        }
        // join_on and copy_on.
        {
            List<string> j = new List<string>();
            List<string> c = new List<string>();
            for (int i = 0; i + 1 < nw; i += 2)
            {
                WERD a = CopyWord(words[i]);
                WERD b = CopyWord(words[i + 1]);
                a.join_on(b);
                j.Add(WordLine(a));
                j.Add(WordLine(b));
                WERD c1 = CopyWord(words[i]);
                WERD c2 = CopyWord(words[i + 1]);
                c1.copy_on(c2);
                c.Add(WordLine(c1));
                c.Add(WordLine(c2));
                WERD c3 = CopyWord(words[i + 1]);
                WERD c4 = CopyWord(words[i]);
                c3.copy_on(c4);
                c.Add(WordLine(c3));
            }
            Emit(output, "word_join", j);
            Emit(output, "word_copy_on", c);
        }
        // ConstructFromSingleBlob and word_comparator.
        {
            List<string> l = new List<string>();
            ulong h = kBasis;
            for (int i = 0; i < nw; ++i)
            {
                C_BLOB_IT it = new C_BLOB_IT(words[i].cblob_list());
                if (!it.Empty())
                {
                    C_BLOB blob = C_BLOB.deep_copy(it.Data());
                    WERD single = words[i].ConstructFromSingleBlob(i % 2 == 0, i % 3 == 0, blob);
                    l.Add(WordLine(single));
                }
                if (i + 1 < nw)
                {
                    Mix(ref h, WERD.word_comparator(words[i], words[i + 1]));
                }
            }
            l.Add("cmp " + Hex64(h));
            Emit(output, "word_single", l);
        }
        // CleanNoise, GetNoiseOutlines, AddSelectedOutlines.
        {
            List<string> l = new List<string>();
            float[] thresholds = { 2.0f, 5.5f, 12.0f };
            for (int i = 0; i < nw; ++i)
            {
                WERD c = CopyWord(words[i]);
                float threshold = thresholds[i % 3];
                c.CleanNoise(threshold);
                string line = WordLine(c);
                List<C_OUTLINE> noise = new List<C_OUTLINE>();
                c.GetNoiseOutlines(noise);
                line += " | noise " + N(noise.Count);
                ulong hn = kBasis;
                foreach (C_OUTLINE o in noise)
                {
                    OutlineTreeHash(o, ref hn);
                }
                line += " " + Hex64(hn);
                // Choose the wanted outlines and the targets.
                List<bool> wanted = new List<bool>();
                List<C_BLOB?> targets = new List<C_BLOB?>();
                List<C_BLOB> in_word = new List<C_BLOB>();
                C_BLOB_IT bit = new C_BLOB_IT(c.cblob_list());
                for (bit.MarkCyclePt(); !bit.CycledList(); bit.Forward())
                {
                    in_word.Add(bit.Data());
                }
                for (int k = 0; k < noise.Count; ++k)
                {
                    wanted.Add(g.Ri(3) != 0);
                    if (in_word.Count != 0 && g.Ri(2) == 0)
                    {
                        targets.Add(in_word[g.Ri(in_word.Count)]);
                    }
                    else
                    {
                        targets.Add(null);
                    }
                }
                StrongBox<bool> fuzzy = new StrongBox<bool>(false);
                List<C_OUTLINE?> noise_in = new List<C_OUTLINE?>();
                foreach (C_OUTLINE o in noise)
                {
                    noise_in.Add(o);
                }
                bool start = c.AddSelectedOutlines(wanted, targets, noise_in, (i % 4 == 3) ? null : fuzzy);
                line += " | add " + N(start ? 1 : 0) + N(fuzzy.Value ? 1 : 0) + " " + WordLine(c);
                l.Add(line);
            }
            Emit(output, "word_noise", l);
        }
        // ConstructWerdWithNewBlobs.
        {
            List<string> l = new List<string>();
            for (int i = 0; i < nw; i += 2)
            {
                WERD c = CopyWord(words[i]);
                C_BLOB_LIST all = new C_BLOB_LIST();
                C_BLOB_IT ait = new C_BLOB_IT(all);
                // The blobs of this word shifted by one pixel, and the ones of the next word.
                C_BLOB_IT src = new C_BLOB_IT(words[i].cblob_list());
                for (src.MarkCyclePt(); !src.CycledList(); src.Forward())
                {
                    C_BLOB blob = C_BLOB.deep_copy(src.Data());
                    blob.move(new ICOORD(1, 1));
                    ait.AddToEnd(blob);
                }
                if (i + 1 < nw)
                {
                    C_BLOB_IT src2 = new C_BLOB_IT(words[i + 1].cblob_list());
                    for (src2.MarkCyclePt(); !src2.CycledList(); src2.Forward())
                    {
                        ait.AddToEnd(C_BLOB.deep_copy(src2.Data()));
                    }
                }
                if (i % 4 == 0)
                {
                    ait.AddToEnd(C_BLOB.FakeBlob(new TBOX(0, 0, 7, 7)));
                }
                C_BLOB_LIST orphans = new C_BLOB_LIST();
                WERD? nw_word = c.ConstructWerdWithNewBlobs(all, (i % 8 == 6) ? null : orphans);
                string line = nw_word != null ? WordLine(nw_word) : "null";
                line += " | this " + WordLine(c) + " all " + N(all.Length()) + " " + Hex64(BlobListHash(all)) +
                        " orphans " + N(orphans.Length()) + " " + Hex64(BlobListHash(orphans));
                l.Add(line);
            }
            Emit(output, "word_newblobs", l);
        }
    }

    private static void MakeRows(List<WERD> words, List<ROW> rows, ref Rng g)
    {
        int pos = 0;
        while (pos < words.Count)
        {
            int group = g.Range(1, 7);
            group = Math.Min(group, words.Count - pos);
            int left = 32767;
            int right = -32768;
            for (int i = 0; i < group; ++i)
            {
                TBOX b = words[pos + i].bounding_box();
                left = Math.Min(left, (int)b.left());
                right = Math.Max(right, (int)b.right());
            }
            int segs = g.Range(1, 3);
            int[] xstarts = new int[segs + 1];
            for (int i = 0; i <= segs; ++i)
            {
                xstarts[i] = left + (right - left + 1) * i / segs;
            }
            double[] coeffs = new double[segs * 3];
            for (int i = 0; i < segs; ++i)
            {
                coeffs[i * 3] = g.Ri(5) * 1e-5;
                coeffs[i * 3 + 1] = g.Range(-3, 3) / 16.0;
                coeffs[i * 3 + 2] = g.Range(10, 400);
            }
            float x_height = g.Range(4, 60) / 2.0f;
            float asc = g.Range(0, 40) / 4.0f;
            float desc = -g.Range(0, 40) / 4.0f;
            int kern = g.Range(0, 5);
            int space = g.Range(3, 20);
            ROW row = new ROW(segs, xstarts, coeffs, x_height, asc, desc, (short)kern, (short)space);
            WERD_IT wit = new WERD_IT(row.word_list());
            // Sometimes put the words in the wrong order so that recalc_bounding_box has to sort.
            bool reverse = g.Ri(3) == 0;
            for (int i = 0; i < group; ++i)
            {
                wit.AddToEnd(words[pos + (reverse ? group - 1 - i : i)]);
            }
            rows.Add(row);
            pos += group;
        }
    }

    private static void RowsStage(List<string> output, List<ROW> rows, ref Rng g)
    {
        foreach (ROW r in rows)
        {
            r.recalc_bounding_box();
        }
        List<string> a = new List<string>();
        foreach (ROW r in rows)
        {
            a.Add(RowLine(r));
        }
        Emit(output, "rows_recalc", a);
        // Setters, margins, para, drop cap.
        List<string> b = new List<string>();
        PARA para = new PARA();
        for (int i = 0; i < rows.Count; ++i)
        {
            ROW r = rows[i];
            r.set_x_height(g.Range(4, 60) / 2.0f);
            r.set_body_size(g.Range(0, 80) / 4.0f);
            r.set_lmargin((short)g.Range(0, 99));
            r.set_rmargin((short)g.Range(0, 99));
            r.set_has_drop_cap(g.Ri(2) == 0);
            r.set_para(g.Ri(2) == 0 ? para : null);
            b.Add(RowLine(r));
        }
        Emit(output, "rows_setters", b);
        // The move.
        List<string> c = new List<string>();
        for (int i = 0; i < rows.Count; ++i)
        {
            ROW r = rows[i];
            ICOORD vec = RndVec(ref g, -40, 40);
            r.move(vec);
            c.Add(RowLine(r));
        }
        Emit(output, "rows_move", c);
        // operator=: the rows without the words.
        List<string> d = new List<string>();
        for (int i = 0; i < rows.Count; i += 3)
        {
            ROW copy = new ROW(1, new int[] { 0, 10 }, new double[] { 0.0, 0.0, 5.0 }, 1.0f, 1.0f, -1.0f, 1, 1);
            copy.operator_assign(rows[i]);
            d.Add(RowLine(copy));
        }
        Emit(output, "rows_assign", d);
    }

    // Blocks: groups of rows with a polygon each.
    private static void BlocksStage(List<string> output, List<ROW> rows, ref Rng g)
    {
        int pos = 0;
        List<BLOCK> blocks = new List<BLOCK>();
        int index = 0;
        while (pos < rows.Count && index < 3)
        {
            int group = (index == 2) ? rows.Count - pos : Math.Max(1, (rows.Count - pos) / (3 - index));
            group = Math.Min(group, rows.Count - pos);
            TBOX box = new TBOX();
            for (int i = 0; i < group; ++i)
            {
                box += rows[pos + i].bounding_box();
            }
            int xmin = Math.Max(box.left() - 5, -32000);
            int ymin = Math.Max(box.bottom() - 5, -32000);
            int xmax = Math.Min(box.right() + 5, 32000);
            int ymax = Math.Min(box.top() + 5, 32000);
            string name = "block" + N(index);
            int kern = g.Range(0, 5);
            int space = g.Range(3, 20);
            BLOCK block = new BLOCK(name, index % 2 == 0, (short)kern, (short)space, (short)xmin,
                                    (short)ymin, (short)xmax, (short)ymax);
            // Polygon: an L shape for the first block, a rectangle for the others.
            ICOORDELT_LIST points = new ICOORDELT_LIST();
            ICOORDELT_IT pit = new ICOORDELT_IT(points);
            int mx = (xmin + xmax) / 2;
            int my = (ymin + ymax) / 2;
            if (index == 0)
            {
                int[][] pts =
                {
                    new[] { xmin, ymin }, new[] { xmin, ymax }, new[] { mx, ymax }, new[] { mx, my },
                    new[] { xmax, my }, new[] { xmax, ymin },
                };
                foreach (int[] p in pts)
                {
                    pit.AddToEnd(new ICOORDELT((short)p[0], (short)p[1]));
                }
                block.pdblk.set_poly_block(new POLY_BLOCK(points, PolyBlockType.PT_FLOWING_TEXT));
            }
            else
            {
                int[][] pts =
                {
                    new[] { xmin, ymin }, new[] { xmin, ymax }, new[] { xmax, ymax }, new[] { xmax, ymin },
                };
                foreach (int[] p in pts)
                {
                    pit.AddToEnd(new ICOORDELT((short)p[0], (short)p[1]));
                }
                block.pdblk.set_poly_block(new POLY_BLOCK(points,
                    index == 1 ? PolyBlockType.PT_FLOWING_IMAGE : PolyBlockType.PT_FLOWING_TEXT));
            }
            ROW_IT rit = new ROW_IT(block.row_list());
            for (int i = 0; i < group; ++i)
            {
                rit.AddToEnd(rows[pos + i]);
            }
            blocks.Add(block);
            pos += group;
            ++index;
        }
        BLOCK b0 = blocks[0];
        void Dump(string name, BLOCK b)
        {
            List<string> l = new List<string>();
            l.Add(BlockLine(b));
            Emit(output, name, l);
            Emit(output, name + ".rows", RowLines(b.row_list()));
        }
        {
            List<string> l = new List<string>();
            foreach (BLOCK b in blocks)
            {
                l.Add(BlockLine(b));
            }
            Emit(output, "blocks_init", l);
        }
        b0.compute_row_margins();
        Dump("block_margins", b0);
        b0.sort_rows();
        Dump("block_sort", b0);
        b0.set_stats(false, 3, 9, 7);
        b0.set_xheight(g.Range(5, 40));
        b0.set_font_class((short)g.Range(0, 20));
        b0.set_right_to_left(true);
        b0.set_cell_over_xheight(2.5f);
        b0.set_re_rotation(new FCOORD(0.0f, 1.0f));
        b0.set_classify_rotation(new FCOORD(0.0f, -1.0f));
        b0.set_skew(new FCOORD(0.8f, 0.6f));
        int median_x = g.Range(1, 50);
        int median_y = g.Range(1, 50);
        b0.set_median_size(median_x, median_y);
        Dump("block_setters", b0);
        {
            Image mask = b0.render_mask(out TBOX mask_box);
            List<string> l = new List<string>();
            if (mask.Pix != null && (long)mask.Pix.Width * mask.Pix.Height <= 4000000)
            {
                l.Add("mask " + BoxText(mask_box) + " " + Hex64(PixHash(mask.Pix)));
            }
            else
            {
                l.Add("mask " + BoxText(mask_box) + " -");
            }
            mask.Destroy();
            Emit(output, "block_mask", l);
        }
        b0.set_re_rotation(new FCOORD(1.0f, 0.0f));
        b0.set_classify_rotation(new FCOORD(1.0f, 0.0f));
        b0.set_skew(new FCOORD(1.0f, 0.0f));
        b0.rotate(new FCOORD(0.0f, 1.0f));
        Dump("block_rotate", b0);
        b0.reflect_polygon_in_y_axis();
        Dump("block_reflect", b0);
        b0.check_pitch();
        Dump("block_pitch", b0);
        b0.compress();
        Dump("block_compress", b0);
        b0.compress(RndVec(ref g, -50, 50));
        Dump("block_compress_move", b0);
        {
            BLOCK copy = new BLOCK();
            copy.operator_assign(b0);
            List<string> l = new List<string>();
            l.Add(BlockLine(copy));
            Emit(output, "block_assign", l);
        }
        // Paragraphs.
        {
            List<ParagraphModel> models = new List<ParagraphModel>();
            models.Add(new ParagraphModel(ParagraphJustification.JUSTIFICATION_LEFT, 3, 10, 2, 1));
            models.Add(new ParagraphModel(ParagraphJustification.JUSTIFICATION_RIGHT, 5, 0, 8, 2));
            PARA_IT pit = new PARA_IT(b0.para_list());
            List<string> l = new List<string>();
            for (int i = 0; i < 3; ++i)
            {
                PARA p = new PARA();
                p.model = i < 2 ? models[i] : null;
                p.is_list_item = i == 1;
                p.is_very_first_or_continuation = i == 0;
                p.has_drop_cap = i == 2;
                pit.AddToEnd(p);
                l.Add("para " + N(p.model != null ? p.model.margin() : -1) + " " + N(p.is_list_item ? 1 : 0) +
                      N(p.is_very_first_or_continuation ? 1 : 0) + N(p.has_drop_cap ? 1 : 0));
            }
            l.Add(BlockLine(b0));
            Emit(output, "block_paras", l);
        }
        // RefreshWordBlobsFromNewBlobs and ExtractBlobsFromSegmentation.
        {
            BLOCK_LIST block_list = new BLOCK_LIST();
            BLOCK_IT bit = new BLOCK_IT(block_list);
            foreach (BLOCK b in blocks)
            {
                bit.AddToEnd(b);
            }
            C_BLOB_LIST new_blobs = new C_BLOB_LIST();
            C_BLOB_IT nit = new C_BLOB_IT(new_blobs);
            int new_blob_count = 0;
            foreach (BLOCK b in blocks)
            {
                ROW_IT r = new ROW_IT(b.row_list());
                for (r.MarkCyclePt(); !r.CycledList(); r.Forward())
                {
                    WERD_IT w = new WERD_IT(r.Data().word_list());
                    for (w.MarkCyclePt(); !w.CycledList(); w.Forward())
                    {
                        C_BLOB_IT c = new C_BLOB_IT(w.Data().cblob_list());
                        int k = 0;
                        // The refresh compares every word blob with every new blob: keep the list short.
                        for (c.MarkCyclePt(); !c.CycledList() && new_blob_count < 3000; c.Forward())
                        {
                            ++new_blob_count;
                            C_BLOB blob = C_BLOB.deep_copy(c.Data());
                            if (k % 2 == 0)
                            {
                                blob.move(new ICOORD(2, -1));
                            }
                            nit.AddToEnd(blob);
                            ++k;
                        }
                    }
                }
            }
            nit.AddToEnd(C_BLOB.FakeBlob(new TBOX(1, 1, 9, 9)));
            C_BLOB_LIST not_found = new C_BLOB_LIST();
            OcrBlock.RefreshWordBlobsFromNewBlobs(block_list, new_blobs, not_found);
            List<string> l = new List<string>();
            l.Add("left " + N(new_blobs.Length()) + " " + Hex64(BlobListHash(new_blobs)) + " notfound " +
                  N(not_found.Length()) + " " + Hex64(BlobListHash(not_found)));
            foreach (BLOCK b in blocks)
            {
                l.Add(BlockLine(b));
            }
            Emit(output, "block_refresh", l);
            C_BLOB_LIST extracted = new C_BLOB_LIST();
            OcrBlock.ExtractBlobsFromSegmentation(block_list, extracted);
            List<string> e = new List<string>();
            e.Add("extracted " + N(extracted.Length()) + " " + Hex64(BlobListHash(extracted)));
            foreach (BLOCK b in blocks)
            {
                e.Add(BlockLine(b));
            }
            Emit(output, "block_extract", e);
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
        int n = baseList.Length();
        output.Add("I " + key + " " + N(w) + " " + N(h) + " " + N(n));
        Rng g = new Rng { state = unchecked(seed * 0x9E3779B97F4A7C15UL + 0xABCDEFUL) };
        g.Next();
        g.Next();

        // ConstructBlobsFromOutlines, variants.
        C_BLOB_LIST good = new C_BLOB_LIST();
        {
            C_OUTLINE_LIST ol = new C_OUTLINE_LIST();
            CopyOutlines(baseList, ol);
            C_BLOB_LIST bad = new C_BLOB_LIST();
            C_BLOB_IT gi = new C_BLOB_IT(good);
            C_BLOB_IT bi = new C_BLOB_IT(bad);
            C_BLOB.ConstructBlobsFromOutlines(true, ol, gi, bi);
            output.Add("empty " + (ol.Empty() ? "1" : "0"));
            Emit(output, "blobs_good", BlobLines(good));
            Emit(output, "blobs_bad", BlobLines(bad));
        }
        {
            C_OUTLINE_LIST ol = new C_OUTLINE_LIST();
            CopyOutlines(baseList, ol);
            C_BLOB_LIST good2 = new C_BLOB_LIST();
            C_BLOB_LIST bad2 = new C_BLOB_LIST();
            C_BLOB_IT gi = new C_BLOB_IT(good2);
            C_BLOB_IT bi = new C_BLOB_IT(bad2);
            C_BLOB.ConstructBlobsFromOutlines(false, ol, gi, bi);
            Emit(output, "blobs_allbad_good", BlobLines(good2));
            Emit(output, "blobs_allbad_bad", BlobLines(bad2));
        }
        {
            C_OUTLINE_LIST ol = new C_OUTLINE_LIST();
            CopyOutlines(baseList, ol);
            C_BLOB_LIST good3 = new C_BLOB_LIST();
            C_BLOB_IT gi = new C_BLOB_IT(good3);
            C_BLOB.ConstructBlobsFromOutlines(false, ol, gi, null);
            Emit(output, "blobs_nobad", BlobLines(good3));
        }
        {
            // Some outlines reversed: illegal nesting, clockwise top levels.
            C_OUTLINE_LIST ol = new C_OUTLINE_LIST();
            CopyOutlines(baseList, ol);
            C_OUTLINE_IT rit = new C_OUTLINE_IT(ol);
            for (rit.MarkCyclePt(); !rit.CycledList(); rit.Forward())
            {
                if (g.Ri(5) == 0)
                {
                    rit.Data().reverse();
                }
            }
            C_BLOB_LIST good4 = new C_BLOB_LIST();
            C_BLOB_LIST bad4 = new C_BLOB_LIST();
            C_BLOB_IT gi = new C_BLOB_IT(good4);
            C_BLOB_IT bi = new C_BLOB_IT(bad4);
            C_BLOB.ConstructBlobsFromOutlines(true, ol, gi, bi);
            Emit(output, "blobs_rev_good", BlobLines(good4));
            Emit(output, "blobs_rev_bad", BlobLines(bad4));
        }
        if (n <= 4000)
        {
            C_OUTLINE_LIST ol = new C_OUTLINE_LIST();
            CopyOutlines(baseList, ol);
            C_BLOB one = new C_BLOB(ol);
            List<string> l = new List<string>();
            l.Add(BlobLine(one));
            Emit(output, "blob_from_list", l);
        }
        // Sorting, blob operations.
        {
            good.Sort(C_BLOB.SortByXMiddle);
            Emit(output, "blobs_sorted", BlobLines(good));
        }
        BlobOperations(output, good, ref g);

        // Words.
        List<WERD> words = new List<WERD>();
        {
            int serial = 0;
            C_BLOB_IT bit = new C_BLOB_IT(good);
            while (!good.Empty())
            {
                int size = g.Range(1, 5);
                C_BLOB_LIST group = new C_BLOB_LIST();
                C_BLOB_IT git = new C_BLOB_IT(group);
                bit.SetToList(good);
                for (int i = 0; i < size && !good.Empty(); ++i)
                {
                    C_BLOB blob = bit.Extract()!;
                    bit.Forward();
                    git.AddToEnd(blob);
                }
                if (g.Ri(8) == 0 && !group.Empty())
                {
                    // Flip the inverse flag of one outline so that the word has to reject or vote.
                    C_BLOB_IT fit = new C_BLOB_IT(group);
                    int skip = g.Ri(group.Length());
                    for (int i = 0; i < skip; ++i)
                    {
                        fit.Forward();
                    }
                    C_OUTLINE_IT oit = new C_OUTLINE_IT(fit.Data().out_list());
                    oit.Data().set_flag(C_OUTLINE_FLAGS.COUT_INVERSE, !oit.Data().flag(C_OUTLINE_FLAGS.COUT_INVERSE));
                }
                int blanks = g.Range(0, 3);
                string text = "w" + N(serial);
                WERD word = new WERD(group, (byte)blanks, serial % 5 == 0 ? null : text);
                ++serial;
                word.set_script_id(g.Range(0, 5));
                word.set_flag(WERD_FLAGS.W_ITALIC, g.Ri(4) == 0);
                word.set_flag(WERD_FLAGS.W_BOLD, g.Ri(4) == 0);
                word.set_flag(WERD_FLAGS.W_FUZZY_SP, g.Ri(5) == 0);
                word.set_flag(WERD_FLAGS.W_DONT_CHOP, g.Ri(5) == 0);
                int display_bit = g.Range(0, 5);
                bool display_value = g.Ri(2) == 0;
                word.set_display_flag((byte)display_bit, display_value);
                word.set_blanks((byte)g.Range(0, 4));
                if (serial % 3 != 0)
                {
                    word.set_text("t" + N(serial));
                }
                words.Add(word);
            }
        }
        Emit(output, "words", WordLines(words));
        WordsStage(output, words, ref g);

        // Rows and blocks.
        List<ROW> rows = new List<ROW>();
        MakeRows(words, rows, ref g);
        RowsStage(output, rows, ref g);
        if (rows.Count != 0)
        {
            BlocksStage(output, rows, ref g);
        }
        output.Add("ENDIMAGE");
        return output;
    }

    // ---- standalone cases -----------------------------------------------------------------------------

    private static List<string> RunSplines()
    {
        List<string> output = new List<string>();
        List<string> l = new List<string>();
        for (int k = 0; k < 40; ++k)
        {
            Rng g = new Rng { state = unchecked((ulong)(k + 1) * 0x9E3779B97F4A7C15UL + 0x77UL) };
            g.Next();
            g.Next();
            int segs = g.Range(1, 5);
            int[] xs = new int[segs + 1];
            xs[0] = g.Range(-50, 50);
            for (int i = 1; i <= segs; ++i)
            {
                xs[i] = xs[i - 1] + g.Range(5, 60);
            }
            double[] coeffs = new double[segs * 3];
            for (int i = 0; i < segs; ++i)
            {
                coeffs[i * 3] = g.Range(-5, 5) * 1e-4;
                coeffs[i * 3 + 1] = g.Range(-8, 8) / 8.0;
                coeffs[i * 3 + 2] = g.Range(-100, 300);
            }
            QSPLINE q = new QSPLINE(segs, xs, coeffs);
            StringBuilder s = new StringBuilder();
            s.Append("Q ").Append(N(k)).Append(' ').Append(SplineText(q));
            for (int x = xs[0] - 10; x <= xs[segs] + 10; x += 17)
            {
                s.Append(' ').Append(Hex64(DBits(q.y(x))));
            }
            s.Append(" step ").Append(Hex64(DBits(q.step(xs[0], xs[segs])))).Append(' ')
                .Append(Hex64(DBits(q.step(xs[0] + 3.5, xs[segs] - 2.25))));
            QSPLINE copy = new QSPLINE(q);
            QSPLINE assigned = new QSPLINE();
            assigned.operator_assign(q);
            s.Append(" copy ").Append(SplineText(copy) == SplineText(q) ? 1 : 0)
                .Append(SplineText(assigned) == SplineText(q) ? 1 : 0);
            if (segs >= 3)
            {
                QSPLINE other = new QSPLINE(q);
                s.Append(" ov ").Append(q.overlap(other, 0.1) ? 1 : 0).Append(q.overlap(other, 0.9) ? 1 : 0);
            }
            ICOORD vec = RndVec(ref g, -30, 30);
            q.move(vec);
            s.Append(" mv ").Append(SplineText(q));
            double gradient = g.Range(-4, 4) / 4.0;
            int extra_left = g.Range(0, 20);
            int extra_right = g.Range(0, 20);
            q.extrapolate(gradient, xs[0] - extra_left, xs[segs] + extra_right);
            s.Append(" ex ").Append(SplineText(q));
            l.Add(s.ToString());
        }
        Emit(output, "splines", l);
        return output;
    }

    private static List<string> RunParagraphModels()
    {
        List<string> output = new List<string>();
        List<string> l = new List<string>();
        ParagraphJustification[] kinds =
        {
            ParagraphJustification.JUSTIFICATION_UNKNOWN, ParagraphJustification.JUSTIFICATION_LEFT,
            ParagraphJustification.JUSTIFICATION_CENTER, ParagraphJustification.JUSTIFICATION_RIGHT,
        };
        List<ParagraphModel> models = new List<ParagraphModel>();
        Rng g = new Rng { state = 12345 };
        g.Next();
        for (int i = 0; i < 48; ++i)
        {
            int margin = g.Range(-2, 8);
            int first_indent = g.Range(-3, 12);
            int body_indent = g.Range(-3, 12);
            int tolerance = g.Range(0, 6);
            models.Add(new ParagraphModel(kinds[i % 4], margin, first_indent, body_indent, tolerance));
        }
        models.Add(new ParagraphModel());
        for (int i = 0; i < models.Count; ++i)
        {
            ParagraphModel m = models[i];
            StringBuilder s = new StringBuilder();
            s.Append("M ").Append(N(i)).Append(' ').Append(N((int)m.justification())).Append(' ')
                .Append(N(m.margin())).Append(' ').Append(N(m.first_indent())).Append(' ')
                .Append(N(m.body_indent())).Append(' ').Append(N(m.tolerance())).Append(' ')
                .Append(m.is_flush() ? 1 : 0).Append(" first ");
            for (int k = 0; k < 16; ++k)
            {
                int lm = g.Range(0, 30);
                int li = g.Range(0, 30);
                int ri = g.Range(0, 30);
                int rm = g.Range(0, 30);
                s.Append(m.ValidFirstLine(lm, li, ri, rm) ? 1 : 0);
                s.Append(m.ValidBodyLine(lm, li, ri, rm) ? 1 : 0);
            }
            s.Append(" cmp ");
            for (int j = 0; j < models.Count; ++j)
            {
                s.Append(m.Comparable(models[j]) ? 1 : 0);
            }
            l.Add(s.ToString());
        }
        Emit(output, "paragraph_models", l);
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
                Assert.Fail($"{what}: line {i} (file line {pos + 1}) differs.\nexpected: {expected[pos]}\nactual:   {actual[i]}");
            }
            pos++;
        }
    }

    [Fact]
    public void BlobsWordsRowsAndBlocksMatchNative()
    {
        string? expectedPath = Env("TESS_WERD_EXPECTED");
        string? reference = Env("TESS_WERD_REFERENCE");
        string? binarize = Env("TESS_BINARIZE_REFERENCE");
        if (expectedPath == null || reference == null || binarize == null)
        {
            Assert.False(IsCi(),
                "TESS_WERD_EXPECTED, TESS_WERD_REFERENCE and TESS_BINARIZE_REFERENCE must be set in CI.");
            return;
        }
        Assert.True(File.Exists(expectedPath), $"Missing werd reference: {expectedPath}");
        full = Env("TESS_WERD_FULL") != null;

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
                Compare(RunSplines(), expected, ref pos, "QSPLINE");
                Compare(RunParagraphModels(), expected, ref pos, "ParagraphModel");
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
