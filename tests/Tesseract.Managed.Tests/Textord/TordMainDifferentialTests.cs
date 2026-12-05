// Differential test for textord/tordmain (SetBlobStrokeWidth, find_components, the blob filters, the
// noise cleaners, TransferDiacritics*), textord/textord (the constructor, TextordPage up to the first
// stage that is ported later), textord/edgblob (extract_edges), textord/bbgrid (BBGrid and GridSearch
// of WordGrid) and ccmain/pagesegmain (RemoveEnclosingCircle) against the real upstream code
// (tests/native/tordmain/harness.cpp).
//
// The harness reads no image of its own: the synthetic pages and the circle images are written by it
// and read here, the corpus pages are the binarized pages of tools/reference/120-thresholding-image-
// references.sh. Every scenario of the harness is repeated on the port and must write the identical
// lines (sections "S name count hash" with the lines; a long section is shortened to its first 12
// and last 4 lines, the hash covers all of them). The scenario code is mirrored from the harness:
// keep both files in step.
//
// TESS_TORDMAIN_EXPECTED names the harness output, TESS_TORDMAIN_REFERENCE the directory with the
// synthetic images, TESS_BINARIZE_REFERENCE the binarized corpus pages. In CI a missing reference
// is a failure; locally the test is skipped. TESS_TORDMAIN_FULL=1 (together with the harness
// variable TORDMAIN_FULL) writes every line of every section, for debugging a mismatch.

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
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;
using BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>.Iterator;
using BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using C_OUTLINE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>;
using CCStructBase = Tesseract.CCStruct.CCStruct;
using ROW_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ROW>.Iterator;
using TextordClass = Tesseract.Textord.Textord;
using TesseractEngine = Tesseract.CCMain.Tesseract;
using TO_BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>.Iterator;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;
using WERD_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.WERD>.Iterator;
using PageSegMode = Tesseract.CCMain.PageSegMode;
using PageSegModes = Tesseract.CCMain.PageSegModes;

namespace Tesseract.Tests.Textord;

public sealed class TordMainDifferentialTests
{
    private const ulong kBasis = 14695981039346656037UL;

    private readonly ITestOutputHelper output;

    public TordMainDifferentialTests(ITestOutputHelper output)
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

    // ---- synthetic images -------------------------------------------------------------------------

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

    // ---- parameters -----------------------------------------------------------------------------

    private static readonly (string, string)[] kNoSettings = Array.Empty<(string, string)>();

    // Textord and edge parameters that differ from the defaults.
    private static readonly (string, string)[] kTextordSettings =
    {
        ("textord_max_noise_size", "4"), ("textord_noise_area_ratio", "0.5"),
        ("textord_initialx_ile", "0.6"), ("textord_initialasc_ile", "0.8"),
        ("textord_width_limit", "5"), ("textord_min_linesize", "1.1"),
        ("textord_excess_blobsize", "1.5"), ("edges_use_new_outline_complexity", "1"),
    };

    private static readonly (string, string)[] kEdgeSettingsFix =
    {
        ("edges_children_fix", "1"), ("edges_children_count_limit", "12"),
        ("edges_min_nonhole", "6"), ("edges_patharea_ratio", "20"),
        ("edges_childarea", "0.4"), ("edges_boxarea", "0.7"),
    };

    private static readonly (string, string)[] kEdgeSettingsNew =
    {
        ("edges_use_new_outline_complexity", "1"), ("edges_max_children_per_outline", "3"),
        ("edges_max_children_layers", "2"), ("edges_children_count_limit", "6"),
        ("edges_children_per_grandchild", "3"),
    };

    // A fresh engine of the port with the given parameters set (upstream: CCStruct, Textord and
    // ParamUtils::SetParam; the parameters are per instance here, so nothing has to be restored).
    private sealed class Engine
    {
        internal readonly LstmParams Params = new LstmParams();
        internal readonly CCStructBase Cc;
        internal readonly TextordClass Tx;

        internal Engine(IEnumerable<(string, string)> settings)
        {
            Cc = new CCStructBase(Params);
            Tx = new TextordClass(Cc);
            foreach ((string name, string value) in settings)
            {
                bool ok = ParamUtils.SetParam(name, value, SetParamConstraint.None, Params.GlobalParams,
                                              Params.MemberParams);
                Assert.True(ok, "cannot set parameter " + name);
            }
        }
    }

    // ---- dumps of blobs, blocks and rows ----------------------------------------------------------

    private static string BnbShort(BLOBNBOX b)
    {
        return "x " + BoxText(b.bounding_box()) + " " + N(b.enclosed_area());
    }

    private static void EmitBlobs(List<string> output, string name, BLOBNBOX_LIST list)
    {
        List<BLOBNBOX> v = ListToVector(list);
        Emit(output, name, BnbLines(v, MakeMap(v)));
    }

