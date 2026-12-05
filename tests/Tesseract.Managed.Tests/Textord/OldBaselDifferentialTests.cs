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
        while (pos < expected.Length && !ended)
        {
            string line = expected[pos];
            if (line.StartsWith("I ", StringComparison.Ordinal))
            {
                string[] t = line.Split(' ');
                string key = t[1];
                string binPath;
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
                List<string> actual = RunImage(key, bin);
                lines += actual.Count;
                MR.Compare(actual, expected, ref pos, key);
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
        Assert.True(images >= 6, $"Only {images} images in the reference.");
        if (MR.IsCi())
        {
            // 7 pages and 8 blocks, thresholding method 0.
            Assert.Equal(15, corpusImages);
        }
        output.WriteLine($"images {images}, result lines {lines}");
    }
}
