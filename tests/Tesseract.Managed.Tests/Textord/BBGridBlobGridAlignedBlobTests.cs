// Differential test for textord/bbgrid (IntGrid, BBGrid and GridSearch in every mode, with the
// removals), textord/blobgrid (BlobGrid::InsertBlobList), textord/alignedblob (AlignedBlobParams,
// FindAlignedBlob, AlignTabs and FindVerticalAlignment) and textord/tabvector (FitVector) against
// the real upstream code (tests/native/m42/harness.cpp).
//
// The blobs of the corpus pages come from the port's find_components on the binarized pages of
// tools/reference/120-thresholding-image-references.sh (TESS_BINARIZE_REFERENCE). The synthetic
// layouts are made here with the same generator as the harness. Every scenario of the harness is
// repeated on the port and must write the identical lines. The scenario code is mirrored from the
// harness: keep both files in step.
//
// TESS_M42_EXPECTED names the harness output, TESS_M42_REFERENCE the reference directory. In CI a
// missing reference is a failure; locally the test is skipped. M42_FULL=1 (together with the
// harness variable M42_FULL) writes every line of every section, for debugging a mismatch.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;
using BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>.Iterator;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>;
using CCStructBase = Tesseract.CCStruct.CCStruct;
using TextordClass = Tesseract.Textord.Textord;
using TO_BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>.Iterator;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;
using Xunit;

namespace Tesseract.Tests.Textord;

public sealed class BBGridBlobGridAlignedBlobTests
{
    private const ulong kBasis = 14695981039346656037UL;
    private static bool full;

    // The generator of tests/native/stdalgo/harness.cpp.
    private sealed class Rng
    {
        private ulong state;

        internal Rng(ulong seed)
        {
            state = seed;
        }

        internal uint Next()
        {
            unchecked
            {
                state = state * 6364136223846793005UL + 1442695040888963407UL;
            }
            return (uint)(state >> 33);
        }

        internal int Ri(int n)
        {
            return (int)(Next() % (uint)n);
        }

        internal int Range(int lo, int hi)
        {
            return lo + Ri(hi - lo + 1);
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

    private static string Hex64(ulong v) => v.ToString("x16", CultureInfo.InvariantCulture);

    private static string N(long v) => v.ToString(CultureInfo.InvariantCulture);

    private static string B(bool v) => v ? "1" : "0";

    private static ulong DBits(double d) => BitConverter.DoubleToUInt64Bits(d);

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
            for (int i = 0; i < 12; i++)
            {
                output.Add(lines[i]);
            }
            for (int i = lines.Count - 4; i < lines.Count; i++)
            {
                output.Add(lines[i]);
            }
        }
    }

    private static string BoxText(TBOX b) => N(b.left()) + "," + N(b.bottom()) + "," + N(b.right()) + "," + N(b.top());

    private static TBOX MkBox(int l, int b, int r, int t)
    {
        return new TBOX((short)l, (short)b, (short)r, (short)t);
    }

    private static ulong IdsHash(List<int> ids)
    {
        ulong h = kBasis;
        foreach (int v in ids)
        {
            Mix(ref h, v);
        }
        return h;
    }

    private static string IdsLine(string label, List<int> ids)
    {
        return label + " " + N(ids.Count) + " " + Hex64(IdsHash(ids));
    }

    private static int IdxOf(Dictionary<BLOBNBOX, int> m, BLOBNBOX? b)
    {
        if (b == null)
        {
            return -1;
        }
        return m.TryGetValue(b, out int v) ? v : -2;
    }

    // The blobs of a list in list order.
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

    private static BLOBNBOX MakeBlob(TBOX box)
    {
        return new BLOBNBOX(C_BLOB.FakeBlob(box));
    }

