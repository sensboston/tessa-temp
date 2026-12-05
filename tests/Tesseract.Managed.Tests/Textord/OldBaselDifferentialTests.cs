// Differential test for textord/oldbasel (Textord.make_old_baselines and the functions it calls)
// against the real upstream code (tests/native/oldbasel/harness.cpp).
//
// The harness and this test prepare the blocks the same way: the real TextordPage up to make_rows,
// make_rows, separate_underlines and pre_associate_blobs (the helpers of MakerowDifferentialTests,
// which are shared). The call under test is then made, and the blocks before and after it are
// written as lines; every line must equal the reference. The scenarios are mirrored from the
// harness: keep both files in step.
//
// TESS_OLDBASEL_EXPECTED names the harness output, TESS_OLDBASEL_REFERENCE the directory with the
// synthetic images, TESS_BINARIZE_REFERENCE the binarized corpus pages. In CI a missing reference is
// a failure; locally the test is skipped.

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
using TO_BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>.Iterator;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;
using TO_ROW_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>.Iterator;
using TO_ROW_LIST = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>;
using CCStructBase = Tesseract.CCStruct.CCStruct;
using TextordClass = Tesseract.Textord.Textord;

namespace Tesseract.Tests.Textord;

using MR = MakerowDifferentialTests;

public sealed class OldBaselDifferentialTests
{
    private readonly ITestOutputHelper output;

    // The x-height variants of oldbasel.cpp (the same settings as the harness).
    private static readonly (string, string)[] kOldXh = { ("textord_old_xheight", "1") };
    private static readonly (string, string)[] kReallyOld = { ("textord_really_old_xheight", "1") };

    public OldBaselDifferentialTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    // oldbasel.cpp: Textord::make_old_baselines on the blocks of a page, after make_rows, with the
    // separate_underlines and pre_associate_blobs stages before it (as in the harness, run_oldbl).
    private static void RunOldBl(List<string> output, string name, MR.Pages pg, int kind,
                                 (string, string)[] settings)
    {
        MR.Prep p = MR.Prepare(pg, kind, kind == 0 ? PageSegMode.PSM_SINGLE_BLOCK : PageSegMode.PSM_AUTO, false);
        p.E.Set(settings);
        Makerow mr = p.E.Tx.makerow;
        ICOORD page_tr = MR.PageTr(p);
        float g = mr.make_rows(page_tr, p.tbs);
        MR.Emit(output, name + ":g", MR.F(g));
        TO_BLOCK_IT block_it = new TO_BLOCK_IT(p.tbs);
        int idx = 0;
        for (block_it.MarkCyclePt(); !block_it.CycledList(); block_it.Forward(), ++idx)
        {
            TO_BLOCK block = block_it.Data();
            string bas = name + ":b" + MR.N(idx);
            FCOORD rotation = new FCOORD(1.0f, 0.0f);
            mr.separate_underlines(block, g, rotation, true);
            mr.pre_associate_blobs(page_tr, block, rotation, true);
            // The first loop of make_spline_rows: empty rows go, the others get a spline.
            TO_ROW_IT row_it = new TO_ROW_IT(block.get_rows());
            row_it.MoveToFirst();
            for (row_it.MarkCyclePt(); !row_it.CycledList(); row_it.Forward())
            {
                if (row_it.Data().blob_list().Empty())
                {
                    row_it.Extract();
                }
                else
                {
                    mr.make_baseline_spline(row_it.Data(), block);
                }
            }
            MR.EmitBlock(output, bas + ":in", block);
            p.E.Tx.make_old_baselines(block, g);
            MR.EmitBlock(output, bas + ":out", block);
        }
    }

    private static List<string> RunImage(string key, Pix bin)
    {
        List<string> output = new List<string>();
        MR.Pages pg = new MR.Pages();
        pg.bin = bin;
        pg.img = new Image(bin);
        pg.w = bin.Width;
        pg.h = bin.Height;
        pg.grey = MR.MakeGrey(bin);
        pg.thr_half = MR.MakeThresholds(pg.w, pg.h, 2);
        pg.thr_same = MR.MakeThresholds(pg.w, pg.h, 1);
        output.Add("I " + key + " " + MR.N(pg.w) + " " + MR.N(pg.h));

        RunOldBl(output, "ob_block", pg, 0, MR.kNoSettings);
        RunOldBl(output, "ob_two", pg, 3, MR.kNoSettings);
        RunOldBl(output, "ob_v1", pg, 0, MR.kVar1);
        RunOldBl(output, "ob_v3", pg, 0, MR.kVar3);
        output.Add("ENDIMAGE");
        return output;
    }

