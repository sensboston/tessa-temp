// Differential test for textord/colpartition (LineSpacingBlocks, MakeBlock, the spacing predicates
// and AddToWorkingSet), textord/colpartitionset (ColPartitionSet and its public methods) and
// textord/workingpartset (ChangeWorkColumns and ExtractCompletedBlocks) against the real upstream
// code (tests/native/m48/harness.cpp).
//
// The blobs are the same as in the harness: synthetic layouts from the generator of
// tests/native/stdalgo/harness.cpp, and the blobs of find_components on the binarized corpus pages
// of tools/reference/120-thresholding-image-references.sh (TESS_BINARIZE_REFERENCE).
//
// TESS_M48_EXPECTED names the harness output and TESS_M48_REFERENCE the reference directory. In CI
// a missing variable is a failure; locally the test is skipped. M48_FULL=1 writes every line of
// every section, for debugging a mismatch. The scenario code is mirrored from the harness: keep both
// files in step.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;
using BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>.Iterator;
using BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>;
using CCStructBase = Tesseract.CCStruct.CCStruct;
using ColPartition_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.Textord.ColPartition>.Iterator;
using ColPartition_LIST = Tesseract.CCUtil.IntrusiveList<Tesseract.Textord.ColPartition>;
using TextordClass = Tesseract.Textord.Textord;
using TO_BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>.Iterator;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;
using WorkingPartSet_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.Textord.WorkingPartSet>.Iterator;
using WorkingPartSet_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.Textord.WorkingPartSet>;
using Image = Tesseract.CCStruct.Image;
using Xunit;

namespace Tesseract.Tests.Textord;

public sealed class ColPartitionDifferentialTests
{
    private const ulong kBasis = 14695981039346656037UL;
    private const int kResolution = 300;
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
    private static void Emit(List<string> output, string name, List<string> lines, bool every = false)
    {
        output.Add("S " + name + " " + N(lines.Count) + " " + Hex64(HashLines(lines)));
        if (full || every || lines.Count <= 40)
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

    // harness: make_synthetic. Only the boxes are kept, in the order the harness adds the blobs.
    private static List<TBOX> MakeSynthetic(int id, out int w, out int h)
    {
        w = 900 + 100 * id;
        h = 700 + 60 * id;
        List<TBOX> boxes = new List<TBOX>();
        Rng g = new Rng(0x4D42UL + (ulong)id * 7919UL);
        g.Next();
        int columns = 2 + id;
        int count = 0;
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
                boxes.Add(MkBox(l, y, r, t));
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
            boxes.Add(MkBox(l, b, l + bw2, b + bh2));
        }
        return boxes;
    }

    // harness: corpus_blobs. The blobs of find_components on the binarized page, in list order.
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

