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