    // Synthetic layout: columns of blobs, some aligned on their left edge, some ragged, with a few
    // stray blobs. The generator decides every size and place.
    private static void MakeSynthetic(int id, out int w, out int h, BLOBNBOX_LIST list)
    {
        w = 900 + 100 * id;
        h = 700 + 60 * id;
        Rng g = new Rng(unchecked(0x4D42UL + (ulong)id * 7919UL));
        g.Next();
        int columns = 2 + id;
        int count = 0;
        BLOBNBOX_IT it = new BLOBNBOX_IT(list);
        for (int c = 0; c < columns; c++)
        {
            int x0 = 40 + c * (w / (columns + 1));
            bool aligned = g.Ri(2) == 0;
            int y = 10 + g.Range(0, 20);
            while (y < h - 30 && count < 400)
            {
                int bh = g.Range(8, 40);
                int bw = g.Range(10, 120);
                int l = x0 + (aligned ? g.Range(0, 5) : g.Range(0, 30));
                int r = l + bw;
                if (r > w - 1)
                {
                    r = w - 1;
                }
                int t = Math.Min(y + bh, h - 1);
                it.AddAfterThenMove(MakeBlob(MkBox(l, y, r, t)));
                count++;
                y += bh + g.Range(4, 25);
            }
        }
        for (int i = 0; i < 12; i++)
        {
            int l = g.Range(0, w - 40);
            int b = g.Range(0, h - 40);
            int bw2 = g.Range(3, 30);
            int bh2 = g.Range(3, 30);
            it.AddAfterThenMove(MakeBlob(MkBox(l, b, l + bw2, b + bh2)));
        }
    }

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
    }

    // The blobs of find_components on the binarized page: one full block, the TO_BLOCK lists joined.
    private static void CorpusBlobs(Pix bin, int w, int h, BLOBNBOX_LIST all)
    {
        Engine e = new Engine();
        BLOCK_LIST blocks = new BLOCK_LIST();
        BLOCK_IT bit = new BLOCK_IT(blocks);
        bit.AddToEnd(new BLOCK("", true, 0, 0, 0, 0, (short)w, (short)h));
        TO_BLOCK_LIST tbs = new TO_BLOCK_LIST();
        e.Tx.find_components(new Image(bin), blocks, tbs);
        BLOBNBOX_IT outIt = new BLOBNBOX_IT(all);
        TO_BLOCK_IT tb = new TO_BLOCK_IT(tbs);
        for (tb.MarkCyclePt(); !tb.CycledList(); tb.Forward())
        {
            outIt.AddListAfter(tb.Data().blobs);
        }
    }

    // The tab state of one blob, from the generator. Saved once and applied before every call.
    private sealed class TabState
    {
        internal TabType lt;
        internal TabType rt;
        internal int lrule;
        internal int rrule;
        internal int lcross;
        internal int rcross;
        internal bool lleader;
        internal bool rleader;
    }

    private static readonly TabType[] kTabTypes = { TabType.TT_NONE, TabType.TT_MAYBE_RAGGED, TabType.TT_MAYBE_ALIGNED, TabType.TT_CONFIRMED };

    private static TabType PickType(Rng g)
    {
        return kTabTypes[g.Ri(4)];
    }

    private static List<TabState> MakeTabStates(List<BLOBNBOX> blobs, ulong seed)
    {
        List<TabState> states = new List<TabState>();
        Rng g = new Rng(seed);
        g.Next();
        foreach (BLOBNBOX b in blobs)
        {
            TBOX box = b.bounding_box();
            TabState s = new TabState();
            s.lt = PickType(g);
            s.rt = PickType(g);
            s.lrule = box.left() - g.Range(0, 40);
            s.rrule = box.right() + g.Range(0, 40);
            s.lcross = box.left() - g.Range(0, 20);
            s.rcross = box.right() + g.Range(0, 20);
            s.lleader = g.Ri(9) == 0;
            s.rleader = g.Ri(9) == 0;
            states.Add(s);
        }
        return states;
    }

    private static void ApplyTabStates(List<BLOBNBOX> blobs, List<TabState> states)
    {
        for (int i = 0; i < blobs.Count; i++)
        {
            BLOBNBOX b = blobs[i];
            TabState s = states[i];
            b.set_left_tab_type(s.lt);
            b.set_right_tab_type(s.rt);
            b.set_left_rule(s.lrule);
            b.set_right_rule(s.rrule);
            b.set_left_crossing_rule(s.lcross);
            b.set_right_crossing_rule(s.rcross);
            b.set_leader_on_left(s.lleader);
            b.set_leader_on_right(s.rleader);
        }
    }

    // The parameter sets of the alignment checks, as the tab finder builds them.
    private static List<AlignedBlobParams> AlignmentParams()
    {
        List<AlignedBlobParams> v = new List<AlignedBlobParams>();
        v.Add(new AlignedBlobParams(0, 1000, 12));
        v.Add(new AlignedBlobParams(40, 1000, 25));
        v.Add(new AlignedBlobParams(0, 1000, 20, 3, 2, 300, TabAlignment.TA_LEFT_ALIGNED));
        v.Add(new AlignedBlobParams(0, 1000, 20, 3, 2, 300, TabAlignment.TA_LEFT_RAGGED));
        v.Add(new AlignedBlobParams(0, 1000, 20, 3, 2, 300, TabAlignment.TA_RIGHT_ALIGNED));
        v.Add(new AlignedBlobParams(0, 1000, 20, 3, 2, 300, TabAlignment.TA_RIGHT_RAGGED));
        v.Add(new AlignedBlobParams(-30, 900, 14, 5, 4, 200, TabAlignment.TA_RIGHT_RAGGED));
        v.Add(new AlignedBlobParams(100, 40000, 16, 4, 3, 150, TabAlignment.TA_LEFT_ALIGNED));
        return v;
    }

    // The grids of the cell sizes with every GridSearch mode from several start points.
    private static void RunGridSizes(List<string> output, string key, BLOBNBOX_LIST list,
                                     Dictionary<BLOBNBOX, int> idx, int w, int h, ulong seed)
    {
        int[] sizes = { 16, 37, 50, 100, 300 };
        foreach (int gs in sizes)
        {
            string tag = "bg" + N(gs);
            BlobGrid grid = new BlobGrid(gs, new ICOORD(0, 0), new ICOORD((short)w, (short)h));
            grid.InsertBlobList(list);
            List<string> lines = new List<string>();
            lines.Add("grid " + N(grid.gridwidth()) + " " + N(grid.gridheight()) + " " + N(grid.gridsize()));
            Rng g = new Rng(unchecked(seed * 0x9E3779B97F4A7C15UL + (ulong)gs * 131UL));
            g.Next();
            GridSearch<BLOBNBOX> s = new GridSearch<BLOBNBOX>(grid);
            List<int> ids = new List<int>();

            // Full search, the plain one and in unique mode.
            s.StartFullSearch();
            for (BLOBNBOX? b = s.NextFullSearch(); b != null; b = s.NextFullSearch())
            {
                ids.Add(IdxOf(idx, b));
            }
            lines.Add(IdsLine("full", ids));
            ids.Clear();
            s.SetUniqueMode(true);
            s.StartFullSearch();
            for (BLOBNBOX? b = s.NextFullSearch(); b != null; b = s.NextFullSearch())
            {
                ids.Add(IdxOf(idx, b));
            }
            s.SetUniqueMode(false);
            lines.Add(IdsLine("unique", ids));
            ids.Clear();

            // Full search that removes every blob with index % 4 == 1 as it is returned.
            s.StartFullSearch();
            for (BLOBNBOX? b = s.NextFullSearch(); b != null; b = s.NextFullSearch())
            {
                int id = IdxOf(idx, b);
                ids.Add(id);
                if (id % 4 == 1)
                {
                    s.RemoveBBox();
                }
            }
            lines.Add(IdsLine("remove", ids));
            ids.Clear();

            // Radius searches from random centres.
            for (int k = 0; k < 8; k++)
            {
                int x = g.Range(0, w);
                int y = g.Range(0, h);
                int r = g.Range(0, 300);
                s.StartRadSearch(x, y, r);
                for (BLOBNBOX? b = s.NextRadSearch(); b != null; b = s.NextRadSearch())
                {
                    ids.Add(IdxOf(idx, b));
                }
                lines.Add(IdsLine("rad " + N(x) + " " + N(y) + " " + N(r), ids));
                ids.Clear();
            }

            // Side searches, both directions, from random x and y ranges.
            for (int k = 0; k < 6; k++)
            {
                int x = g.Range(0, w);
                int ymin = g.Range(0, h);
                int ymax = ymin + g.Range(0, h / 2);
                for (int rtl = 0; rtl < 2; rtl++)
                {
                    s.StartSideSearch(x, ymin, ymax);
                    for (BLOBNBOX? b = s.NextSideSearch(rtl != 0); b != null; b = s.NextSideSearch(rtl != 0))
                    {
                        ids.Add(IdxOf(idx, b));
                    }
                    lines.Add(IdsLine("side " + N(x) + " " + N(ymin) + " " + N(ymax) + " " + N(rtl), ids));
                    ids.Clear();
                }
            }

            // Vertical searches, both directions.
            for (int k = 0; k < 6; k++)
            {
                int xmin = g.Range(0, w);
                int xmax = xmin + g.Range(0, w / 3);
                int y = g.Range(0, h);
                for (int ttb = 0; ttb < 2; ttb++)
                {
                    s.StartVerticalSearch(xmin, xmax, y);
                    for (BLOBNBOX? b = s.NextVerticalSearch(ttb != 0); b != null; b = s.NextVerticalSearch(ttb != 0))
                    {
                        ids.Add(IdxOf(idx, b));
                    }
                    lines.Add(IdsLine("vert " + N(xmin) + " " + N(xmax) + " " + N(y) + " " + N(ttb), ids));
                    ids.Clear();
                }
            }

            // Rectangle searches.
            for (int k = 0; k < 6; k++)
            {
                int l = g.Range(0, w);
                int b0 = g.Range(0, h);
                int rw = g.Range(0, w / 2);
                int rh = g.Range(0, h / 2);
                TBOX rect = MkBox(l, b0, l + rw, b0 + rh);
                s.StartRectSearch(rect);
                for (BLOBNBOX? b = s.NextRectSearch(); b != null; b = s.NextRectSearch())
                {
                    ids.Add(IdxOf(idx, b));
                }
                lines.Add(IdsLine("rect " + BoxText(rect), ids));
                ids.Clear();
            }

            // The grid after the removals above, and after Clear.
            lines.Add("empty " + B(grid.RectangleEmpty(MkBox(0, 0, w, h))));
            grid.Clear();
            lines.Add("cleared " + B(grid.RectangleEmpty(MkBox(0, 0, w, h))));
            Emit(output, key + ":" + tag, lines);
        }
    }

    // IntGrid of the blob counts of a cell size: the neighbourhood sums, the rectangle tests, the
    // rotations and the threshold image.
    private static void RunIntGrids(List<string> output, string key, BLOBNBOX_LIST list, int w, int h, ulong seed)
    {
        int[] sizes = { 16, 50, 100 };
        foreach (int gs in sizes)
        {
            BlobGrid grid = new BlobGrid(gs, new ICOORD(0, 0), new ICOORD((short)w, (short)h));
            grid.InsertBlobList(list);
            IntGrid counts = grid.CountCellElements();
            int gw = counts.gridwidth();
            int gh = counts.gridheight();
            List<string> lines = new List<string>();
            lines.Add("cells " + N(gw) + " " + N(gh));
            ulong cellHash = kBasis;
            for (int y = 0; y < gh; y++)
            {
                for (int x = 0; x < gw; x++)
                {
                    Mix(ref cellHash, counts.GridCellValue(x, y));
                }
            }
            lines.Add("counts " + Hex64(cellHash));
            IntGrid sums = counts.NeighbourhoodSum();
            ulong sumHash = kBasis;
            for (int y = 0; y < gh; y++)
            {
                for (int x = 0; x < gw; x++)
                {
                    Mix(ref sumHash, sums.GridCellValue(x, y));
                }
            }
            lines.Add("sums " + Hex64(sumHash));
            Rng g = new Rng(unchecked(seed * 0x9E3779B97F4A7C15UL + (ulong)gs * 977UL));
            g.Next();
            for (int k = 0; k < 12; k++)
            {
                int l = g.Range(0, w);
                int b0 = g.Range(0, h);
                int rw = g.Range(0, w / 3);
                int rh = g.Range(0, h / 3);
                TBOX rect = MkBox(l, b0, l + rw, b0 + rh);
                int t1 = g.Range(1, 3);
                lines.Add("rect " + BoxText(rect) + " zero " + B(counts.AnyZeroInRect(rect)) +
                          " over " + N(t1) + " " + B(counts.RectMostlyOverThreshold(rect, t1)));
            }
            // IntGrid::Rotate needs a multiple of 90 degrees: +90 and -90.
            float[,] angles = { { 0.0f, 1.0f }, { 0.0f, -1.0f } };
            for (int a = 0; a < 2; a++)
            {
                IntGrid rot = new IntGrid(gs, new ICOORD(0, 0), new ICOORD((short)w, (short)h));
                for (int y = 0; y < gh; y++)
                {
                    for (int x = 0; x < gw; x++)
                    {
                        rot.SetGridCell(x, y, counts.GridCellValue(x, y));
                    }
                }
                rot.Rotate(new FCOORD(angles[a, 0], angles[a, 1]));
                ulong rh2 = kBasis;
                for (int y = 0; y < rot.gridheight(); y++)
                {
                    for (int x = 0; x < rot.gridwidth(); x++)
                    {
                        Mix(ref rh2, rot.GridCellValue(x, y));
                    }
                }
                lines.Add("rotate " + N(a) + " " + Hex64(rh2));
            }
            foreach (int t in new[] { 1, 2 })
            {
                Pix pix = counts.ThresholdToPix(t).Pix!;
                ulong ph = kBasis;
                for (int y = 0; y < pix.Height; y++)
                {
                    for (int x = 0; x < pix.Width; x++)
                    {
                        pix.GetPixel(x, y, out uint v);
                        Mix(ref ph, v);
                    }
                }
                lines.Add("pix " + N(t) + " " + N(pix.Width) + " " + N(pix.Height) + " " + Hex64(ph));
            }
            Emit(output, key + ":ig" + N(gs), lines);
        }
    }

    // AlignedBlob: FindAlignedBlob, AlignTabs and FindVerticalAlignment for every parameter set from
    // the starts of the generator, each from freshly reset tab states.
    private static void RunAlignment(List<string> output, string key, BLOBNBOX_LIST list,
                                     List<BLOBNBOX> blobs, int w, int h, ulong seed)
    {
        if (blobs.Count == 0)
        {
            return;
        }
        AlignedBlob ab = new AlignedBlob(80, new ICOORD(0, 0), new ICOORD((short)w, (short)h));
        ab.InsertBlobList(list);
        Dictionary<BLOBNBOX, int> idx = new Dictionary<BLOBNBOX, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < blobs.Count; i++)
        {
            idx[blobs[i]] = i;
        }
        List<TabState> states = MakeTabStates(blobs, unchecked(seed * 0x5DEECE66DUL + 11UL));
        List<AlignedBlobParams> ps = AlignmentParams();
        List<string> lines = new List<string>();
        Rng g = new Rng(unchecked(seed * 0x9E3779B97F4A7C15UL + 0xA11UL));
        g.Next();
        for (int pi = 0; pi < ps.Count; pi++)
        {
            AlignedBlobParams p = ps[pi];
            for (int k = 0; k < 4; k++)
            {
                int si = g.Ri(blobs.Count);
                BLOBNBOX start = blobs[si];
                TBOX sbox = start.bounding_box();
                string tag = "p" + N(pi) + " k" + N(k) + " s" + N(si);
                // The start blob is a tab of the side that the parameters look at, so that the run is not
                // empty (upstream dereferences an empty list in FindVerticalAlignment).
                int xStart = p.right_tab ? sbox.right() : sbox.left();
                for (int dir = 0; dir < 2; dir++)
                {
                    bool topToBottom = dir != 0;
                    ApplyTabStates(blobs, states);
                    if (p.right_tab)
                    {
                        start.set_right_tab_type(TabType.TT_MAYBE_ALIGNED);
                    }
                    else
                    {
                        start.set_left_tab_type(TabType.TT_MAYBE_ALIGNED);
                    }
                    BLOBNBOX? found = ab.FindAlignedBlob(p, topToBottom, start, xStart, out int endY);
                    lines.Add("fab " + tag + " d" + N(dir) + ": " + N(IdxOf(idx, found)) + " " + N(endY));
                }
                for (int dir = 0; dir < 2; dir++)
                {
                    bool topToBottom = dir != 0;
                    ApplyTabStates(blobs, states);
                    if (p.right_tab)
                    {
                        start.set_right_tab_type(TabType.TT_MAYBE_ALIGNED);
                    }
                    else
                    {
                        start.set_left_tab_type(TabType.TT_MAYBE_ALIGNED);
                    }
                    ConsList<BLOBNBOX> good = new ConsList<BLOBNBOX>();
                    int count = ab.AlignTabs(p, topToBottom, start, good, out int endY);
                    List<int> ids = new List<int>();
                    ConsList<BLOBNBOX>.Iterator git = new ConsList<BLOBNBOX>.Iterator(good);
                    for (git.MarkCyclePt(); !git.CycledList(); git.Forward())
                    {
                        ids.Add(IdxOf(idx, git.Data()));
                    }
                    lines.Add("at " + tag + " d" + N(dir) + ": " + N(count) + " " + N(endY) + " " + IdsLine("ids", ids));
                }
                ApplyTabStates(blobs, states);
                if (p.right_tab)
                {
                    start.set_right_tab_type(TabType.TT_MAYBE_ALIGNED);
                }
                else
                {
                    start.set_left_tab_type(TabType.TT_MAYBE_ALIGNED);
                }
                int vx = p.vertical.x();
                int vy = p.vertical.y();
                TabVector? tv = ab.FindVerticalAlignment(p, start, ref vx, ref vy);
                if (tv == null)
                {
                    lines.Add("fva " + tag + ": null " + N(vx) + " " + N(vy));
                }
                else
                {
                    ICOORD sp = tv.startpt();
                    ICOORD ep = tv.endpt();
                    lines.Add("fva " + tag + ": " + N(sp.x()) + " " + N(sp.y()) + " " + N(ep.x()) + " " + N(ep.y()) +
                              " " + N(tv.BoxCount()) + " " + N(tv.sort_key()) + " " + N(tv.mean_width()) + " " +
                              B(tv.intersects_other_lines()) + " " + N(tv.extended_ymin()) + " " +
                              N(tv.extended_ymax()) + " " + N(vx) + " " + N(vy));
                }
            }
        }
        ApplyTabStates(blobs, states);
        Emit(output, key + ":ab", lines);
    }

    // The blob boxes of a page, in list order.
    private static void RunBlobs(List<string> output, string key, List<BLOBNBOX> blobs)
    {
        List<string> lines = new List<string>();
        foreach (BLOBNBOX b in blobs)
        {
            lines.Add("B " + BoxText(b.bounding_box()));
        }
        Emit(output, key + ":blobs", lines);
    }

    private static void MixPix(ref ulong h, Pix pix, int left, int bottom)
    {
        Mix(ref h, left);
        Mix(ref h, bottom);
        Mix(ref h, pix.Width);
        Mix(ref h, pix.Height);
        for (int y = 0; y < pix.Height; y++)
        {
            for (int x = 0; x < pix.Width; x++)
            {
                pix.GetPixel(x, y, out uint v);
                Mix(ref h, v);
            }
        }
    }

    // bbgrid.h: SortByBoxLeft, StdSortByBoxLeft, SortRightToLeft, StdSortRightToLeft and
    // SortByBoxBottom, on every pair of the first 40 blobs of an image.
    private static void RunSorts(List<string> output, string key, List<BLOBNBOX> blobs)
    {
        int n = Math.Min(blobs.Count, 40);
        ulong hLeft = kBasis;
        ulong hStdLeft = kBasis;
        ulong hRight = kBasis;
        ulong hStdRight = kBasis;
        ulong hBottom = kBasis;
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                BLOBNBOX p1 = blobs[i];
                BLOBNBOX p2 = blobs[j];
                Mix(ref hLeft, BBGridSorts.SortByBoxLeft<BLOBNBOX>(p1, p2));
                Mix(ref hStdLeft, BBGridSorts.StdSortByBoxLeft<BLOBNBOX>(p1, p2) ? 1 : 0);
                Mix(ref hRight, BBGridSorts.SortRightToLeft<BLOBNBOX>(p1, p2));
                Mix(ref hStdRight, BBGridSorts.StdSortRightToLeft<BLOBNBOX>(p1, p2) ? 1 : 0);
                Mix(ref hBottom, BBGridSorts.SortByBoxBottom<BLOBNBOX>(p1, p2));
            }
        }
        List<string> lines = new List<string>();
        lines.Add("left " + Hex64(hLeft));
        lines.Add("std_left " + Hex64(hStdLeft));
        lines.Add("right " + Hex64(hRight));
        lines.Add("std_right " + Hex64(hStdRight));
        lines.Add("bottom " + Hex64(hBottom));
        Emit(output, key + ":sort", lines);
    }

    // bbgrid.cpp: TraceOutlineOnReducedPix on the first outline of each of the first 30 blobs that
    // have one, and TraceBlockOnReducedPix on a block covering the image; cell sizes 16 and 50.
    private static void RunTraces(List<string> output, string key, List<BLOBNBOX> blobs, int w, int h)
    {
        int[] grids = { 16, 50 };
        int n = Math.Min(blobs.Count, 30);
        List<string> lines = new List<string>();
        foreach (int gs in grids)
        {
            ulong ho = kBasis;
            int count = 0;
            for (int i = 0; i < n; i++)
            {
                C_BLOB? cb = blobs[i].cblob();
                if (cb == null)
                {
                    continue;
                }
                C_OUTLINE_IT it = new C_OUTLINE_IT(cb.out_list());
                if (it.Empty())
                {
                    continue;
                }
                Image trace = BBGridTrace.TraceOutlineOnReducedPix(it.Data()!, gs, new ICOORD(0, 0), out int left, out int bottom);
                MixPix(ref ho, trace.Pix!, left, bottom);
                count++;
            }
            lines.Add("outline " + N(gs) + " " + N(count) + " " + Hex64(ho));
            BLOCK block = new BLOCK("", false, 0, 0, 0, 0, (short)w, (short)h);
            // TraceBlockOnReducedPix walks the block polygon, so the block needs one (the box, as a polygon).
            block.pdblk.set_poly_block(new POLY_BLOCK(MkBox(0, 0, w, h), PolyBlockType.PT_FLOWING_TEXT));
            Image blockTrace = BBGridTrace.TraceBlockOnReducedPix(block, gs, new ICOORD(0, 0), out int bleft, out int bbottom);
            ulong hb = kBasis;
            MixPix(ref hb, blockTrace.Pix!, bleft, bbottom);
            lines.Add("block " + N(gs) + " " + Hex64(hb));
        }
        Emit(output, key + ":trace", lines);
    }

    private static void RunImage(List<string> output, string key, int w, int h, BLOBNBOX_LIST list, ulong seed)
    {
        output.Add("I " + key + " " + N(w) + " " + N(h));
        List<BLOBNBOX> blobs = ListToVector(list);
        Dictionary<BLOBNBOX, int> idx = new Dictionary<BLOBNBOX, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < blobs.Count; i++)
        {
            idx[blobs[i]] = i;
        }
        RunBlobs(output, key, blobs);
        RunSorts(output, key, blobs);
        RunTraces(output, key, blobs, w, h);
        RunGridSizes(output, key, list, idx, w, h, seed);
        RunIntGrids(output, key, list, w, h, seed);
        RunAlignment(output, key, list, blobs, w, h, seed);
        output.Add("ENDIMAGE");
    }

    private static string ParamsLine(string name, AlignedBlobParams p)
    {
        return name + " " + Hex64(DBits(p.gutter_fraction)) + " " + B(p.right_tab) + " " + B(p.ragged) + " " +
               N((long)p.alignment) + " " + N((long)p.confirmed_type) + " " + N(p.max_v_gap) + " " +
               N(p.min_gutter) + " " + N(p.l_align_tolerance) + " " + N(p.r_align_tolerance) + " " +
               N(p.min_points) + " " + N(p.min_length) + " " + N(p.vertical.x()) + " " + N(p.vertical.y());
    }

    // The AlignedBlobParams fields and the IntGrid clipping, for many arguments.
    private static void RunStandalone(List<string> output)
    {
        List<string> lines = new List<string>();
        foreach (int gs in new[] { 0, -5, 1, 40000, 20 })
        {
            IntGrid grid = new IntGrid(gs, new ICOORD(0, 0), new ICOORD(100, 50));
            lines.Add("clip " + N(gs) + " " + N(grid.gridsize()) + " " + N(grid.gridwidth()) + " " + N(grid.gridheight()));
        }
        TabAlignment[] aligns = { TabAlignment.TA_LEFT_ALIGNED, TabAlignment.TA_LEFT_RAGGED, TabAlignment.TA_RIGHT_ALIGNED, TabAlignment.TA_RIGHT_RAGGED };
        foreach (int height in new[] { 5, 12, 20, 33, 60 })
        {
            foreach (int vgm in new[] { 1, 3, 5 })
            {
                foreach (int mgw in new[] { 1, 3, 8 })
                {
                    foreach (int res in new[] { 72, 150, 300, 600 })
                    {
                        foreach (TabAlignment a in aligns)
                        {
                            AlignedBlobParams p = new AlignedBlobParams(-7, 1000, height, vgm, mgw, res, a);
                            lines.Add(ParamsLine("tab " + N(height) + " " + N(vgm) + " " + N(mgw) + " " + N(res) + " " + N((long)a), p));
                        }
                    }
                }
            }
        }
        int[,] verticals = { { 0, 1000 }, { 33, -500 }, { 100, 40000 }, { -70, 33000 } };
        foreach (int width in new[] { 1, 5, 12, 40 })
        {
            for (int v = 0; v < 4; v++)
            {
                AlignedBlobParams p = new AlignedBlobParams(verticals[v, 0], verticals[v, 1], width);
                lines.Add(ParamsLine("line " + N(width) + " " + N(v), p));
            }
        }
        Emit(output, "standalone", lines);
    }

    private static string? Env(string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static bool IsCi()
    {
        return string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BBGridBlobGridAlignedBlobMatchesNative()
    {
        string? expectedPath = Env("TESS_M42_EXPECTED");
        string? reference = Env("TESS_M42_REFERENCE");
        string? binarize = Env("TESS_BINARIZE_REFERENCE");
        if (expectedPath == null || reference == null || binarize == null)
        {
            Assert.False(IsCi(), "TESS_M42_EXPECTED, TESS_M42_REFERENCE and TESS_BINARIZE_REFERENCE must be set in CI.");
            return;
        }
        Assert.True(File.Exists(expectedPath), $"Missing m42 reference: {expectedPath}");
        full = Env("M42_FULL") != null;

        List<string> actual = new List<string>();
        int corpusImages = 0;
        for (int id = 0; id < 3; id++)
        {
            BLOBNBOX_LIST list = new BLOBNBOX_LIST();
            MakeSynthetic(id, out int w, out int h, list);
            RunImage(actual, "synthetic/" + N(id), w, h, list, (ulong)(id + 1));
        }
        List<string> names = new List<string>();
        if (Directory.Exists(binarize))
        {
            foreach (string path in Directory.GetFiles(binarize, "*.pnm"))
            {
                string name = Path.GetFileName(path);
                if (!name.StartsWith("rect__", StringComparison.Ordinal) && name.EndsWith("__0.pnm", StringComparison.Ordinal))
                {
                    names.Add(name);
                }
            }
        }
        names.Sort(string.CompareOrdinal);
        ulong seed = 10;
        foreach (string name in names)
        {
            Pix bin = Pix.Read(Path.Combine(binarize, name));
            Assert.Equal(1, bin.Depth);
            BLOBNBOX_LIST list = new BLOBNBOX_LIST();
            CorpusBlobs(bin, bin.Width, bin.Height, list);
            RunImage(actual, "binarize/" + name, bin.Width, bin.Height, list, seed++);
            corpusImages++;
        }
        actual.Add("STANDALONE");
        RunStandalone(actual);
        actual.Add("END " + N(3 + corpusImages));

        string[] expected = File.ReadAllLines(expectedPath);
        int common = Math.Min(expected.Length, actual.Count);
        for (int i = 0; i < common; i++)
        {
            Assert.True(expected[i] == actual[i], $"line {i + 1} differs.\nexpected: {expected[i]}\nactual:   {actual[i]}");
        }
        Assert.Equal(expected.Length, actual.Count);
        if (IsCi())
        {
            Assert.True(corpusImages >= 1, "No corpus page in the binarized reference.");
        }
    }
}
