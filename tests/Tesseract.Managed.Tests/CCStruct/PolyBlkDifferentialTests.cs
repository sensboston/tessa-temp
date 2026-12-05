// Differential test for POLY_BLOCK, PB_LINE_IT, PDBLK, BLOCK_RECT_IT and BLOCK_LINE_IT against the
// real upstream polyblk.cpp and pdblock.cpp (tests/native/polyblk/harness.cpp).
//
// The harness writes one line per scenario: the scenario number and its inputs (polygons, PDBLK
// boxes and side lists, rotations, shifts), " |", and the results of every operation. This test
// parses the inputs of each line, repeats the operations on the managed port in the same order
// and must produce the identical line. Hashes are FNV-1a over 64-bit values; the query points
// derived from a polygon (vertices, edge midpoints, a 13 x 13 grid) and the order of the output
// fields are mirrored from the harness: keep both files in step.
//
// TESS_POLYBLK_EXPECTED names the harness output. In CI a missing reference is a failure;
// locally the test is skipped.

using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Xunit.Abstractions;
using ICOORDELT_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>;
using ICOORDELT_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>.Iterator;

namespace Tesseract.Tests.CCStruct;

public sealed class PolyBlkDifferentialTests
{
    private const int kMinScenarios = 2000;
    private const ulong kFnvBasis = 14695981039346656037UL;

    private readonly ITestOutputHelper output;

    public PolyBlkDifferentialTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    private sealed class Line
    {
        private readonly StringBuilder s = new StringBuilder();

        public void Add(long v) => s.Append(' ').Append(v);

        public void Tag(string t) => s.Append(' ').Append(t);

        public void Text(string t) => s.Append(' ').Append(t);

        public override string ToString() => s.ToString();
    }

    private sealed class Tokens
    {
        private readonly string[] t;
        private int pos;

        public Tokens(string line)
        {
            t = line.Split(' ');
        }

        public string Next() => t[pos++];

        public long Long() => long.Parse(Next());

        public int Int() => (int)Long();

        public List<(int, int)> Pts()
        {
            int n = Int();
            List<(int, int)> p = new List<(int, int)>();
            for (int i = 0; i < n; i++)
            {
                int x = Int();
                int y = Int();
                p.Add((x, y));
            }
            return p;
        }

        public float Float() => BitConverter.Int32BitsToSingle(unchecked((int)(uint)Long()));
    }

    private static void Mix(ref ulong h, long v)
    {
        h ^= unchecked((ulong)v);
        h = unchecked(h * 1099511628211UL);
    }

    private static string Hex64(ulong v) => v.ToString("x16");

    private static ICOORDELT_LIST MakeList(List<(int, int)> p)
    {
        ICOORDELT_LIST list = new ICOORDELT_LIST();
        ICOORDELT_IT it = new ICOORDELT_IT(list);
        foreach ((int x, int y) in p)
        {
            it.AddToEnd(new ICOORDELT(unchecked((short)x), unchecked((short)y)));
        }
        return list;
    }

    private static POLY_BLOCK MakeBlock(List<(int, int)> p, PolyBlockType type)
    {
        return new POLY_BLOCK(MakeList(p), type);
    }

    private static POLY_BLOCK CopyBlock(POLY_BLOCK src)
    {
        ICOORDELT_LIST list = new ICOORDELT_LIST();
        list.DeepCopy(src.points(), ICOORDELT.deep_copy);
        return new POLY_BLOCK(list, src.isA());
    }

    private static void PutBox(Line l, TBOX b)
    {
        l.Add(b.left());
        l.Add(b.bottom());
        l.Add(b.right());
        l.Add(b.top());
    }

    private static void PutList(Line l, ICOORDELT_LIST list)
    {
        l.Add(list.Length());
        ICOORDELT_IT it = new ICOORDELT_IT(list);
        if (!list.Empty())
        {
            for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
            {
                l.Add(it.Data().x());
                l.Add(it.Data().y());
            }
        }
    }

    private static void PutBlock(Line l, POLY_BLOCK b)
    {
        l.Add((int)b.isA());
        l.Add(b.IsText() ? 1 : 0);
        PutList(l, b.points());
        PutBox(l, b.bounding_box());
    }