    // harness: the boxes of a blob list, in list order (the harness keeps the first 80 in run_image).
    private static List<TBOX> AllBoxes(BLOBNBOX_LIST list)
    {
        List<TBOX> boxes = new List<TBOX>();
        BLOBNBOX_IT it = new BLOBNBOX_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            boxes.Add(it.Data().bounding_box());
        }
        return boxes;
    }

    // harness: make_part. PT_UNKNOWN and BRT_UNKNOWN, see the harness for the reason.
    private static ColPartition MakePart(TBOX box)
    {
        return ColPartition.FakePartition(box, PolyBlockType.PT_UNKNOWN, BlobRegionType.BRT_UNKNOWN,
                                          BlobTextFlowType.BTFT_NONE);
    }

    // harness: fill_parts. The partitions for boxes [from, to), sorted with SortByBBox.
    private static void FillParts(List<TBOX> boxes, int from, int to, ColPartition_LIST list)
    {
        ColPartition_IT it = new ColPartition_IT(list);
        for (int i = from; i < to && i < boxes.Count; i++)
        {
            it.AddToEnd(MakePart(boxes[i]));
        }
        list.Sort(ColPartition.SortByBBox);
    }

    // harness: part_text. Every field of a partition that has a public accessor.
    private static string PartText(ColPartition p)
    {
        return "P " + BoxText(p.bounding_box()) + " t=" + N((int)p.type()) +
               " b=" + N((int)p.blob_type()) + " lm=" + N(p.left_margin()) +
               " rm=" + N(p.right_margin()) + " mb=" + N(p.median_bottom()) + " mt=" + N(p.median_top()) +
               " mh=" + N(p.median_height()) + " lk=" + N(p.left_key()) + " rk=" + N(p.right_key()) +
               " ts=" + N(p.top_spacing()) + " bs=" + N(p.bottom_spacing()) + " gw=" + B(p.good_width()) +
               " gc=" + B(p.good_column()) + " nb=" + N(p.boxes().Length());
    }

    // harness: section_parts.
    private static void SectionParts(List<string> lines, List<TBOX> boxes)
    {
        ColPartition_LIST list = new ColPartition_LIST();
        FillParts(boxes, 0, 60, list);
        ColPartition_IT it = new ColPartition_IT(list);
        List<ColPartition> ps = new List<ColPartition>();
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            ps.Add(it.Data());
            lines.Add(PartText(it.Data()));
        }
        // ColPartition::OKMergeOverlap for neighbouring pairs, with two overlap allowances.
        for (int i = 0; i + 1 < ps.Count; i++)
        {
            lines.Add("merge " + N(i) + " ok0=" + B(ps[i].OKMergeOverlap(ps[i], ps[i + 1], 0)) +
                      " ok5=" + B(ps[i].OKMergeOverlap(ps[i], ps[i + 1], 5)));
        }
    }

    // harness: section_blocks.
    private static void SectionBlocks(List<string> lines, List<TBOX> boxes, int w, int h)
    {
        ColPartition_LIST parts = new ColPartition_LIST();
        FillParts(boxes, 0, 60, parts);
        ColPartition_LIST used = new ColPartition_LIST();
        BLOCK_LIST completed = new BLOCK_LIST();
        TO_BLOCK_LIST toBlocks = new TO_BLOCK_LIST();
        ICOORD bleft = new ICOORD(0, 0);
        ICOORD tright = new ICOORD((short)w, (short)h);
        ColPartition.LineSpacingBlocks(bleft, tright, kResolution, parts, used, completed, toBlocks);
        lines.Add("counts " + N(completed.Length()) + " " + N(toBlocks.Length()) + " " + N(used.Length()));
        BLOCK_IT bit = new BLOCK_IT(completed);
        for (bit.MarkCyclePt(); !bit.CycledList(); bit.Forward())
        {
            lines.Add("K " + BoxText(bit.Data().pdblk.bounding_box()));
        }
        TO_BLOCK_IT tit = new TO_BLOCK_IT(toBlocks);
        for (tit.MarkCyclePt(); !tit.CycledList(); tit.Forward())
        {
            TO_BLOCK tb = tit.Data();
            lines.Add("T " + N(tb.blobs.Length()) + " " + Hex64(DBits(tb.line_size)) + " " +
                      Hex64(DBits(tb.line_spacing)) + " " + Hex64(DBits(tb.max_blob_size)));
        }
        ColPartition_IT uit = new ColPartition_IT(used);
        ColPartition? prev = null;
        int index = 0;
        for (uit.MarkCyclePt(); !uit.CycledList(); uit.Forward(), index++)
        {
            ColPartition p = uit.Data();
            lines.Add(PartText(p));
            if (prev != null)
            {
                lines.Add("Q " + N(index) + " se=" + B(prev.SpacingEqual(p.bottom_spacing(), kResolution)) +
                          " sps=" + B(prev.SpacingsEqual(p, kResolution)) +
                          " sos=" + B(prev.SummedSpacingOK(p, p.bottom_spacing(), kResolution)) +
                          " bm=" + N(prev.BottomSpacingMargin(kResolution)));
            }
            prev = p;
        }
    }

    // harness: section_sets.
    private static void SectionSets(List<string> lines, List<TBOX> boxes, int w, int h)
    {
        WidthCallback cb = width => width > 60;
        ColPartition_LIST aList = new ColPartition_LIST();
        FillParts(boxes, 0, 40, aList);
        ColPartitionSet set = new ColPartitionSet(aList);
        lines.Add("set cols=" + N(set.ColumnCount()) + " good=" + N(set.GoodColumnCount()) +
                  " empty=" + B(set.Empty()) + " bb=" + BoxText(set.bounding_box()) +
                  " legal=" + B(set.LegalColumnCandidate()));
        int tw = 0;
        int ws = 0;
        int tg = 0;
        int gs = 0;
        set.AccumulateColumnWidthsAndGaps(ref tw, ref ws, ref tg, ref gs);
        lines.Add("acc " + N(tw) + " " + N(ws) + " " + N(tg) + " " + N(gs));
        ColPartitionSet? good = set.Copy(true);
        ColPartitionSet? all = set.Copy(false);
        lines.Add("copy " + N(good == null ? -1 : good.ColumnCount()) + " " +
                  N(all == null ? -1 : all.ColumnCount()));
        // The queries are boxes that start in a column of the set and end in that column or the next one.
        int count = set.ColumnCount();
        for (int q = 0; q < 8 && count > 0; q++)
        {
            int idx = q % count;
            int nxt = idx + 1 < count ? idx + 1 : idx;
            TBOX firstBox = set.GetColumnByIndex(idx)!.bounding_box();
            TBOX lastBox = set.GetColumnByIndex(nxt)!.bounding_box();
            int left = firstBox.left();
            int right = (q % 2 == 0) ? firstBox.right() : lastBox.right();
            int height = Math.Min(firstBox.height(), firstBox.width());
            int y = firstBox.bottom() + (firstBox.top() - firstBox.bottom()) / 2;
            ColumnSpanningType t = set.SpanningType(kResolution, left, right, height, y, left - 10, right + 10,
                                                    out int first, out int last, out int spanned);
            lines.Add("span " + N(q) + " " + N((int)t) + " " + N(first) + " " + N(last) + " " + N(spanned));
            ColPartition? c = set.ColumnContaining(left, y);
            lines.Add("cc " + N(q) + " " + (c == null ? "null" : BoxText(c.bounding_box())));
        }
        ColPartition_LIST bList = new ColPartition_LIST();
        FillParts(boxes, 40, 80, bList);
        ColPartitionSet other = new ColPartitionSet(bList);
        lines.Add("cmp compatible=" + B(set.CompatibleColumns(other, cb)) +
                  " unmatched=" + N(set.UnmatchedWidth(other)));
        // A set against itself: every column is found, so the loop ends and the result is true.
        lines.Add("cmp self=" + B(set.CompatibleColumns(set, cb)));
        List<ColPartitionSet> sets = new List<ColPartitionSet>();
        ColPartition_LIST c1 = new ColPartition_LIST();
        FillParts(boxes, 0, 40, c1);
        ColPartitionSet s1 = new ColPartitionSet(c1);
        s1.AddToColumnSetsIfUnique(sets, cb);
        lines.Add("add1 " + N(sets.Count));
        ColPartition_LIST c2 = new ColPartition_LIST();
        FillParts(boxes, 40, 80, c2);
        ColPartitionSet s2 = new ColPartitionSet(c2);
        s2.AddToColumnSetsIfUnique(sets, cb);
        lines.Add("add2 " + N(sets.Count));
        ColPartition_LIST c3 = new ColPartition_LIST();
        FillParts(boxes, 0, 30, c3);
        ColPartitionSet s3 = new ColPartitionSet(c3);
        s3.AddToColumnSetsIfUnique(sets, cb);
        lines.Add("add3 " + N(sets.Count));
        for (int i = 0; i < sets.Count; i++)
        {
            lines.Add("set " + N(i) + " good=" + N(sets[i].GoodColumnCount()) +
                      " bb=" + BoxText(sets[i].bounding_box()));
        }
        ColPartition_LIST tList = new ColPartition_LIST();
        FillParts(boxes, 10, 50, tList);
        ColPartitionSet target = new ColPartitionSet(tList);
        target.ImproveColumnCandidate(cb, sets);
        lines.Add("improve good=" + N(target.GoodColumnCount()) + " cols=" + N(target.ColumnCount()) +
                  " bb=" + BoxText(target.bounding_box()));
    }

    // harness: section_working. AddToWorkingSet is not run (see the harness); AddPartition is.
    private static void SectionWorking(List<string> lines, List<TBOX> boxes, int w, int h)
    {
        ICOORD bleft = new ICOORD(0, 0);
        ICOORD tright = new ICOORD((short)w, (short)h);
        ColPartition_LIST colSrc = new ColPartition_LIST();
        FillParts(boxes, 0, 40, colSrc);
        ColPartitionSet columns = new ColPartitionSet(colSrc);
        ColPartition_LIST used = new ColPartition_LIST();
        WorkingPartSet_LIST working = new WorkingPartSet_LIST();
        columns.ChangeWorkColumns(bleft, tright, kResolution, used, working);
        lines.Add("sets " + N(working.Length()));
        WorkingPartSet_IT wit = new WorkingPartSet_IT(working);
        for (wit.MarkCyclePt(); !wit.CycledList(); wit.Forward())
        {
            WorkingPartSet ws = wit.Data();
            lines.Add("W col=" + (ws.column() == null ? "null" : BoxText(ws.column()!.bounding_box())));
        }
        ColPartition_LIST colSrc2 = new ColPartition_LIST();
        FillParts(boxes, 10, 50, colSrc2);
        ColPartitionSet columns2 = new ColPartitionSet(colSrc2);
        columns2.ChangeWorkColumns(bleft, tright, kResolution, used, working);
        lines.Add("sets2 " + N(working.Length()));
        wit.MoveToFirst();
        for (wit.MarkCyclePt(); !wit.CycledList(); wit.Forward())
        {
            WorkingPartSet ws = wit.Data();
            lines.Add("W2 col=" + (ws.column() == null ? "null" : BoxText(ws.column()!.bounding_box())));
        }
        // Three working sets made directly with the constructor, so that the AddPartition and MakeBlocks
        // checks do not depend on ChangeWorkColumns making sets for this input.
        WorkingPartSet_LIST direct = new WorkingPartSet_LIST();
        WorkingPartSet_IT dit = new WorkingPartSet_IT(direct);
        for (int c = 0; c < 3 && c < boxes.Count; c++)
        {
            dit.AddToEnd(new WorkingPartSet(MakePart(boxes[c])));
        }
        lines.Add("direct " + N(direct.Length()));
        // The partitions 40 to 60 go into the working sets round-robin with WorkingPartSet::AddPartition.
        List<WorkingPartSet> sets = new List<WorkingPartSet>();
        dit.MoveToFirst();
        for (dit.MarkCyclePt(); !dit.CycledList(); dit.Forward())
        {
            sets.Add(dit.Data());
        }
        // AddPartition takes ownership of the partition, so each one is made here and not kept in a
        // second list (the native harness would free it twice).
        if (sets.Count > 0)
        {
            int k = 0;
            for (int i = 40; i < 60 && i < boxes.Count; i++, k++)
            {
                sets[k % sets.Count].AddPartition(MakePart(boxes[i]));
            }
        }
        dit.MoveToFirst();
        for (dit.MarkCyclePt(); !dit.CycledList(); dit.Forward())
        {
            WorkingPartSet ws = dit.Data();
            BLOCK_LIST blocks = new BLOCK_LIST();
            TO_BLOCK_LIST toBlocks = new TO_BLOCK_LIST();
            ws.ExtractCompletedBlocks(bleft, tright, kResolution, used, blocks, toBlocks);
            lines.Add("X blocks=" + N(blocks.Length()) + " to=" + N(toBlocks.Length()));
            BLOCK_IT bit = new BLOCK_IT(blocks);
            for (bit.MarkCyclePt(); !bit.CycledList(); bit.Forward())
            {
                lines.Add("XK " + BoxText(bit.Data().pdblk.bounding_box()));
            }
        }
    }

    // harness: make_text_part. A text partition of one box with the given flow.
    private static ColPartition MakeTextPart(TBOX box, BlobTextFlowType flow)
    {
        return ColPartition.FakePartition(box, PolyBlockType.PT_FLOWING_TEXT, BlobRegionType.BRT_TEXT, flow);
    }

    // harness: make_multi. A partition with one blob per box, in list order.
    private static ColPartition MakeMulti(List<TBOX> bs, BlobRegionType type, List<BLOBNBOX> blobs)
    {
        ColPartition part = new ColPartition(type, new ICOORD(0, 1));
        part.set_type(PolyBlockType.PT_FLOWING_TEXT);
        part.set_flow(BlobTextFlowType.BTFT_NONE);
        int left = bs[0].left();
        int right = bs[0].right();
        foreach (TBOX b in bs)
        {
            BLOBNBOX blob = new BLOBNBOX(C_BLOB.FakeBlob(b));
            part.AddBox(blob);
            blobs.Add(blob);
            left = Math.Min(left, b.left());
            right = Math.Max(right, b.right());
        }
        part.set_left_margin(left);
        part.set_right_margin(right);
        part.SetBlobTypes();
        part.ComputeLimits();
        part.ClaimBoxes();
        return part;
    }

    // harness: make_diacritic. A partition with one diacritic blob at box; the base spans base_bottom to base_top.
    private static ColPartition MakeDiacritic(TBOX box, int base_bottom, int base_top)
    {
        List<BLOBNBOX> blobs = new List<BLOBNBOX>();
        List<TBOX> one = new List<TBOX>();
        one.Add(box);
        ColPartition part = MakeMulti(one, BlobRegionType.BRT_TEXT, blobs);
        blobs[0].set_diacritic_box(MkBox(box.left(), base_bottom, box.right(), base_top));
        return part;
    }

    // harness: row_boxes. n boxes of width 10 and height 20, starting at (x0, y0) and spaced by step.
    private static List<TBOX> RowBoxes(int x0, int y0, int n, int step)
    {
        List<TBOX> bs = new List<TBOX>();
        for (int i = 0; i < n; i++)
        {
            bs.Add(MkBox(x0 + step * i, y0, x0 + step * i + 10, y0 + 20));
        }
        return bs;
    }

    // harness: ext_text. The printed fields of a partition, including the ones the other sections skip.
    private static string ExtText(ColPartition p)
    {
        return PartText(p) + " my=" + N(p.MedianY()) + " ow=" + B(p.owns_blobs()) +
               " bo=" + B(p.block_owned()) + " dm=" + B(p.desperately_merged()) +
               " kt=" + B(p.left_key_tab()) + B(p.right_key_tab()) +
               " up=" + N(p.upper_partners().Length()) + " lo=" + N(p.lower_partners().Length());
    }

    // harness: col_text. The box of the column that contains (x, y), or null.
    private static string ColText(ColPartitionSet set, int x, int y)
    {
        ColPartition? c = set.ColumnContaining(x, y);
        return c == null ? "null" : BoxText(c.bounding_box());
    }

    // harness: set_colors. Deterministic colours for a partition, set before MatchingTextColor.
    private static readonly byte[,,] kPalette =
    {
        { { 10, 10, 10 }, { 200, 200, 200 } },
        { { 10, 10, 10 }, { 200, 40, 40 } },
        { { 30, 120, 30 }, { 220, 220, 90 } },
    };

    private static void SetColors(ColPartition p)
    {
        TBOX box = p.bounding_box();
        int k = (box.left() / 50) % 3;
        if (k < 0)
        {
            k += 3;
        }
        byte[] c1 = p.color1();
        byte[] c2 = p.color2();
        for (int i = 0; i < 3; i++)
        {
            c1[i] = kPalette[k, 0, i];
            c2[i] = kPalette[k, 1, i];
        }
        c1[3] = (byte)((box.bottom() / 20) % 4 == 0 ? 200 : 10);
        c2[3] = 0;
    }

    // harness: pair_text. The pair functions of two partitions, with a prefix for the line.
    private static string PairText(string prefix, ColPartition a, ColPartition b)
    {
        SetColors(a);
        SetColors(b);
        return prefix + " col=" + B(a.IsInSameColumnAs(b)) + " vc=" + N(a.VCoreOverlap(b)) +
               " vs=" + B(a.VSignificantCoreOverlap(b)) + " vo=" + B(a.VOverlaps(b)) +
               " hc=" + N(a.HCoreOverlap(b)) + " ho=" + B(a.HOverlaps(b)) +
               " mc=" + B(a.MatchingColumns(b)) + " mt=" + B(a.MatchingTextColor(b)) +
               " ms=" + B(a.MatchingSizes(b)) + " msw=" + B(a.MatchingStrokeWidth(b, 0.5, 2.0)) +
               " tab=" + B(a.ConfirmNoTabViolation(b));
    }

    // harness: section_colpart.
    private static void SectionColpart(List<string> lines, List<TBOX> boxes)
    {
        if (boxes.Count == 0)
        {
            return;
        }
        int x0 = boxes[0].left();
        int y0 = boxes[0].bottom();
        WidthCallback cb = width => width > 60;

        // Columns from the unknown-type partitions of the first 40 boxes.
        ColPartition_LIST colSrc = new ColPartition_LIST();
        FillParts(boxes, 0, 40, colSrc);
        ColPartitionSet columns = new ColPartitionSet(colSrc);

        // Text partitions of the boxes 0 to 30 with the flows cycled, and a second set of text
        // partitions from the boxes 40 to 60.
        BlobTextFlowType[] flows = { BlobTextFlowType.BTFT_NONE, BlobTextFlowType.BTFT_STRONG_CHAIN,
                                     BlobTextFlowType.BTFT_CHAIN, BlobTextFlowType.BTFT_LEADER };
        List<ColPartition> tps = new List<ColPartition>();
        ColPartition_LIST txtSrc = new ColPartition_LIST();
        ColPartition_IT txtIt = new ColPartition_IT(txtSrc);
        for (int i = 0; i < 30 && i < boxes.Count; i++)
        {
            ColPartition p = MakeTextPart(boxes[i], flows[i % 4]);
            tps.Add(p);
            txtIt.AddToEnd(p);
        }
        ColPartitionSet textSet = new ColPartitionSet(txtSrc);
        ColPartition_LIST farSrc = new ColPartition_LIST();
        ColPartition_IT farIt = new ColPartition_IT(farSrc);
        for (int i = 40; i < 60 && i < boxes.Count; i++)
        {
            farIt.AddToEnd(MakeTextPart(boxes[i], BlobTextFlowType.BTFT_NONE));
        }
        ColPartitionSet farSet = new ColPartitionSet(farSrc);
        lines.Add("UW text " + N(columns.UnmatchedWidth(textSet)));
        lines.Add("UW far " + N(columns.UnmatchedWidth(farSet)));

        // SetPartitionType, ColumnRange and ColumnContaining for each text partition.
        for (int i = 0; i < tps.Count; i++)
        {
            ColPartition p = tps[i];
            p.SetPartitionType(kResolution, columns);
            lines.Add("ST " + N(i) + " " + ExtText(p));
            p.ColumnRange(kResolution, columns, out int first, out int last);
            lines.Add("CR " + N(i) + " " + N(first) + " " + N(last) + " " + ExtText(p));
            int left = p.bounding_box().left();
            int right = p.bounding_box().right();
            int midX = (left + right) / 2;
            int midY = p.MidY();
            lines.Add("CC " + N(i) + " " + ColText(columns, left, midY) + " " +
                      ColText(columns, midX, midY) + " " + ColText(columns, right, midY));
        }
        lines.Add("UW typed " + N(columns.UnmatchedWidth(textSet)));

        // Pair functions of neighbouring text partitions and of text against vertical text.
        for (int i = 0; i + 1 < tps.Count; i++)
        {
            lines.Add(PairText("PR " + N(i), tps[i], tps[i + 1]));
        }
        List<ColPartition> vts = new List<ColPartition>();
        for (int i = 30; i < 36 && i < boxes.Count; i++)
        {
            vts.Add(ColPartition.FakePartition(boxes[i], PolyBlockType.PT_FLOWING_TEXT,
                                               BlobRegionType.BRT_VERT_TEXT, BlobTextFlowType.BTFT_STRONG_CHAIN));
        }
        for (int i = 0; i < vts.Count; i++)
        {
            vts[i].SetPartitionType(kResolution, columns);
            lines.Add("SV " + N(i) + " " + ExtText(vts[i]));
        }
        for (int i = 0; i < vts.Count && i < tps.Count; i++)
        {
            lines.Add(PairText("PV " + N(i), tps[i], vts[i]));
        }

        // ColumnContains at the edges of the first text partition.
        {
            ColPartition a = tps[0];
            int left = a.bounding_box().left();
            int right = a.bounding_box().right();
            int y = a.MidY();
            lines.Add("CT " + B(a.ColumnContains(left - 1, y)) + B(a.ColumnContains(left, y)) +
                      B(a.ColumnContains(right, y)) + B(a.ColumnContains(right + 1, y)));
        }

        // OKDiacriticMerge with diacritic blobs whose base character sits on the candidate's edges.
        ColPartition cand = MakeTextPart(boxes[0], BlobTextFlowType.BTFT_NONE);
        int cl = cand.bounding_box().left();
        int mb = cand.median_bottom();
        int mt = cand.median_top();
        int[] diaBottom = { mb - 3, mb - 3, mb - 3, mt };
        int[] diaTop = { mb, mb + 1, mb - 1, mb + 1 };
        for (int i = 0; i < 4; i++)
        {
            ColPartition d = MakeDiacritic(MkBox(cl, 30000, cl + 6, 30006), diaBottom[i], diaTop[i]);
            bool merge = d.OKDiacriticMerge(cand);
            lines.Add("DM " + N(i) + " " + B(merge) + " " + ExtText(d));
        }
        lines.Add("DM plain " + B(cand.OKDiacriticMerge(tps[0])));

        // Absorb: the blobs of the second partition move to the first, and the second is deleted.
        List<BLOBNBOX> bl1 = new List<BLOBNBOX>();
        ColPartition p1 = MakeMulti(RowBoxes(x0, y0, 4, 20), BlobRegionType.BRT_TEXT, bl1);
        List<BLOBNBOX> bl2 = new List<BLOBNBOX>();
        ColPartition a1 = MakeMulti(RowBoxes(x0 + 100, y0, 2, 20), BlobRegionType.BRT_TEXT, bl2);
        lines.Add("AB in " + ExtText(p1) + " | " + ExtText(a1));
        p1.Absorb(a1, cb);
        lines.Add("AB out " + ExtText(p1));

        // SplitAt at the middle of the bounding box.
        List<BLOBNBOX> bl3 = new List<BLOBNBOX>();
        ColPartition p2 = MakeMulti(RowBoxes(x0, y0, 4, 20), BlobRegionType.BRT_TEXT, bl3);
        int splitX = p2.bounding_box().left() + p2.bounding_box().width() / 2;
        ColPartition? q2 = p2.SplitAt(splitX);
        lines.Add("SA " + N(splitX) + " " + ExtText(p2) + " | " + (q2 == null ? "null" : ExtText(q2)));

        // SplitAtBlob at the second blob.
        List<BLOBNBOX> bl4 = new List<BLOBNBOX>();
        ColPartition p3 = MakeMulti(RowBoxes(x0, y0, 4, 20), BlobRegionType.BRT_TEXT, bl4);
        ColPartition? q3 = p3.SplitAtBlob(bl4[1]);
        lines.Add("SB " + ExtText(p3) + " | " + (q3 == null ? "null" : ExtText(q3)));

        // ShallowCopy and CopyButDontOwnBlobs.
        List<BLOBNBOX> bl5 = new List<BLOBNBOX>();
        ColPartition p4 = MakeMulti(RowBoxes(x0, y0, 3, 20), BlobRegionType.BRT_TEXT, bl5);
        ColPartition s4 = p4.ShallowCopy();
        ColPartition c4 = p4.CopyButDontOwnBlobs();
        lines.Add("SH " + ExtText(s4));
        lines.Add("CB " + ExtText(c4));

        // AddBox, ComputeLimits, RemoveBox, CountOverlappingBoxes and SetBlobTypes.
        List<BLOBNBOX> bl6 = new List<BLOBNBOX>();
        ColPartition p5 = MakeMulti(RowBoxes(x0, y0, 3, 20), BlobRegionType.BRT_TEXT, bl6);
        BLOBNBOX extra = new BLOBNBOX(C_BLOB.FakeBlob(MkBox(x0 + 200, y0 + 5, x0 + 210, y0 + 25)));
        p5.AddBox(extra);
        lines.Add("AD " + ExtText(p5));
        p5.ComputeLimits();
        lines.Add("CL " + ExtText(p5));
        p5.RemoveBox(extra);
        p5.ComputeLimits();
        lines.Add("RM " + ExtText(p5));
        int overlapping = p5.CountOverlappingBoxes(MkBox(x0 + 15, y0, x0 + 45, y0 + 30));
        lines.Add("CO " + N(overlapping));
        p5.SetBlobTypes();
        lines.Add("BT " + ExtText(p5));

        // SetRegionAndFlowTypesFromProjectionValue for four values, each on a new partition.
        int[] proj = { 0, 1, 2, 5 };
        for (int i = 0; i < 4; i++)
        {
            List<BLOBNBOX> bl7 = new List<BLOBNBOX>();
            ColPartition p6 = MakeMulti(RowBoxes(x0, y0, 4, 20), BlobRegionType.BRT_TEXT, bl7);
            p6.SetRegionAndFlowTypesFromProjectionValue(proj[i]);
            lines.Add("PJ " + N(proj[i]) + " " + ExtText(p6));
        }

        // MarkAsLeaderIfMonospaced on five boxes of equal width and spacing.
        List<BLOBNBOX> bl8 = new List<BLOBNBOX>();
        ColPartition p7 = MakeMulti(RowBoxes(x0, y0, 5, 20), BlobRegionType.BRT_TEXT, bl8);
        bool leader = p7.MarkAsLeaderIfMonospaced();
        lines.Add("MS " + B(leader) + " " + ExtText(p7));

        // IsLegal before and after ReflectInYAxis.
        List<BLOBNBOX> bl9 = new List<BLOBNBOX>();
        ColPartition p8 = MakeMulti(RowBoxes(x0, y0, 3, 20), BlobRegionType.BRT_TEXT, bl9);
        bool legalBefore = p8.IsLegal();
        lines.Add("IL " + B(legalBefore) + " " + ExtText(p8));
        p8.ReflectInYAxis();
        bool legalAfter = p8.IsLegal();
        lines.Add("RF " + B(legalAfter) + " " + ExtText(p8));

        // AddPartner, SingletonPartner and RemovePartner.
        List<BLOBNBOX> bl10 = new List<BLOBNBOX>();
        ColPartition p9 = MakeMulti(RowBoxes(x0, y0, 2, 20), BlobRegionType.BRT_TEXT, bl10);
        List<BLOBNBOX> bl11 = new List<BLOBNBOX>();
        ColPartition q9 = MakeMulti(RowBoxes(x0, y0 + 100, 2, 20), BlobRegionType.BRT_TEXT, bl11);
        p9.AddPartner(true, q9);
        lines.Add("PA up=" + N(p9.upper_partners().Length()) + " lo=" + N(q9.lower_partners().Length()));
        ColPartition? sp = p9.SingletonPartner(true);
        lines.Add("SP " + (sp == null ? "null" : BoxText(sp.bounding_box())));
        p9.RemovePartner(true, q9);
        lines.Add("PX up=" + N(p9.upper_partners().Length()) + " lo=" + N(q9.lower_partners().Length()));

        // Absorb takes over the lower partners of the absorbed partition.
        List<BLOBNBOX> bl12 = new List<BLOBNBOX>();
        ColPartition p10 = MakeMulti(RowBoxes(x0, y0, 2, 20), BlobRegionType.BRT_TEXT, bl12);
        List<BLOBNBOX> bl13 = new List<BLOBNBOX>();
        ColPartition a10 = MakeMulti(RowBoxes(x0 + 100, y0, 2, 20), BlobRegionType.BRT_TEXT, bl13);
        List<BLOBNBOX> bl14 = new List<BLOBNBOX>();
        ColPartition r10 = MakeMulti(RowBoxes(x0, y0 + 200, 2, 20), BlobRegionType.BRT_TEXT, bl14);
        a10.AddPartner(false, r10);
        p10.Absorb(a10, cb);
        ColPartition? sp10 = r10.SingletonPartner(true);
        lines.Add("AP r10up=" + N(r10.upper_partners().Length()) + " sp=" +
                  (sp10 == null ? "null" : BoxText(sp10.bounding_box())) +
                  " p10lo=" + N(p10.lower_partners().Length()));
    }

    // harness: run_image.
    private static void RunImage(List<string> output, string key, int w, int h, List<TBOX> allBoxes)
    {
        List<TBOX> boxes = allBoxes.GetRange(0, Math.Min(80, allBoxes.Count));
        output.Add("I " + key + " " + N(w) + " " + N(h));
        List<string> lines = new List<string>();
        SectionParts(lines, boxes);
        Emit(output, "parts", lines);
        lines = new List<string>();
        SectionBlocks(lines, boxes, w, h);
        Emit(output, "blocks", lines);
        lines = new List<string>();
        SectionSets(lines, boxes, w, h);
        Emit(output, "sets", lines);
        lines = new List<string>();
        SectionWorking(lines, boxes, w, h);
        Emit(output, "working", lines);
        lines = new List<string>();
        SectionColpart(lines, boxes);
        Emit(output, "colpart", lines, true);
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
    public void ColPartitionMatchesNative()
    {
        string? expectedPath = Env("TESS_M48_EXPECTED");
        string? reference = Env("TESS_M48_REFERENCE");
        string? binarize = Env("TESS_BINARIZE_REFERENCE");
        if (expectedPath == null || reference == null || binarize == null)
        {
            Assert.False(IsCi(), "TESS_M48_EXPECTED, TESS_M48_REFERENCE and TESS_BINARIZE_REFERENCE must be set in CI.");
            return;
        }
        Assert.True(File.Exists(expectedPath), $"Missing m48 reference: {expectedPath}");
        full = Env("M48_FULL") != null;

        List<string> actual = new List<string>();
        int corpusImages = 0;
        for (int id = 0; id < 3; id++)
        {
            List<TBOX> boxes = MakeSynthetic(id, out int w, out int h);
            RunImage(actual, "synthetic/" + N(id), w, h, boxes);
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
        foreach (string name in names)
        {
            Pix bin = Pix.Read(Path.Combine(binarize, name));
            Assert.Equal(1, bin.Depth);
            BLOBNBOX_LIST list = new BLOBNBOX_LIST();
            CorpusBlobs(bin, bin.Width, bin.Height, list);
            RunImage(actual, "binarize/" + name, bin.Width, bin.Height, AllBoxes(list));
            corpusImages++;
        }
        actual.Add("END " + N(3 + corpusImages));

        string[] expected = File.ReadAllLines(expectedPath);
        int common = Math.Min(expected.Length, actual.Count);
        List<string> diffs = new List<string>();
        for (int i = 0; i < common && diffs.Count < 10; i++)
        {
            if (expected[i] != actual[i])
            {
                diffs.Add($"line {i + 1}:\n  expected: {expected[i]}\n  actual:   {actual[i]}");
            }
        }
        Assert.True(diffs.Count == 0, "differences:\n" + string.Join("\n", diffs));
        Assert.Equal(expected.Length, actual.Count);
        if (IsCi())
        {
            Assert.True(corpusImages >= 1, "No corpus page in the binarized reference.");
        }
    }
}