    // The x-height variants (the second pass of the harness, after every default scenario).
    private static List<string> RunImageXh(string key, Pix bin)
    {
        List<string> output = new List<string>();
        MR.Pages pg = new MR.Pages();
        pg.bin = bin;
        pg.img = new Image(bin);
        pg.w = bin.Width;
        pg.h = bin.Height;
        pg.grey = MR.MakeGrey(bin);
        pg.thr_half = MR.MakeThresholds(pg.w, pg.h, 2);
        pg.thr_same = MR.MakeThresholds(pg.w, pg.h, 1);
        output.Add("I " + key + " " + MR.N(pg.w) + " " + MR.N(pg.h));
        RunOldBl(output, "ob_xh", pg, 0, kOldXh);
        RunOldBl(output, "ob_xh_two", pg, 3, kOldXh);
        RunOldBl(output, "ob_rxh", pg, 0, kReallyOld);
        RunOldBl(output, "ob_rxh_two", pg, 3, kReallyOld);
        output.Add("ENDIMAGE");
        return output;
    }


    // ---- standalone functions on LCG sets (the mirror of the harness suites) ----------------------
    // The sets are small integers divided by powers of two, so every value is exact. Every argument
    // is drawn in its own statement, as in the harness.

    private static void GenBoxes(ref MR.Rng g, int n, List<TBOX> boxes)
    {
        int x = g.Range(0, 10);
        for (int i = 0; i < n; ++i)
        {
            int w = g.Range(2, 12);
            int bottom = g.Range(0, 20);
            int top = bottom + g.Range(5, 40);
            boxes.Add(MR.MkBox(x, bottom, x + w, top));
            int gap = g.Range(0, 3);
            x += w + gap;
        }
    }

    private static QSPLINE LineSpline(ref MR.Rng g, int x0, int x1)
    {
        int[] xstarts = { x0, x1 };
        double slope = (double)g.Range(-8, 8) / 64.0;
        double c = (double)g.Range(0, 30);
        double[] coeffs = { 0.0, slope, c };
        return new QSPLINE(1, xstarts, coeffs);
    }

    private static void SuiteChoosePartition(List<string> output)
    {
        MR.Rng g = new MR.Rng { state = 0x3001UL };
        List<string> lines = new List<string>();
        for (int c = 0; c < 300; ++c)
        {
            float diff = (float)g.Range(-40, 40) / 8.0f;
            float[] partdiffs = new float[6];
            for (int i = 0; i < 6; ++i)
            {
                partdiffs[i] = (float)g.Range(-40, 40) / 8.0f;
            }
            int lastpart = g.Range(0, 5);
            float jumplimit = (float)g.Range(1, 16) / 16.0f;
            float drift = (float)g.Range(-8, 8) / 8.0f;
            float lastdelta = (float)g.Range(-8, 8) / 8.0f;
            int partcount = g.Range(0, 3);
            int r = OldBasel.choose_partition(diff, partdiffs, lastpart, jumplimit, ref drift, ref lastdelta,
                                              ref partcount);
            string s = MR.N(r) + " " + MR.F(drift) + " " + MR.F(lastdelta) + " " + MR.N(partcount);
            for (int i = 0; i < 6; ++i)
            {
                s += " " + MR.F(partdiffs[i]);
            }
            lines.Add(s);
        }
        MR.Emit(output, "lcg_choose_partition", lines);
    }

    private static void SuitePartitionLine(List<string> output)
    {
        MR.Rng g = new MR.Rng { state = 0x3002UL };
        OldBasel ob = new OldBasel(new LstmParams().GlobalParams);
        List<string> lines = new List<string>();
        for (int c = 0; c < 200; ++c)
        {
            int n = g.Range(3, 30);
            List<TBOX> boxes = new List<TBOX>();
            GenBoxes(ref g, n, boxes);
            int x0 = boxes[0].left();
            int x1 = boxes[boxes.Count - 1].right();
            QSPLINE sp = LineSpline(ref g, x0, x1);
            float jumplimit = (float)g.Range(10, 40) / 64.0f;
            int numparts = 0;
            byte[] partids = new byte[n];
            int[] partsizes = new int[6];
            float[] ydiffs = new float[n];
            int biggest = ob.partition_line(boxes.ToArray(), n, ref numparts, partids, partsizes, sp, jumplimit,
                                            ydiffs);
            string s = MR.N(biggest) + " " + MR.N(numparts);
            for (int i = 0; i < n; ++i)
            {
                s += " " + MR.N(partids[i]);
            }
            for (int i = 0; i < 6; ++i)
            {
                s += " " + MR.N(partsizes[i]);
            }
            for (int i = 0; i < n; ++i)
            {
                s += " " + MR.F(ydiffs[i]);
            }
            lines.Add(s);
        }
        MR.Emit(output, "lcg_partition_line", lines);
    }