    private static List<(int, int)> QueryPoints(POLY_BLOCK b)
    {
        List<(int, int)> q = new List<(int, int)>();
        ICOORDELT_IT it = new ICOORDELT_IT(b.points());
        do
        {
            ICOORD cur = it.Data().coord;
            ICOORD nxt = it.DataRelative(1).coord;
            q.Add((cur.x(), cur.y()));
            q.Add(((cur.x() + nxt.x()) / 2, (cur.y() + nxt.y()) / 2));
            it.Forward();
        }
        while (!it.AtFirst());
        TBOX box = b.bounding_box();
        int x0 = box.left() - 2;
        int y0 = box.bottom() - 2;
        int w = box.right() - box.left() + 4;
        int h = box.top() - box.bottom() + 4;
        for (int j = 0; j <= 12; ++j)
        {
            for (int i = 0; i <= 12; ++i)
            {
                q.Add((x0 + i * w / 12, y0 + j * h / 12));
            }
        }
        return q;
    }

    private static ICOORD Pt(int x, int y) => new ICOORD(unchecked((short)x), unchecked((short)y));

    private static void PutWinding(Line l, POLY_BLOCK b)
    {
        List<(int, int)> q = QueryPoints(b);
        ulong h = kFnvBasis;
        int nonzero = 0;
        foreach ((int x, int y) in q)
        {
            int w = b.winding_number(Pt(x, y));
            Mix(ref h, w);
            if (w != 0)
            {
                ++nonzero;
            }
        }
        l.Add(q.Count);
        l.Add(nonzero);
        l.Text(Hex64(h));
    }

    private static void PutScanlines(Line l, POLY_BLOCK b)
    {
        PB_LINE_IT it = new PB_LINE_IT(b);
        TBOX box = b.bounding_box();
        ulong h = kFnvBasis;
        int runs = 0;
        for (int y = box.bottom() - 1; y <= box.top() + 1; ++y)
        {
            ICOORDELT_LIST segs = it.get_line(unchecked((short)y));
            Mix(ref h, y);
            Mix(ref h, segs.Length());
            ICOORDELT_IT s = new ICOORDELT_IT(segs);
            if (!segs.Empty())
            {
                for (s.MarkCyclePt(); !s.CycledList(); s.Forward())
                {
                    Mix(ref h, s.Data().x());
                    Mix(ref h, s.Data().y());
                    ++runs;
                }
            }
        }
        l.Add(runs);
        l.Text(Hex64(h));
    }

    private static void PutPdblk(Line l, PDBLK p)
    {
        PutBox(l, p.bounding_box());
        PutList(l, p.leftside);
        PutList(l, p.rightside);
    }

    private static void PutPdContains(Line l, PDBLK p)
    {
        TBOX box = p.bounding_box();
        int x0 = box.left() - 2;
        int y0 = box.bottom() - 2;
        int w = box.right() - box.left() + 4;
        int h = box.top() - box.bottom() + 4;
        ulong hash = kFnvBasis;
        int inside = 0;
        for (int j = 0; j <= 10; ++j)
        {
            for (int i = 0; i <= 10; ++i)
            {
                bool inb = p.contains(Pt(x0 + i * w / 10, y0 + j * h / 10));
                Mix(ref hash, inb ? 1 : 0);
                inside += inb ? 1 : 0;
            }
        }
        l.Add(inside);
        l.Text(Hex64(hash));
    }

    private static void PutRects(Line l, PDBLK p)
    {
        BLOCK_RECT_IT it = new BLOCK_RECT_IT(p);
        ulong hash = kFnvBasis;
        int n = 0;
        for (it.start_block(); !it.cycled_rects(); it.forward())
        {
            it.bounding_box(out ICOORD bl, out ICOORD tr);
            Mix(ref hash, bl.x());
            Mix(ref hash, bl.y());
            Mix(ref hash, tr.x());
            Mix(ref hash, tr.y());
            ++n;
        }
        l.Add(n);
        l.Text(Hex64(hash));
    }

    private static void MixLine(ref ulong hash, BLOCK_LINE_IT it, int y)
    {
        short start = it.get_line(unchecked((short)y), out short xext);
        Mix(ref hash, start);
        Mix(ref hash, xext);
    }