    private static List<string> ShortLines(BLOBNBOX_LIST list)
    {
        List<string> l = new List<string>();
        BLOBNBOX_IT li = new BLOBNBOX_IT(list);
        for (li.MarkCyclePt(); !li.CycledList(); li.Forward())
        {
            l.Add(BnbShort(li.Data()));
        }
        return l;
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

    private static int PolyType(BLOCK blk)
    {
        return blk.pdblk.poly_block() != null ? (int)blk.pdblk.poly_block()!.isA() : -1;
    }

    // A block: its line, then every row and its words.
    private static List<string> BlockLines(BLOCK blk)
    {
        List<string> l = new List<string>();
        l.Add("BK " + BoxText(blk.pdblk.bounding_box()) + " " + N(blk.row_list().Length()) + " " +
              N(PolyType(blk)) + " " + N(blk.blob_list().Length()) + " " + N(blk.reject_blobs().Length()));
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
        return l;
    }

    private static List<string> BlocksLines(BLOCK_LIST blocks)
    {
        List<string> l = new List<string>();
        BLOCK_IT bi = new BLOCK_IT(blocks);
        for (bi.MarkCyclePt(); !bi.CycledList(); bi.Forward())
        {
            l.AddRange(BlockLines(bi.Data()));
        }
        return l;
    }

    private static string TbLine(TO_BLOCK t)
    {
        StringBuilder s = new StringBuilder();
        s.Append("TB ").Append(F(t.line_spacing)).Append(' ').Append(F(t.line_size)).Append(' ')
            .Append(F(t.max_blob_size)).Append(' ').Append(N(t.blobs.Length())).Append(' ')
            .Append(N(t.underlines.Length())).Append(' ').Append(N(t.noise_blobs.Length())).Append(' ')
            .Append(N(t.small_blobs.Length())).Append(' ').Append(N(t.large_blobs.Length())).Append(' ')
            .Append(N(t.small_word_blobs.Length()));
        if (t.block != null)
        {
            BLOCK b = t.block;
            s.Append(" blk ").Append(BoxText(b.pdblk.bounding_box())).Append(' ').Append(N(PolyType(b)))
                .Append(' ').Append(N(b.blob_list().Length())).Append(' ').Append(N(b.reject_blobs().Length()))
                .Append(" rr ").Append(F(b.re_rotation().x())).Append(',').Append(F(b.re_rotation().y()))
                .Append(" cr ").Append(F(b.classify_rotation().x())).Append(',')
                .Append(F(b.classify_rotation().y()));
        }
        return s.ToString();
    }

    private static void DumpToBlocks(List<string> output, string tag, TO_BLOCK_LIST tbs, bool offsets)
    {
        int idx = 0;
        TO_BLOCK_IT it = new TO_BLOCK_IT(tbs);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward(), ++idx)
        {
            TO_BLOCK t = it.Data();
            string baseName = tag + ":tb" + N(idx);
            Emit(output, baseName, new List<string> { TbLine(t) });
            EmitBlobs(output, baseName + ":blobs", t.blobs);
            EmitBlobs(output, baseName + ":noise", t.noise_blobs);
            EmitBlobs(output, baseName + ":small", t.small_blobs);
            EmitBlobs(output, baseName + ":large", t.large_blobs);
            if (offsets)
            {
                List<string> l = new List<string>();
                BLOBNBOX_LIST[] lists = { t.blobs, t.small_blobs, t.noise_blobs };
                foreach (BLOBNBOX_LIST list in lists)
                {
                    l.Add(Hex64(OffsetsHashOfBoxes(ListToVector(list))));
                }
                Emit(output, baseName + ":offsets", l);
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

    private static List<C_BLOB> ListBlobs(C_BLOB_LIST list)
    {
        List<C_BLOB> v = new List<C_BLOB>();
        C_BLOB_IT it = new C_BLOB_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            v.Add(it.Data());
        }
        return v;
    }

    // ---- extract_edges and find_components ----------------------------------------------------------

    private static void RunExtract(List<string> output, string name, Pages pg, (string, string)[] settings)
    {
        Engine e = new Engine(settings);
        EdgBlob eb = new EdgBlob(e.Params.GlobalParams);
        BLOCK blk = FullBlock(pg.w, pg.h);
        eb.extract_edges(pg.img, blk);
        List<string> l = new List<string>();
        foreach (C_BLOB b in ListBlobs(blk.blob_list()))
        {
            l.Add("G " + BoxText(b.bounding_box()) + " " + Hex64(BlobHash(b)));
        }
        foreach (C_BLOB b in ListBlobs(blk.reject_blobs()))
        {
            l.Add("J " + BoxText(b.bounding_box()) + " " + Hex64(BlobHash(b)));
        }
        Emit(output, name, l);
    }

    // The kind of block set find_components runs on.
    private static BLOCK_LIST MakeBlocks(int kind, int w, int h)
    {
        BLOCK_LIST blocks = new BLOCK_LIST();
        BLOCK_IT it = new BLOCK_IT(blocks);
        TBOX all = MkBox(0, 0, w, h);
        if (kind == 3)
        {
            BLOCK left = new BLOCK("", true, 0, 0, 0, 0, (short)(w / 2), (short)h);
            BLOCK right = new BLOCK("", true, 0, 0, (short)(w / 2), 0, (short)w, (short)h);
            it.AddToEnd(left);
            it.AddToEnd(right);
            return blocks;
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
            return blocks;
        }
        BLOCK blk = FullBlock(w, h);
        if (kind == 1)
        {
            blk.pdblk.set_poly_block(new POLY_BLOCK(all, PolyBlockType.PT_FLOWING_TEXT));
        }
        else if (kind == 2)
        {
            blk.pdblk.set_poly_block(new POLY_BLOCK(all, PolyBlockType.PT_FLOWING_IMAGE));
        }
        it.AddToEnd(blk);
        return blocks;
    }

    private static void RunFindComponents(List<string> output, string name, Pages pg, int kind,
                                          (string, string)[] settings)
    {
        Engine e = new Engine(settings);
        BLOCK_LIST blocks = MakeBlocks(kind, pg.w, pg.h);
        TO_BLOCK_LIST tbs = new TO_BLOCK_LIST();
        e.Tx.find_components(pg.img, blocks, tbs);
        DumpToBlocks(output, name, tbs, false);
    }

    // ---- TextordPage up to the first stage that is ported later ------------------------------------------

    private static void RunTpage(List<string> output, string name, Pages pg, PageSegMode psm, bool prefilled,
                                 bool useGrey, bool halfThresholds)
    {
        Engine e = new Engine(kNoSettings);
        BLOCK_LIST blocks = new BLOCK_LIST();
        BLOCK_IT bit = new BLOCK_IT(blocks);
        bit.AddToEnd(FullBlock(pg.w, pg.h));
        TO_BLOCK_LIST tbs = new TO_BLOCK_LIST();
        if (prefilled)
        {
            e.Tx.find_components(pg.img, blocks, tbs);
        }
        float gradient = -7.0f;
        Image? grey = useGrey ? new Image(pg.grey) : null;
        Image? thr = useGrey ? new Image(halfThresholds ? pg.thr_half : pg.thr_same) : null;
        string stage = "none";
        // The port runs make_rows and make_single_row (makerow, M3.7-M3.8) and TextordPage goes on to
        // BaselineDetect, while the harness stops the real TextordPage in front of them (ld --wrap).
        // So the part of TextordPage before them is done here by hand, step by step as in textord.cpp;
        // the whole TextordPage of the port is compared with the real one in MakerowDifferentialTests
        // (the scenarios full_*).
        ICOORD page_tr = new ICOORD((short)pg.w, (short)pg.h);
        if (tbs.Empty())
        {
            e.Tx.find_components(pg.img, blocks, tbs);
            TO_BLOCK_IT it = new TO_BLOCK_IT(tbs);
            for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
            {
                it.Data().ComputeEdgeOffsets(thr, grey);
            }
        }
        else if (!PageSegModes.PSM_SPARSE(psm))
        {
            e.Tx.filter_blobs(page_tr, tbs, true);
        }
        if (psm == PageSegMode.PSM_SINGLE_BLOCK_VERT_TEXT)
        {
            FCOORD anticlockwise90 = new FCOORD(0.0f, 1.0f);
            FCOORD clockwise90 = new FCOORD(0.0f, -1.0f);
            TO_BLOCK_IT it = new TO_BLOCK_IT(tbs);
            for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
            {
                TO_BLOCK to_block = it.Data();
                BLOCK block = to_block.block!;
                block.pdblk.set_poly_block(new POLY_BLOCK(block.pdblk.bounding_box(), PolyBlockType.PT_VERTICAL_TEXT));
                to_block.rotate(anticlockwise90);
                block.set_re_rotation(clockwise90);
                block.set_classify_rotation(clockwise90);
            }
        }
        if (PageSegModes.PSM_LINE_FIND_ENABLED(psm))
        {
            stage = "make_rows";
        }
        else if (!PageSegModes.PSM_SPARSE(psm))
        {
            stage = "make_single_row";
        }
        else
        {
            gradient = 0.0f;
            stage = "BaselineDetect";
        }
        Emit(output, name, new List<string> { "stage " + stage + " " + F(gradient) });
        DumpToBlocks(output, name, tbs, true);
    }

    // ---- strokes -----------------------------------------------------------------------------------

    private static void RunStrokes(List<string> output, string name, Pages pg, List<C_BLOB> blobs)
    {
        List<string> l = new List<string>();
        foreach (C_BLOB blob in blobs)
        {
            BLOBNBOX b = new BLOBNBOX(blob);
            TextordClass.SetBlobStrokeWidth(pg.img, b);
            l.Add("S " + BoxText(blob.bounding_box()) + " " + N(blob.perimeter()) + " " +
                  F(b.horz_stroke_width()) + " " + F(b.vert_stroke_width()));
        }
        Emit(output, name, l);
    }

    // ---- filter_noise_blobs and filter_blobs -------------------------------------------------------------

    // n boxes on copies of random blobs of the pool, with random sizes and places.
    private static List<BLOBNBOX> RandomBoxes(Rng g, int n, List<C_BLOB> pool)
    {
        List<BLOBNBOX> v = new List<BLOBNBOX>();
        for (int i = 0; i < n && pool.Count != 0; ++i)
        {
            BLOBNBOX b = new BLOBNBOX(C_BLOB.deep_copy(pool[g.Ri(pool.Count)]));
            int h0 = g.Range(8, 40);
            int roll = g.Ri(10);
            int hh;
            if (roll == 0)
            {
                hh = g.Range(1, 9);
            }
            else if (roll == 1)
            {
                hh = h0 * g.Range(3, 8);
            }
            else
            {
                hh = h0 + g.Range(-3, 3);
            }
            if (hh < 1)
            {
                hh = 1;
            }
            int ww = g.Range(2, h0 * 2);
            if (g.Ri(8) == 0)
            {
                ww = h0 * g.Range(8, 14);
            }
            int left = g.Range(0, 3000);
            int bottom = g.Range(0, 3000);
            b.set_bounding_box(MkBox(left, bottom, left + ww, bottom + hh));
            v.Add(b);
        }
        return v;
    }

    private static void RunFilterNoise(List<string> output, string name, List<C_BLOB> pool, ulong seed)
    {
        int[] kSizes = { 0, 1, 2, 7, 40, 150, 400 };
        (string, string)[] kSettings =
        {
            ("textord_noise_area_ratio", "0.3"), ("textord_initialx_ile", "0.5"),
            ("textord_initialasc_ile", "0.7"), ("textord_width_limit", "3"),
            ("textord_max_noise_size", "10"), ("textord_min_linesize", "1.4"),
        };
        for (int k = 0; k < 7; ++k)
        {
            Rng g = new Rng { state = unchecked(seed * 0x9E3779B97F4A7C15UL + 0x5151UL + (ulong)k) };
            g.Next();
            g.Next();
            bool changed = k >= 4;
            Engine e = new Engine(changed ? kSettings : kNoSettings);
            string baseName = name + ":fn" + N(k);
            {
                List<BLOBNBOX> boxes = RandomBoxes(g, kSizes[k], pool);
                BLOBNBOX_LIST src = new BLOBNBOX_LIST();
                BLOBNBOX_LIST noise = new BLOBNBOX_LIST();
                BLOBNBOX_LIST small = new BLOBNBOX_LIST();
                BLOBNBOX_LIST large = new BLOBNBOX_LIST();
                BLOBNBOX_IT it = new BLOBNBOX_IT(src);
                foreach (BLOBNBOX b in boxes)
                {
                    it.AddToEnd(b);
                }
                float r = e.Tx.filter_noise_blobs(src, noise, small, large);
                Emit(output, baseName, new List<string> { F(r) });
                BLOBNBOX_LIST[] lists = { src, noise, small, large };
                string[] names = { "src", "noise", "small", "large" };
                for (int i = 0; i < 4; ++i)
                {
                    Emit(output, baseName + ":" + names[i], ShortLines(lists[i]));
                }
            }
            {
                // filter_blobs on two TO_BLOCKs.
                List<BLOBNBOX> boxes = RandomBoxes(g, kSizes[k], pool);
                TO_BLOCK_LIST tbs = new TO_BLOCK_LIST();
                TO_BLOCK_IT ti = new TO_BLOCK_IT(tbs);
                TO_BLOCK t1 = new TO_BLOCK();
                TO_BLOCK t2 = new TO_BLOCK();
                BLOBNBOX_IT i1 = new BLOBNBOX_IT(t1.blobs);
                BLOBNBOX_IT i2 = new BLOBNBOX_IT(t2.blobs);
                for (int i = 0; i < boxes.Count; ++i)
                {
                    if (i % 3 == 2)
                    {
                        i2.AddToEnd(boxes[i]);
                    }
                    else
                    {
                        i1.AddToEnd(boxes[i]);
                    }
                }
                ti.AddToEnd(t1);
                ti.AddToEnd(t2);
                e.Tx.filter_blobs(new ICOORD(3000, 3000), tbs, k % 2 == 0);
                TO_BLOCK_IT di = new TO_BLOCK_IT(tbs);
                int idx = 0;
                for (di.MarkCyclePt(); !di.CycledList(); di.Forward(), ++idx)
                {
                    TO_BLOCK t = di.Data();
                    string b2 = baseName + ":fb" + N(idx);
                    Emit(output, b2, new List<string> { TbLine(t) });
                    BLOBNBOX_LIST[] lists = { t.blobs, t.noise_blobs, t.small_blobs, t.large_blobs };
                    string[] names = { "blobs", "noise", "small", "large" };
                    for (int i = 0; i < 4; ++i)
                    {
                        Emit(output, b2 + ":" + names[i], ShortLines(lists[i]));
                    }
                }
            }
        }
    }

    // ---- rows and words built from the blobs of a page ---------------------------------------------------

    // Rows of words from copies of pool[from, to): the sizes of rows and words, the x-height, the
    // baseline spline and the word flags are drawn from g.
    private static void BuildRows(BLOCK blk, List<C_BLOB> pool, int from, int to, ref Rng g)
    {
        float[] kScale = { 0.5f, 0.8f, 1.0f, 1.0f, 1.5f, 3.0f };
        ROW_IT row_it = new ROW_IT(blk.row_list());
        int pos = from;
        while (pos < to)
        {
            int rc = g.Range(2, 14);
            if (pos + rc > to)
            {
                rc = to - pos;
            }
            List<int> heights = new List<int>();
            int minl = 32767;
            int maxr = -32767;
            List<int> bottoms = new List<int>();
            for (int i = pos; i < pos + rc; ++i)
            {
                TBOX b = pool[i].bounding_box();
                heights.Add(b.height());
                bottoms.Add(b.bottom());
                minl = Math.Min(minl, (int)b.left());
                maxr = Math.Max(maxr, (int)b.right());
            }
            heights.Sort();
            bottoms.Sort();
            float xh_base = (float)Math.Max(heights[heights.Count / 2], 1);
            float x_height = xh_base * kScale[g.Ri(6)];
            int segs = g.Range(1, 3);
            int[] xs = new int[4];
            xs[0] = minl;
            for (int i = 1; i < segs; ++i)
            {
                xs[i] = minl + (maxr - minl) * i / segs;
            }
            xs[segs] = maxr + 1;
            double[] co = new double[9];
            for (int i = 0; i < segs; ++i)
            {
                co[i * 3] = g.Ri(3) == 0 ? 1e-5 * g.Range(-5, 5) : 0.0;
                co[i * 3 + 1] = (double)(float)(g.Range(-3, 3) * 0.002f);
                co[i * 3 + 2] = (double)(float)(bottoms[bottoms.Count / 2] + g.Range(-3, 3));
            }
            int kern = g.Range(1, 5);
            int space = g.Range(5, 15);
            ROW row = new ROW(segs, xs, co, x_height, x_height / 2.0f, x_height / 4.0f, (short)kern, (short)space);
            WERD_IT word_it = new WERD_IT(row.word_list());
            int wp = pos;
            while (wp < pos + rc)
            {
                int wc = g.Range(1, 5);
                if (wp + wc > pos + rc)
                {
                    wc = pos + rc - wp;
                }
                C_BLOB_LIST bl = new C_BLOB_LIST();
                C_BLOB_IT bi = new C_BLOB_IT(bl);
                for (int i = wp; i < wp + wc; ++i)
                {
                    bi.AddToEnd(C_BLOB.deep_copy(pool[i]));
                }
                WERD w = new WERD(bl, (byte)g.Ri(3), null);
                if (g.Ri(10) == 0)
                {
                    w.set_flag(WERD_FLAGS.W_DONT_CHOP, true);
                }
                if (g.Ri(10) == 0)
                {
                    w.set_flag(WERD_FLAGS.W_REP_CHAR, true);
                }
                if (g.Ri(3) == 0)
                {
                    w.set_flag(WERD_FLAGS.W_FUZZY_NON, true);
                }
                word_it.AddToEnd(w);
                wp += wc;
            }
            row.recalc_bounding_box();
            row_it.AddToEnd(row);
            pos += rc;
        }
    }

    // Four blocks over the pool: a text block with rows, image blocks without rows and with one empty
    // row, a second text block and an empty text block.
    private static BLOCK_LIST BuildBlocks(int w, int h, List<C_BLOB> pool, ref Rng g)
    {
        BLOCK_LIST blocks = new BLOCK_LIST();
        BLOCK_IT it = new BLOCK_IT(blocks);
        int n = pool.Count;
        BLOCK a = new BLOCK("", true, 0, 0, 0, 0, (short)w, (short)h);
        a.pdblk.set_poly_block(new POLY_BLOCK(MkBox(0, 0, w, h), PolyBlockType.PT_FLOWING_TEXT));
        BuildRows(a, pool, 0, n / 2, ref g);
        it.AddToEnd(a);
        BLOCK img = new BLOCK("", true, 0, 0, 5, 5, (short)(w / 2), (short)(h / 2));
        img.pdblk.set_poly_block(new POLY_BLOCK(MkBox(5, 5, w / 2, h / 2), PolyBlockType.PT_FLOWING_IMAGE));
        it.AddToEnd(img);
        BLOCK img1 = new BLOCK("", true, 0, 0, 7, 9, (short)(w / 3), (short)(h / 3));
        img1.pdblk.set_poly_block(new POLY_BLOCK(MkBox(7, 9, w / 3, h / 3), PolyBlockType.PT_HORZ_LINE));
        {
            int[] xs = { 7, 20 };
            double[] co = { 0.0, 0.0, 9.0 };
            ROW_IT ri = new ROW_IT(img1.row_list());
            ri.AddToEnd(new ROW(1, xs, co, 5.0f, 2.0f, 1.0f, 1, 4));
        }
        it.AddToEnd(img1);
        BLOCK b = new BLOCK("", true, 0, 0, 0, 0, (short)w, (short)h);
        BuildRows(b, pool, n / 2, n, ref g);
        it.AddToEnd(b);
        BLOCK empty = new BLOCK("", true, 0, 0, 0, 0, 10, 10);
        it.AddToEnd(empty);
        return blocks;
    }

    private static List<ROW> AllRows(BLOCK_LIST blocks)
    {
        List<ROW> v = new List<ROW>();
        BLOCK_IT bi = new BLOCK_IT(blocks);
        for (bi.MarkCyclePt(); !bi.CycledList(); bi.Forward())
        {
            ROW_IT ri = new ROW_IT(bi.Data().row_list());
            for (ri.MarkCyclePt(); !ri.CycledList(); ri.Forward())
            {
                v.Add(ri.Data());
            }
        }
        return v;
    }

    private static Rng RowsRng(ulong s0)
    {
        Rng g = new Rng { state = s0 };
        g.Next();
        g.Next();
        return g;
    }

    private static void RunRows(List<string> output, string name, int w, int h, List<C_BLOB> pool, ulong seed)
    {
        // At most this many blobs: the dumps of the whole page are large.
        List<C_BLOB> sub = pool.GetRange(0, Math.Min(pool.Count, 1200));
        (string, string)[] kHfract = { ("textord_noise_hfract", "0.1") };
        (string, string)[] kStrict =
        {
            ("textord_noise_sizelimit", "0.8"), ("textord_noise_normratio", "0.7"),
            ("textord_noise_sncount", "3"), ("textord_noise_sizefraction", "5"),
            ("textord_noise_translimit", "6"),
        };
        for (int c = 0; c < 4; ++c)
        {
            string baseName = name + ":rc" + N(c);
            ulong s0 = unchecked(seed * 0x9E3779B97F4A7C15UL + 0x7777UL + (ulong)c);
            (string, string)[] settings = (c % 2 == 0) ? kHfract : kStrict;
            Engine e = new Engine(settings);
            // clean_small_noise_from_words on every row.
            {
                Rng g = RowsRng(s0);
                BLOCK_LIST blocks = BuildBlocks(w, h, sub, ref g);
                Emit(output, baseName + ":small0", BlocksLines(blocks));
                foreach (ROW r in AllRows(blocks))
                {
                    e.Tx.clean_small_noise_from_words(r);
                }
                Emit(output, baseName + ":small", BlocksLines(blocks));
            }
            // row_is_noise with several x-heights and clean_noise_from_row.
            {
                Rng g = RowsRng(s0);
                BLOCK_LIST blocks = BuildBlocks(w, h, sub, ref g);
                List<string> l = new List<string>();
                foreach (ROW r in AllRows(blocks))
                {
                    string t = "N";
                    float[] mult = { 0.4f, 0.7f, 1.0f, 1.6f, 2.5f };
                    foreach (float m in mult)
                    {
                        t += " " + B(e.Tx.row_is_noise(r, r.x_height() * m));
                    }
                    t += " " + B(e.Tx.clean_noise_from_row(r));
                    l.Add(t);
                }
                Emit(output, baseName + ":noise", l);
            }
            // clean_noise_from_words.
            {
                Rng g = RowsRng(s0);
                BLOCK_LIST blocks = BuildBlocks(w, h, sub, ref g);
                foreach (ROW r in AllRows(blocks))
                {
                    e.Tx.clean_noise_from_words(r);
                }
                Emit(output, baseName + ":words", BlocksLines(blocks));
            }
            // tweak_row_baseline.
            {
                double[,] kShift = { { 0.3, 0.2 }, { 0.0, 0.0 }, { 1.0, 0.5 }, { 0.5, 9.99 } };
                for (int t = 0; t < 4; ++t)
                {
                    Rng g = RowsRng(s0);
                    BLOCK_LIST blocks = BuildBlocks(w, h, sub, ref g);
                    foreach (ROW r in AllRows(blocks))
                    {
                        TextordClass.tweak_row_baseline(r, kShift[t, 0], kShift[t, 1]);
                    }
                    Emit(output, baseName + ":tweak" + N(t), BlocksLines(blocks));
                }
            }
        }
        // cleanup_blocks with several parameter sets.
        (bool, (string, string)[])[] cases =
        {
            (true, kNoSettings),
            (false, kNoSettings),
            (true, new[] { ("textord_noise_rejrows", "0"), ("textord_blshift_maxshift", "0.3"),
                           ("textord_blshift_xfraction", "0.2") }),
            (true, new[] { ("textord_noise_rejwords", "0"), ("textord_blshift_maxshift", "-1") }),
            (true, new[] { ("textord_noise_sizelimit", "0.8"), ("textord_noise_normratio", "0.7"),
                           ("textord_blshift_maxshift", "0.5"), ("textord_blshift_xfraction", "0.1"),
                           ("textord_noise_hfract", "0.1") }),
            (true, new[] { ("textord_no_rejects", "1"), ("textord_noise_hfract", "0.1") }),
        };
        for (int c = 0; c < cases.Length; ++c)
        {
            Rng g = new Rng { state = unchecked(seed * 0x9E3779B97F4A7C15UL + 0x8888UL) };
            g.Next();
            g.Next();
            Engine e = new Engine(cases[c].Item2);
            BLOCK_LIST blocks = BuildBlocks(w, h, sub, ref g);
            e.Tx.cleanup_blocks(cases[c].Item1, blocks);
            Emit(output, name + ":cb" + N(c), BlocksLines(blocks));
        }
    }

    // ---- TransferDiacriticsToBlockGroups ------------------------------------------------------------------

    private static void RunDiacritics(List<string> output, string name, int w, int h, List<C_BLOB> pool,
                                      ulong seed)
    {
        List<int> heights = new List<int>();
        foreach (C_BLOB b in pool)
        {
            heights.Add(b.bounding_box().height());
        }
        if (heights.Count == 0)
        {
            return;
        }
        heights.Sort();
        int thr = heights[heights.Count / 2] / 2;
        List<C_BLOB> big = new List<C_BLOB>();
        List<C_BLOB> small = new List<C_BLOB>();
        foreach (C_BLOB b in pool)
        {
            if (b.bounding_box().height() > thr)
            {
                big.Add(b);
            }
            else
            {
                small.Add(b);
            }
        }
        if (big.Count > 900)
        {
            big.RemoveRange(900, big.Count - 900);
        }
        if (small.Count > 400)
        {
            small.RemoveRange(400, small.Count - 400);
        }
        FCOORD[] kRot =
        {
            new FCOORD(1.0f, 0.0f), new FCOORD(0.0f, 1.0f), new FCOORD(0.0f, -1.0f),
            new FCOORD(-1.0f, 0.0f), new FCOORD(1.0f, 0.003f), new FCOORD(0.003f, 1.0f),
        };
        for (int c = 0; c < 4; ++c)
        {
            Rng g = new Rng { state = unchecked(seed * 0x9E3779B97F4A7C15UL + 0x9999UL + (ulong)c) };
            g.Next();
            g.Next();
            Engine e = new Engine(kNoSettings);
            BLOCK_LIST blocks = new BLOCK_LIST();
            BLOCK_IT bit = new BLOCK_IT(blocks);
            int nblocks = g.Range(2, 4);
            int per = big.Count / nblocks;
            for (int bk = 0; bk < nblocks; ++bk)
            {
                int margin = g.Range(0, 30);
                BLOCK blk = new BLOCK("", true, 0, 0, (short)Math.Max(0, bk * w / nblocks - margin), 0,
                                      (short)Math.Min(32000, (bk + 1) * w / nblocks + margin), (short)h);
                if (g.Ri(4) == 0)
                {
                    blk.pdblk.set_poly_block(new POLY_BLOCK(blk.pdblk.bounding_box(), PolyBlockType.PT_FLOWING_IMAGE));
                }
                else if (g.Ri(3) == 0)
                {
                    blk.pdblk.set_poly_block(new POLY_BLOCK(blk.pdblk.bounding_box(), PolyBlockType.PT_HEADING_TEXT));
                }
                blk.set_xheight(g.Range(4, 40));
                blk.set_re_rotation(kRot[g.Ri(6)]);
                BuildRows(blk, big, bk * per, (bk + 1) * per, ref g);
                bit.AddToEnd(blk);
            }
            BLOBNBOX_LIST diac = new BLOBNBOX_LIST();
            BLOBNBOX_IT di = new BLOBNBOX_IT(diac);
            foreach (C_BLOB b in small)
            {
                di.AddToEnd(new BLOBNBOX(C_BLOB.deep_copy(b)));
            }
            e.Tx.TransferDiacriticsToBlockGroups(diac, blocks);
            List<string> l = new List<string>();
            int idx = 0;
            BLOCK_IT bi = new BLOCK_IT(blocks);
            for (bi.MarkCyclePt(); !bi.CycledList(); bi.Forward())
            {
                ROW_IT ri = new ROW_IT(bi.Data().row_list());
                for (ri.MarkCyclePt(); !ri.CycledList(); ri.Forward())
                {
                    WERD_IT wi = new WERD_IT(ri.Data().word_list());
                    for (wi.MarkCyclePt(); !wi.CycledList(); wi.Forward(), ++idx)
                    {
                        WERD wd = wi.Data();
                        if (wd.rej_cblob_list().Length() > 0)
                        {
                            l.Add("D " + N(idx) + " " + N(wd.rej_cblob_list().Length()) + " " +
                                  Hex64(CblobsHash(wd.rej_cblob_list())));
                        }
                    }
                }
            }
            l.Add("words " + N(idx));
            Emit(output, name + ":dia" + N(c), l);
        }
    }

    // ---- BBGrid and GridSearch ---------------------------------------------------------------------------------

    private static void RunBbgrid(List<string> output)
    {
        int[] kGridSizes = { 20, 50, 100, 37, 300, 16 };
        const int W = 1000;
        const int H = 800;
        for (int sc = 0; sc < 6; ++sc)
        {
            Rng g = new Rng { state = unchecked(0xB0B0UL + (ulong)sc * 7919UL) };
            g.Next();
            g.Next();
            int n = 20 + g.Ri(80);
            List<WordWithBox> boxes = new List<WordWithBox>();
            Dictionary<WordWithBox, int> idx = new Dictionary<WordWithBox, int>();
            for (int i = 0; i < n; ++i)
            {
                int l0 = g.Range(0, W - 5);
                int b0 = g.Range(0, H - 5);
                int w0 = g.Range(3, 120);
                int h0 = g.Range(3, 60);
                TBOX bx = MkBox(l0, b0, Math.Min(l0 + w0, W + 50), Math.Min(b0 + h0, H + 50));
                C_BLOB_LIST bl = new C_BLOB_LIST();
                C_BLOB_IT bi = new C_BLOB_IT(bl);
                bi.AddAfterThenMove(C_BLOB.FakeBlob(bx));
                WERD wd = new WERD(bl, 0, null);
                WordWithBox wb = new WordWithBox(wd);
                idx[wb] = i;
                boxes.Add(wb);
            }
            BBGrid<WordWithBox> grid = new BBGrid<WordWithBox>(kGridSizes[sc], new ICOORD(0, 0), new ICOORD(W, H));
            List<string> info = new List<string>();
            info.Add("grid " + N(grid.gridwidth()) + " " + N(grid.gridheight()) + " " + N(grid.gridsize()));
            foreach (WordWithBox wb in boxes)
            {
                bool hs = g.Ri(2) != 0;
                bool vs = g.Ri(2) != 0;
                grid.InsertBBox(hs, vs, wb);
            }
            grid.AssertNoDuplicates();
            Emit(output, "bbgrid" + N(sc) + ":init", info);

            string Run(GridSearch<WordWithBox> s, int kind, bool flag, bool removeThird)
            {
                ulong h = kBasis;
                int count = 0;
                for (; ; )
                {
                    WordWithBox? r;
                    switch (kind)
                    {
                        case 0: r = s.NextFullSearch(); break;
                        case 1: r = s.NextRadSearch(); break;
                        case 2: r = s.NextSideSearch(flag); break;
                        case 3: r = s.NextVerticalSearch(flag); break;
                        default: r = s.NextRectSearch(); break;
                    }
                    if (r == null)
                    {
                        break;
                    }
                    ++count;
                    Mix(ref h, idx[r]);
                    Mix(ref h, s.GridX());
                    Mix(ref h, s.GridY());
                    if (kind == 0)
                    {
                        Mix(ref h, s.ReturnedSeedElement() ? 1 : 0);
                    }
                    if (removeThird && count % 3 == 0)
                    {
                        s.RemoveBBox();
                        Mix(ref h, 99);
                    }
                    if (count > 5000)
                    {
                        break;
                    }
                }
                return N(count) + " " + Hex64(h);
            }

            List<string> l = new List<string>();
            {
                GridSearch<WordWithBox> s = new GridSearch<WordWithBox>(grid);
                s.StartFullSearch();
                l.Add("full " + Run(s, 0, false, false));
            }
            for (int q = 0; q < 12; ++q)
            {
                int x0 = g.Range(0, W);
                int y0 = g.Range(0, H);
                int x1 = x0 + g.Range(0, 300);
                int y1 = y0 + g.Range(0, 200);
                bool uniq = g.Ri(2) != 0;
                GridSearch<WordWithBox> s = new GridSearch<WordWithBox>(grid);
                s.SetUniqueMode(uniq);
                s.StartRectSearch(MkBox(x0, y0, x1, y1));
                l.Add("rect " + N(x0) + " " + N(y0) + " " + N(x1) + " " + N(y1) + " " + B(uniq) + " " +
                      Run(s, 4, false, false));
                l.Add("empty " + B(grid.RectangleEmpty(MkBox(x0, y0, x1, y1))));
            }
            for (int q = 0; q < 6; ++q)
            {
                int x = g.Range(-20, W + 20);
                int y = g.Range(-20, H + 20);
                int rad = g.Range(0, 4);
                bool uniq = g.Ri(2) != 0;
                GridSearch<WordWithBox> s = new GridSearch<WordWithBox>(grid);
                s.SetUniqueMode(uniq);
                s.StartRadSearch(x, y, rad);
                l.Add("rad " + N(x) + " " + N(y) + " " + N(rad) + " " + B(uniq) + " " + Run(s, 1, false, false));
            }
            for (int q = 0; q < 8; ++q)
            {
                int x = g.Range(0, W);
                int ymin = g.Range(0, H);
                int ymax = ymin + g.Range(0, 120);
                bool rtl = g.Ri(2) != 0;
                bool uniq = g.Ri(2) != 0;
                GridSearch<WordWithBox> s = new GridSearch<WordWithBox>(grid);
                s.SetUniqueMode(uniq);
                s.StartSideSearch(x, ymin, ymax);
                l.Add("side " + N(x) + " " + N(ymin) + " " + N(ymax) + " " + B(rtl) + B(uniq) + " " +
                      Run(s, 2, rtl, false));
            }
            for (int q = 0; q < 8; ++q)
            {
                int xmin = g.Range(0, W);
                int xmax = xmin + g.Range(0, 150);
                int y = g.Range(0, H);
                bool ttb = g.Ri(2) != 0;
                bool uniq = g.Ri(2) != 0;
                GridSearch<WordWithBox> s = new GridSearch<WordWithBox>(grid);
                s.SetUniqueMode(uniq);
                s.StartVerticalSearch(xmin, xmax, y);
                l.Add("vert " + N(xmin) + " " + N(xmax) + " " + N(y) + " " + B(ttb) + B(uniq) + " " +
                      Run(s, 3, ttb, false));
            }
            // Removal through the search.
            {
                GridSearch<WordWithBox> s = new GridSearch<WordWithBox>(grid);
                s.StartFullSearch();
                l.Add("fullrm " + Run(s, 0, false, true));
                GridSearch<WordWithBox> s2 = new GridSearch<WordWithBox>(grid);
                s2.StartFullSearch();
                l.Add("full2 " + Run(s2, 0, false, false));
                GridSearch<WordWithBox> s3 = new GridSearch<WordWithBox>(grid);
                s3.StartRectSearch(MkBox(0, 0, W, H));
                l.Add("rectrm " + Run(s3, 4, false, true));
                s3.RepositionIterator();
                grid.AssertNoDuplicates();
            }
            // RemoveBBox of the grid, then Clear.
            {
                int removed = 0;
                for (int i = 0; i < boxes.Count; i += 4)
                {
                    grid.RemoveBBox(boxes[i]);
                    ++removed;
                }
                GridSearch<WordWithBox> s = new GridSearch<WordWithBox>(grid);
                s.StartFullSearch();
                l.Add("removed " + N(removed) + " " + Run(s, 0, false, false));
                grid.Clear();
                GridSearch<WordWithBox> s2 = new GridSearch<WordWithBox>(grid);
                s2.StartFullSearch();
                l.Add("cleared " + Run(s2, 0, false, false));
            }
            // InsertPixPtBBox on a small pix.
            {
                int pw = Math.Min(grid.gridwidth() - 1, 5);
                int ph = Math.Min(grid.gridheight() - 1, 4);
                Pix p = Pix.Create(pw, ph, 1);
                for (int y = 0; y < ph; ++y)
                {
                    for (int x = 0; x < pw; ++x)
                    {
                        p.SetPixel(x, y, (x * 3 + y * 5) % 3 == 0 ? 1u : 0u);
                    }
                }
                grid.InsertPixPtBBox(1, 1, new Image(p), boxes[0]);
                grid.InsertPixPtBBox(0, 0, new Image(p), boxes[1]);
                GridSearch<WordWithBox> s = new GridSearch<WordWithBox>(grid);
                s.StartRectSearch(MkBox(0, 0, W, H));
                l.Add("pix " + Run(s, 4, false, false));
            }
            Emit(output, "bbgrid" + N(sc) + ":search", l);
        }
    }

    // ---- CleanupSingleRowResult ----------------------------------------------------------------------------------

    // Page results of blocks with several rows of words; every word gets a best choice with a random
    // certainty (with ties), and the single row result is cleaned up.
    private static void RunCleanupSingle(List<string> output)
    {
        PageSegMode[] kModes =
        {
            PageSegMode.PSM_SINGLE_LINE, PageSegMode.PSM_SINGLE_WORD, PageSegMode.PSM_AUTO,
            PageSegMode.PSM_SPARSE_TEXT, PageSegMode.PSM_SINGLE_BLOCK, PageSegMode.PSM_RAW_LINE,
            PageSegMode.PSM_SINGLE_CHAR,
        };
        UNICHARSET us = new UNICHARSET();
        for (int sc = 0; sc < 28; ++sc)
        {
            Rng g = new Rng { state = unchecked(0xC1EAUL + (ulong)sc * 131UL) };
            g.Next();
            g.Next();
            Engine e = new Engine(kNoSettings);
            PageSegMode psm = kModes[sc % 7];
            BLOCK_LIST blocks = new BLOCK_LIST();
            BLOCK_IT bit = new BLOCK_IT(blocks);
            int nb = g.Range(1, 3);
            for (int b = 0; b < nb; ++b)
            {
                BLOCK blk = new BLOCK("", true, 0, 0, 0, (short)(b * 100), 200, (short)(b * 100 + 90));
                ROW_IT ri = new ROW_IT(blk.row_list());
                int nr = g.Range(1, 5);
                for (int r = 0; r < nr; ++r)
                {
                    int[] xs = { 0, 200 };
                    double[] co = { 0.0, 0.0, (double)(b * 100 + r * 15) };
                    ROW row = new ROW(1, xs, co, 10.0f, 3.0f, 3.0f, 1, 5);
                    WERD_IT wi = new WERD_IT(row.word_list());
                    int nw = g.Range(1, 3);
                    for (int w = 0; w < nw; ++w)
                    {
                        C_BLOB_LIST bl = new C_BLOB_LIST();
                        C_BLOB_IT bi = new C_BLOB_IT(bl);
                        int x = 5 + w * 40;
                        bi.AddAfterThenMove(C_BLOB.FakeBlob(MkBox(x, b * 100 + r * 15, x + 20, b * 100 + r * 15 + 10)));
                        wi.AddToEnd(new WERD(bl, 0, null));
                    }
                    row.recalc_bounding_box();
                    ri.AddToEnd(row);
                }
                bit.AddToEnd(blk);
            }
            PAGE_RES pr = new PAGE_RES(false, blocks, new StrongBox<WERD_CHOICE?>(null));
            PAGE_RES_IT it = new PAGE_RES_IT(pr);
            for (it.restart_page(); it.word() != null; it.forward())
            {
                WERD_CHOICE wc = new WERD_CHOICE(us);
                // Every second set of seven modes has the same certainty everywhere: the rows tie.
                if ((sc / 7) % 2 == 1)
                {
                    wc.set_certainty(-2.5f);
                }
                else
                {
                    wc.set_certainty(-(float)g.Range(0, 40) / 4.0f);
                }
                it.word()!.best_choice = wc;
            }
            List<string> l = new List<string>();
            void Dump(string when)
            {
                PAGE_RES_IT di = new PAGE_RES_IT(pr);
                ROW_RES? lastRow = null;
                int rowIdx = -1;
                string t = when + " psm " + N((int)psm);
                List<string> words = new List<string>();
                for (di.restart_page(); di.word() != null; di.forward())
                {
                    if (!ReferenceEquals(di.row(), lastRow))
                    {
                        lastRow = di.row();
                        ++rowIdx;
                    }
                    words.Add("w " + N(rowIdx) + " " + F(di.word()!.best_choice!.certainty()));
                }
                l.Add(t + " words " + N(words.Count));
                l.AddRange(words);
            }
            Dump("before");
            e.Tx.CleanupSingleRowResult(psm, pr);
            Dump("after");
            Emit(output, "cleanup" + N(sc), l);
        }
    }

    // ---- the scenario of one image --------------------------------------------------------------------------------

    private static List<string> RunImage(string key, Pix bin, ulong seed)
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

        // The outlines and blobs of the default extraction.
        BLOCK blk = FullBlock(pg.w, pg.h);
        new EdgBlob(new LstmParams().GlobalParams).extract_edges(pg.img, blk);
        List<C_BLOB> good = ListBlobs(blk.blob_list());
        List<C_BLOB> bad = ListBlobs(blk.reject_blobs());
        output.Add("blobs " + N(good.Count) + " " + N(bad.Count));
        {
            List<string> l = new List<string>();
            foreach (C_BLOB b in good)
            {
                l.Add("G " + BoxText(b.bounding_box()) + " " + Hex64(BlobHash(b)));
            }
            foreach (C_BLOB b in bad)
            {
                l.Add("J " + BoxText(b.bounding_box()) + " " + Hex64(BlobHash(b)));
            }
            Emit(output, "extract", l);
        }
        RunExtract(output, "extract_new", pg, kTextordSettings);
        RunExtract(output, "extract_fix", pg, kEdgeSettingsFix);
        RunExtract(output, "extract_cx", pg, kEdgeSettingsNew);
        RunStrokes(output, "strokes_good", pg, good);
        RunStrokes(output, "strokes_bad", pg, bad);

        RunFindComponents(output, "fc_plain", pg, 0, kNoSettings);
        RunFindComponents(output, "fc_text", pg, 1, kNoSettings);
        RunFindComponents(output, "fc_image", pg, 2, kNoSettings);
        RunFindComponents(output, "fc_two", pg, 3, kNoSettings);
        RunFindComponents(output, "fc_params", pg, 0, kTextordSettings);
        RunFindComponents(output, "fc_fix", pg, 0, kEdgeSettingsFix);
        RunFindComponents(output, "fc_cx", pg, 0, kEdgeSettingsNew);
        RunFindComponents(output, "fc_three", pg, 5, kNoSettings);

        RunTpage(output, "tp_block", pg, PageSegMode.PSM_SINGLE_BLOCK, false, false, false);
        RunTpage(output, "tp_vert", pg, PageSegMode.PSM_SINGLE_BLOCK_VERT_TEXT, false, true, true);
        RunTpage(output, "tp_line", pg, PageSegMode.PSM_SINGLE_LINE, false, true, false);
        RunTpage(output, "tp_word", pg, PageSegMode.PSM_SINGLE_WORD, false, false, false);
        RunTpage(output, "tp_char", pg, PageSegMode.PSM_SINGLE_CHAR, false, true, true);
        RunTpage(output, "tp_raw", pg, PageSegMode.PSM_RAW_LINE, false, false, false);
        RunTpage(output, "tp_auto", pg, PageSegMode.PSM_AUTO, true, true, true);
        RunTpage(output, "tp_sparse", pg, PageSegMode.PSM_SPARSE_TEXT, true, false, false);

        RunFilterNoise(output, "fnb", good, seed);
        RunRows(output, "rows", pg.w, pg.h, good, seed);
        RunDiacritics(output, "dia", pg.w, pg.h, good, seed);
        output.Add("ENDIMAGE");
        return output;
    }

    // ---- standalone cases ------------------------------------------------------------------------------------------

    private static List<string> RunStandalone()
    {
        List<string> output = new List<string>();
        // An image that is too wide: find_components returns at once.
        {
            Engine e = new Engine(kNoSettings);
            Pix wide = Pix.Create(32768, 3, 1);
            BLOCK_LIST blocks = new BLOCK_LIST();
            BLOCK_IT bi = new BLOCK_IT(blocks);
            bi.AddToEnd(new BLOCK("", true, 0, 0, 0, 0, 100, 3));
            TO_BLOCK_LIST tbs = new TO_BLOCK_LIST();
            e.Tx.find_components(new Image(wide), blocks, tbs);
            Pix tall = Pix.Create(3, 32768, 1);
            e.Tx.find_components(new Image(tall), blocks, tbs);
            Emit(output, "toolarge", new List<string> { "to_blocks " + N(tbs.Length()) });
        }
        RunBbgrid(output);
        RunCleanupSingle(output);
        // The global parameters of tovars.cpp.
        {
            Tovars tv = new Tovars(new LstmParams().GlobalParams);
            List<string> l = new List<string>();
            l.Add("b " + B(tv.textord_show_initial_words) + B(tv.textord_blocksall_fixed) +
                  B(tv.textord_blocksall_prop) + B(tv.textord_pitch_scalebigwords));
            l.Add("i " + N(tv.textord_dotmatrix_gap) + " " + N(tv.textord_debug_block) + " " +
                  N(tv.textord_pitch_range) + " " + N(tv.textord_words_veto_power));
            l.Add("textord_wordstats_smooth_factor " + Hex64(DBits(tv.textord_wordstats_smooth_factor)));
            l.Add("textord_words_maxspace " + Hex64(DBits(tv.textord_words_maxspace)));
            l.Add("textord_words_default_maxspace " + Hex64(DBits(tv.textord_words_default_maxspace)));
            l.Add("textord_words_default_minspace " + Hex64(DBits(tv.textord_words_default_minspace)));
            l.Add("textord_words_min_minspace " + Hex64(DBits(tv.textord_words_min_minspace)));
            l.Add("textord_words_default_nonspace " + Hex64(DBits(tv.textord_words_default_nonspace)));
            l.Add("textord_words_initial_lower " + Hex64(DBits(tv.textord_words_initial_lower)));
            l.Add("textord_words_initial_upper " + Hex64(DBits(tv.textord_words_initial_upper)));
            l.Add("textord_words_minlarge " + Hex64(DBits(tv.textord_words_minlarge)));
            l.Add("textord_words_pitchsd_threshold " + Hex64(DBits(tv.textord_words_pitchsd_threshold)));
            l.Add("textord_words_def_fixed " + Hex64(DBits(tv.textord_words_def_fixed)));
            l.Add("textord_words_def_prop " + Hex64(DBits(tv.textord_words_def_prop)));
            l.Add("textord_pitch_rowsimilarity " + Hex64(DBits(tv.textord_pitch_rowsimilarity)));
            l.Add("words_initial_lower " + Hex64(DBits(tv.words_initial_lower)));
            l.Add("words_initial_upper " + Hex64(DBits(tv.words_initial_upper)));
            l.Add("words_default_prop_nonspace " + Hex64(DBits(tv.words_default_prop_nonspace)));
            l.Add("words_default_fixed_space " + Hex64(DBits(tv.words_default_fixed_space)));
            l.Add("words_default_fixed_limit " + Hex64(DBits(tv.words_default_fixed_limit)));
            l.Add("textord_words_definite_spread " + Hex64(DBits(tv.textord_words_definite_spread)));
            l.Add("textord_spacesize_ratioprop " + Hex64(DBits(tv.textord_spacesize_ratioprop)));
            l.Add("textord_fpiqr_ratio " + Hex64(DBits(tv.textord_fpiqr_ratio)));
            l.Add("textord_max_pitch_iqr " + Hex64(DBits(tv.textord_max_pitch_iqr)));
            Emit(output, "tovars", l);
        }
        // Parameter defaults of Textord.
        {
            Engine e = new Engine(kNoSettings);
            TextordClass tx = e.Tx;
            List<string> l = new List<string>();
            l.Add("i " + N(tx.textord_max_noise_size) + " " + N(tx.textord_baseline_debug) + " " +
                  N(tx.textord_noise_sizefraction) + " " + N(tx.textord_noise_translimit) + " " +
                  N(tx.textord_noise_sncount) + " " + N(tx.tosp_debug_level) + " " +
                  N(tx.tosp_enough_space_samples_for_median) + " " + N(tx.tosp_redo_kern_limit) + " " +
                  N(tx.tosp_few_samples) + " " + N(tx.tosp_short_row) + " " + N(tx.tosp_sanity_method));
            l.Add("d " + Hex64(DBits(tx.textord_noise_area_ratio)) + " " +
                  Hex64(DBits(tx.textord_initialx_ile)) + " " + Hex64(DBits(tx.textord_initialasc_ile)) +
                  " " + Hex64(DBits(tx.textord_noise_sizelimit)) + " " +
                  Hex64(DBits(tx.textord_noise_normratio)) + " " +
                  Hex64(DBits(tx.textord_noise_syfract)) + " " + Hex64(DBits(tx.textord_noise_sxfract)) +
                  " " + Hex64(DBits(tx.textord_noise_hfract)) + " " +
                  Hex64(DBits(tx.textord_noise_rowratio)) + " " +
                  Hex64(DBits(tx.textord_blshift_maxshift)) + " " +
                  Hex64(DBits(tx.textord_blshift_xfraction)) + " " +
                  Hex64(DBits(tx.tosp_old_sp_kn_th_factor)) + " " + Hex64(DBits(tx.tosp_narrow_fraction)) +
                  " " + Hex64(DBits(tx.tosp_narrow_aspect_ratio)) + " " +
                  Hex64(DBits(tx.tosp_wide_fraction)) + " " + Hex64(DBits(tx.tosp_gap_factor)) + " " +
                  Hex64(DBits(tx.tosp_ignore_very_big_gaps)) + " " + Hex64(DBits(tx.tosp_rep_space)) +
                  " " + Hex64(DBits(tx.tosp_pass_wide_fuzz_sp_to_context)));
            l.Add("b " + B(tx.textord_no_rejects) + B(tx.textord_show_blobs) + B(tx.textord_show_boxes) +
                  B(tx.textord_noise_rejwords) + B(tx.textord_noise_rejrows) + B(tx.textord_noise_debug) +
                  B(tx.textord_single_height_mode) + B(tx.tosp_old_to_method) +
                  B(tx.tosp_only_use_prop_rows) + B(tx.tosp_block_use_cert_spaces) +
                  B(tx.tosp_fuzzy_limit_all) + B(tx.tosp_flip_fuzz_kn_to_sp) + B(tx.tosp_improve_thresh));
            l.Add("c " + Hex64(DBits(CCStructBase.kDescenderFraction)) + " " +
                  Hex64(DBits(CCStructBase.kXHeightFraction)) + " " + Hex64(DBits(CCStructBase.kAscenderFraction)) +
                  " " + Hex64(DBits(CCStructBase.kXHeightCapRatio)));
            Emit(output, "textord_params", l);
        }
        return output;
    }

    private static string PixSummary(Pix? p)
    {
        if (p == null)
        {
            return "null";
        }
        int w = p.Width;
        int h = p.Height;
        ulong hh = kBasis;
        int count = 0;
        for (int y = 0; y < h; ++y)
        {
            for (int x = 0; x < w; ++x)
            {
                p.GetPixel(x, y, out uint v);
                Mix(ref hh, v);
                count += v != 0 ? 1 : 0;
            }
        }
        return N(w) + " " + N(h) + " " + N(count) + " " + Hex64(hh);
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
    public void TordMainMatchesNative()
    {
        string? expectedPath = Env("TESS_TORDMAIN_EXPECTED");
        string? reference = Env("TESS_TORDMAIN_REFERENCE");
        string? binarize = Env("TESS_BINARIZE_REFERENCE");
        if (expectedPath == null || reference == null || binarize == null)
        {
            Assert.False(IsCi(),
                "TESS_TORDMAIN_EXPECTED, TESS_TORDMAIN_REFERENCE and TESS_BINARIZE_REFERENCE must be set in CI.");
            return;
        }
        Assert.True(File.Exists(expectedPath), $"Missing tordmain reference: {expectedPath}");
        full = Env("TESS_TORDMAIN_FULL") != null;

        string[] expected = File.ReadAllLines(expectedPath);
        int pos = 0;
        int images = 0;
        int corpusImages = 0;
        int circles = 0;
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
            else if (line.StartsWith("CIRCLE ", StringComparison.Ordinal))
            {
                string[] t = line.Split(' ');
                string binPath = Path.Combine(reference, t[1]);
                Assert.True(File.Exists(binPath), $"Missing image {binPath}");
                Pix bin = Pix.Read(binPath);
                Assert.Equal(1, bin.Depth);
                Image? res = TesseractEngine.RemoveEnclosingCircle(new Image(bin));
                string actualLine = "CIRCLE " + t[1] + " " + N(bin.Width) + " " + N(bin.Height) + " " +
                                    PixSummary(res?.Pix);
                Compare(new List<string> { actualLine }, expected, ref pos, t[1]);
                circles++;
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
        Assert.True(circles >= 8, $"Only {circles} circle images in the reference.");
        if (IsCi())
        {
            // 7 pages and 8 blocks, thresholding method 0.
            Assert.Equal(15, corpusImages);
        }
        output.WriteLine($"images {images}, circle images {circles}, result lines {lines}");
    }
}