    private static void SuiteGetYdiffs(List<string> output)
    {
        MR.Rng g = new MR.Rng { state = 0x3003UL };
        List<string> lines = new List<string>();
        for (int c = 0; c < 200; ++c)
        {
            int n = g.Range(3, 30);
            List<TBOX> boxes = new List<TBOX>();
            GenBoxes(ref g, n, boxes);
            int x0 = boxes[0].left();
            int x1 = boxes[boxes.Count - 1].right();
            QSPLINE sp = LineSpline(ref g, x0, x1);
            float[] ydiffs = new float[n];
            int r = OldBasel.get_ydiffs(boxes.ToArray(), n, sp, ydiffs);
            string s = MR.N(r);
            for (int i = 0; i < n; ++i)
            {
                s += " " + MR.F(ydiffs[i]);
            }
            lines.Add(s);
        }
        MR.Emit(output, "lcg_get_ydiffs", lines);
    }

    private static void SuiteMergeOldblParts(List<string> output)
    {
        MR.Rng g = new MR.Rng { state = 0x3004UL };
        List<string> lines = new List<string>();
        for (int c = 0; c < 200; ++c)
        {
            int n = g.Range(3, 30);
            List<TBOX> boxes = new List<TBOX>();
            GenBoxes(ref g, n, boxes);
            byte[] partids = new byte[n];
            int[] partsizes = new int[6];
            for (int i = 0; i < n; ++i)
            {
                int id = g.Range(0, 3);
                partids[i] = (byte)id;
                partsizes[id]++;
            }
            int biggest = 0;
            for (int p = 1; p < 4; ++p)
            {
                if (partsizes[p] > partsizes[biggest])
                {
                    biggest = p;
                }
            }
            float jumplimit = (float)g.Range(10, 40) / 64.0f;
            OldBasel.merge_oldbl_parts(boxes.ToArray(), n, partids, partsizes, biggest, jumplimit);
            string s = "";
            for (int i = 0; i < n; ++i)
            {
                s += " " + MR.N(partids[i]);
            }
            for (int i = 0; i < 6; ++i)
            {
                s += " " + MR.N(partsizes[i]);
            }
            lines.Add(s);
        }
        MR.Emit(output, "lcg_merge_oldbl_parts", lines);
    }

    private static void SuiteSegmentSpline(List<string> output)
    {
        MR.Rng g = new MR.Rng { state = 0x3005UL };
        List<string> lines = new List<string>();
        for (int c = 0; c < 300; ++c)
        {
            int n = g.Range(3, 20);
            int[] xcoords = new int[20];
            int[] ycoords = new int[20];
            int x = g.Range(0, 10);
            for (int i = 0; i < n; ++i)
            {
                xcoords[i] = x;
                int step = g.Range(1, 6);
                x += step;
                ycoords[i] = g.Range(-20, 20);
            }
            int degree = g.Range(1, 2);
            int[] xstarts = new int[24];
            int segs = OldBasel.segment_spline(xcoords, ycoords, degree, n, xstarts);
            string s = MR.N(segs);
            int last = segs < 0 ? 0 : (segs > 23 ? 23 : segs);
            for (int i = 0; i <= last; ++i)
            {
                s += " " + MR.N(xstarts[i]);
            }
            lines.Add(s);
        }
        MR.Emit(output, "lcg_segment_spline", lines);
    }