    private static void PutLines(Line l, PDBLK p, BLOCK_LINE_IT reuse)
    {
        int lo = p.bounding_box().bottom();
        int hi = p.bounding_box().top();
        int count = hi - lo;
        ulong hash = kFnvBasis;
        {
            BLOCK_LINE_IT it = new BLOCK_LINE_IT(p);
            for (int y = lo; y < hi; ++y)
            {
                MixLine(ref hash, it, y);
            }
        }
        {
            BLOCK_LINE_IT it = new BLOCK_LINE_IT(p);
            for (int y = hi - 1; y >= lo; --y)
            {
                MixLine(ref hash, it, y);
            }
        }
        if (count > 0)
        {
            int step = (count % 7 != 0) ? 7 : ((count % 11 != 0) ? 11 : 13);
            BLOCK_LINE_IT it = new BLOCK_LINE_IT(p);
            for (int k = 0; k < count; ++k)
            {
                int y = lo + (int)(((long)k * step) % count);
                MixLine(ref hash, it, y);
            }
            reuse.set_to_block(p);
            for (int y = lo; y < hi; ++y)
            {
                MixLine(ref hash, reuse, y);
            }
        }
        l.Add(count);
        l.Text(Hex64(hash));
    }

    private static void PutMask(Line l, PDBLK p, FCOORD rr)
    {
        TBOX rb = p.bounding_box();
        rb.rotate(rr);
        long area = (long)rb.width() * rb.height();
        if (area > 300000)
        {
            l.Tag("skip");
            return;
        }
        Image img = p.render_mask(rr, out TBOX maskBox);
        PutBox(l, maskBox);
        Leptonica.Pix? pix = img.Pix;
        if (pix == null)
        {
            l.Tag("null");
            return;
        }
        int w = pix.Width;
        int h = pix.Height;
        int wpl = pix.Wpl;
        uint[] data = pix.Data;
        ulong hash = kFnvBasis;
        long ones = 0;
        for (int y = 0; y < h; ++y)
        {
            for (int j = 0; j < wpl; ++j)
            {
                uint v = data[y * wpl + j];
                if (j == wpl - 1 && (w & 31) != 0)
                {
                    v &= ~0u << (32 - (w & 31));
                }
                Mix(ref hash, v);
                ones += BitOperations.PopCount(v);
            }
        }
        l.Add(w);
        l.Add(h);
        l.Add(ones);
        l.Text(Hex64(hash));
    }

    // Mirror of run_scenario in tests/native/polyblk/harness.cpp, driven by the parsed inputs.
    private static string RunScenario(string expectedLine)
    {
        int bar = expectedLine.IndexOf(" |", StringComparison.Ordinal);
        Tokens t = new Tokens(expectedLine.Substring(0, bar));
        Line res = new Line();
        Assert.Equal("S", t.Next());
        int n = t.Int();

        PolyBlockType typeA = (PolyBlockType)t.Int();
        List<(int, int)> ptsA = t.Pts();
        PolyBlockType typeB = (PolyBlockType)t.Int();
        int ctorB = t.Int();
        TBOX boxB = new TBOX();
        List<(int, int)> ptsB = new List<(int, int)>();
        if (ctorB == 2)
        {
            short l0 = (short)t.Int();
            short b0 = (short)t.Int();
            short r0 = (short)t.Int();
            short t0 = (short)t.Int();
            boxB = new TBOX(l0, b0, r0, t0);
        }
        else
        {
            ptsB = t.Pts();
        }
        FCOORD rot = new FCOORD(t.Float(), t.Float());
        FCOORD rot2 = new FCOORD(t.Float(), t.Float());
        int shiftx = t.Int();
        int shifty = t.Int();
        int xmin = t.Int();
        int ymin = t.Int();
        int xmax = t.Int();
        int ymax = t.Int();
        List<(int, int)> leftPts = t.Pts();
        List<(int, int)> rightPts = t.Pts();

        string inputPart = expectedLine.Substring(0, bar);

        POLY_BLOCK A = MakeBlock(ptsA, typeA);
        POLY_BLOCK B = ctorB == 2 ? new POLY_BLOCK(boxB, typeB) : MakeBlock(ptsB, typeB);

        res.Tag("A");
        PutBlock(res, A);
        res.Tag("B");
        PutBlock(res, B);
        res.Tag("WA");
        PutWinding(res, A);
        res.Tag("WB");
        PutWinding(res, B);
        res.Tag("WAB");
        {
            ICOORDELT_IT it = new ICOORDELT_IT(B.points());
            ulong h = kFnvBasis;
            do
            {
                Mix(ref h, A.winding_number(it.Data().coord));
                it.Forward();
            }
            while (!it.AtFirst());
            it.SetToList(A.points());
            do
            {
                Mix(ref h, B.winding_number(it.Data().coord));
                it.Forward();
            }
            while (!it.AtFirst());
            res.Text(Hex64(h));
        }
        res.Tag("C");
        res.Add(A.contains(B) ? 1 : 0);
        res.Add(B.contains(A) ? 1 : 0);
        res.Add(A.overlap(B) ? 1 : 0);
        res.Add(B.overlap(A) ? 1 : 0);
        res.Add(A.contains(A) ? 1 : 0);
        res.Add(A.overlap(A) ? 1 : 0);
        res.Tag("LA");
        PutScanlines(res, A);
        res.Tag("LB");
        PutScanlines(res, B);

        POLY_BLOCK R1 = CopyBlock(A);
        R1.rotate(rot);
        res.Tag("R1");
        PutBlock(res, R1);
        res.Tag("LR1");
        PutScanlines(res, R1);
        POLY_BLOCK R2 = CopyBlock(A);
        R2.reflect_in_y_axis();
        res.Tag("R2");
        PutBlock(res, R2);
        res.Tag("LR2");
        PutScanlines(res, R2);
        R2.reflect_in_y_axis();
        res.Tag("R2b");
        PutBlock(res, R2);
        POLY_BLOCK R3 = CopyBlock(A);
        R3.move(Pt(shiftx, shifty));
        res.Tag("R3");
        PutBlock(res, R3);
        POLY_BLOCK R4 = CopyBlock(B);
        R4.rotate(rot2);
        R4.reflect_in_y_axis();
        R4.move(Pt(shiftx, shifty));
        res.Tag("R4");
        PutBlock(res, R4);
        res.Tag("R4c");
        res.Add(R1.contains(R4) ? 1 : 0);
        res.Add(R4.contains(R1) ? 1 : 0);
        res.Add(R1.overlap(R4) ? 1 : 0);
        res.Add(R4.overlap(R1) ? 1 : 0);
        res.Tag("WR4");
        PutWinding(res, R4);

        PDBLK pd1 = new PDBLK(unchecked((short)xmin), unchecked((short)ymin), unchecked((short)xmax), unchecked((short)ymax));
        res.Tag("P1");
        PutPdblk(res, pd1);
        res.Add(pd1.index());
        pd1.set_index(n);
        res.Add(pd1.index());
        res.Add(pd1.poly_block() == null ? 1 : 0);
        PutPdContains(res, pd1);
        PutRects(res, pd1);
        BLOCK_LINE_IT reuse = new BLOCK_LINE_IT(pd1);
        res.Tag("L1");
        PutLines(res, pd1, reuse);

        PDBLK pd2 = new PDBLK(unchecked((short)xmin), unchecked((short)ymin), unchecked((short)xmax), unchecked((short)ymax));
        pd2.set_sides(MakeList(leftPts), MakeList(rightPts));
        res.Tag("P2");
        PutPdblk(res, pd2);
        PutPdContains(res, pd2);
        PutRects(res, pd2);
        res.Tag("L2");
        PutLines(res, pd2, reuse);
        {
            pd2.bounding_box(out ICOORD bl, out ICOORD tr);
            res.Add(bl.x());
            res.Add(bl.y());
            res.Add(tr.x());
            res.Add(tr.y());
        }
        PDBLK pd3 = new PDBLK();
        pd3.operator_assign(pd2);
        res.Tag("P3");
        PutPdblk(res, pd3);
        res.Add(pd3.index());
        res.Add(pd3.poly_block() == null ? 1 : 0);
        PutPdContains(res, pd3);
        pd2.move(Pt(shiftx, shifty));
        res.Tag("P2m");
        PutPdblk(res, pd2);
        PutPdContains(res, pd2);
        PutRects(res, pd2);
        res.Tag("L2m");
        PutLines(res, pd2, reuse);
        pd1.move(Pt(-shiftx, shifty));
        res.Tag("P1m");
        PutPdblk(res, pd1);
        PutPdContains(res, pd1);
        pd1.move(Pt(shiftx, -shifty));

        FCOORD[] rotations = { new FCOORD(1.0f, 0.0f), rot, new FCOORD(0.0f, 1.0f), rot2 };
        res.Tag("M1");
        foreach (FCOORD r in rotations)
        {
            PutMask(res, pd1, r);
        }
        pd1.set_poly_block(CopyBlock(A));
        res.Tag("PB");
        res.Add(pd1.poly_block() != null ? 1 : 0);
        res.Add((int)pd1.poly_block()!.isA());
        PutBox(res, pd1.poly_block()!.bounding_box());
        res.Tag("M2");
        foreach (FCOORD r in rotations)
        {
            PutMask(res, pd1, r);
        }
        // The harness widens the right and top edge of this block by its own pads; they are the
        // difference between the PDBLK box and the polygon box and are recovered from the input.
        TBOX bbA = A.bounding_box();
        int padr = xmax - bbA.right();
        int padt = ymax - bbA.top();
        PDBLK pd4 = new PDBLK(unchecked((short)(xmin + shiftx / 8)), unchecked((short)(ymin + shifty / 8)),
                              unchecked((short)(xmax + padr)), unchecked((short)(ymax + padt)));
        pd4.set_poly_block(CopyBlock(R1));
        res.Tag("M3");
        foreach (FCOORD r in rotations)
        {
            PutMask(res, pd4, r);
        }
        pd4.set_poly_block(null);

        return inputPart + " |" + res;
    }