    private static void SuiteFirstXheight(List<string> output, bool oldVersion)
    {
        MR.Rng g = new MR.Rng { state = oldVersion ? 0x3006UL : 0x3007UL };
        OldBasel ob = new OldBasel(new LstmParams().GlobalParams);
        List<string> lines = new List<string>();
        for (int c = 0; c < 120; ++c)
        {
            int bas = g.Range(20, 60);
            int sl = g.Range(-30, 30);
            int xh = g.Range(6, 14);
            int extra = g.Range(0, 6);
            int lineSize = xh * 2 + extra;
            int n = g.Range(4, 20);
            int x0 = g.Range(0, 10);
            TO_ROW row = MR.GenRow(ref g, n, bas, sl, xh, lineSize, false, x0);
            int blobs = MR.ListToVector(row.blob_list()).Count;
            TBOX[] boxes = new TBOX[blobs];
            for (int i = 0; i < blobs; ++i)
            {
                boxes[i] = MR.MkBox(0, 0, 0, 0);
            }
            bool holed = false;
            int outcount = 0;
            int lineheight = ob.get_blob_coords(row, lineSize, boxes, ref holed, ref outcount);
            if (outcount < 1)
            {
                lines.Add("skip " + MR.N(outcount));
                continue;
            }
            int[] xs = { boxes[0].left(), boxes[outcount - 1].right() };
            double[] coeffs = { 0.0, (double)sl / 1000.0, (double)bas };
            row.baseline = new QSPLINE(1, xs, coeffs);
            if (oldVersion)
            {
                int jl = g.Range(5, 30);
                float jumplimit = (float)jl / 16.0f;
                ob.old_first_xheight(row, boxes, xh, outcount, row.baseline, jumplimit);
            }
            else
            {
                ob.make_first_xheight(row, boxes, xh, lineSize, outcount, row.baseline);
            }
            lines.Add(MR.N(lineheight) + " " + MR.RowLine(row));
        }
        MR.Emit(output, oldVersion ? "lcg_old_first_xheight" : "lcg_make_first_xheight", lines);
    }

    private static List<string> RunSuites()
    {
        List<string> output = new List<string>();
        SuiteChoosePartition(output);
        SuitePartitionLine(output);
        SuiteGetYdiffs(output);
        SuiteMergeOldblParts(output);
        SuiteSegmentSpline(output);
        SuiteFirstXheight(output, false);
        SuiteFirstXheight(output, true);
        return output;
    }

    private static void Compare(List<string> actual, string[] expected, ref int pos, string what)
    {
        MR.Compare(actual, expected, ref pos, what);
    }

    [Fact]
    public void OldBaselMatchesNative()
    {
        string? expectedPath = MR.Env("TESS_OLDBASEL_EXPECTED");
        string? reference = MR.Env("TESS_OLDBASEL_REFERENCE");
        string? binarize = MR.Env("TESS_BINARIZE_REFERENCE");
        if (expectedPath == null || reference == null || binarize == null)
        {
            Assert.False(MR.IsCi(),
                "TESS_OLDBASEL_EXPECTED, TESS_OLDBASEL_REFERENCE and TESS_BINARIZE_REFERENCE must be set in CI.");
            return;
        }
        Assert.True(File.Exists(expectedPath), $"Missing oldbasel reference: {expectedPath}");

        string[] expected = File.ReadAllLines(expectedPath);
        int pos = 0;
        int images = 0;
        int corpusImages = 0;
        long lines = 0;
        bool ended = false;
        bool xhPass = false;
        while (pos < expected.Length && !ended)
        {
            string line = expected[pos];
            if (line == "XHPASS")
            {
                pos++;
                xhPass = true;
            }
            else if (line.StartsWith("I ", StringComparison.Ordinal))
            {
                string[] t = line.Split(' ');
                string key = t[1];
                string binPath;
                if (key.StartsWith("binarize/", StringComparison.Ordinal))
                {
                    binPath = Path.Combine(binarize, key.Substring("binarize/".Length));
                    if (!xhPass)
                    {
                        corpusImages++;
                    }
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
                List<string> actual = xhPass ? RunImageXh(key, bin) : RunImage(key, bin);
                lines += actual.Count;
                MR.Compare(actual, expected, ref pos, key);
                if (!xhPass)
                {
                    images++;
                }
            }
            else if (line == "SUITES")
            {
                pos++;
                Compare(RunSuites(), expected, ref pos, "suites");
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
        if (MR.IsCi())
        {
            // 7 pages and 8 blocks, thresholding method 0.
            Assert.Equal(15, corpusImages);
        }
        output.WriteLine($"images {images}, result lines {lines}");
    }
}