    [Fact]
    public void NativeScenariosMatch()
    {
        string? path = Environment.GetEnvironmentVariable("TESS_POLYBLK_EXPECTED");
        if (string.IsNullOrEmpty(path))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_POLYBLK_EXPECTED is required in CI.");
            output.WriteLine("TESS_POLYBLK_EXPECTED is not set; native polygon block comparison was not run.");
            return;
        }
        int scenarios = 0;
        foreach (string native in File.ReadLines(path))
        {
            string managed = RunScenario(native);
            Assert.True(native == managed, $"Scenario {scenarios}:\nnative  '{native}'\nmanaged '{managed}'.");
            scenarios++;
        }
        Assert.True(scenarios >= kMinScenarios, $"only {scenarios} scenarios in the reference");
        output.WriteLine($"{scenarios} scenarios compared.");
    }

    // The scenarios must exercise the interesting paths, so that a harness change cannot silently
    // shrink the coverage of the comparison.
    [Fact]
    public void ScenariosCoverTheInterestingPaths()
    {
        string? path = Environment.GetEnvironmentVariable("TESS_POLYBLK_EXPECTED");
        if (string.IsNullOrEmpty(path))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_POLYBLK_EXPECTED is required in CI.");
            return;
        }
        int scenarios = 0;
        int containsAB = 0;
        int containsBA = 0;
        int overlaps = 0;
        int noOverlap = 0;
        int maskWithPixels = 0;
        int maskNull = 0;
        int maskSkipped = 0;
        int withRuns = 0;
        foreach (string line in File.ReadLines(path))
        {
            scenarios++;
            string[] t = line.Split(' ');
            int c = Array.IndexOf(t, "C");
            containsAB += t[c + 1] == "1" ? 1 : 0;
            containsBA += t[c + 2] == "1" ? 1 : 0;
            overlaps += t[c + 3] == "1" ? 1 : 0;
            noOverlap += t[c + 3] == "0" ? 1 : 0;
            withRuns += t[Array.IndexOf(t, "LA") + 1] != "0" ? 1 : 0;
            int k = Array.IndexOf(t, "M2") + 1;
            for (int r = 0; r < 4; r++)
            {
                if (t[k] == "skip")
                {
                    maskSkipped++;
                    k += 1;
                }
                else if (t[k + 4] == "null")
                {
                    maskNull++;
                    k += 5;
                }
                else
                {
                    maskWithPixels += long.Parse(t[k + 6]) > 0 ? 1 : 0;
                    k += 8;
                }
            }
        }
        Assert.True(scenarios >= kMinScenarios);
        Assert.True(containsAB > 200, $"containsAB {containsAB}");
        Assert.True(containsBA > 200, $"containsBA {containsBA}");
        Assert.True(overlaps > 500, $"overlaps {overlaps}");
        Assert.True(noOverlap > 200, $"noOverlap {noOverlap}");
        Assert.True(withRuns > 1000, $"withRuns {withRuns}");
        Assert.True(maskWithPixels > 2000, $"maskWithPixels {maskWithPixels}");
        Assert.True(maskNull > 50, $"maskNull {maskNull}");
        Assert.True(maskSkipped > 100, $"maskSkipped {maskSkipped}");
    }
}
