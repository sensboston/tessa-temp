// Differential coverage for the pinned upstream textord implementations in
// tests/native/textord/harness.cpp: blkocc.cpp, underlin.cpp/fpchop.cpp and sortflts.cpp.
// The oracle and managed side use identical synthetic outline words plus C_BLOBs made by running
// block_edges and ConstructBlobsFromOutlines on the same method-0 binarized corpus pages. Numeric
// float results are serialized as IEEE bits; underline restoration emits every resulting chain code.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.Textord;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using C_OUTLINE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>;
using ICOORDELT_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>.Iterator;
using TO_ROW_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>.Iterator;

namespace Tesseract.Tests.Textord;

public sealed class TextordDifferentialTests
{

    private static string N(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static uint FBits(float value) => BitConverter.SingleToUInt32Bits(value);

    private static string Hex32(uint value) => value.ToString("x8", CultureInfo.InvariantCulture);

    private static string BoxText(TBOX box) =>
        N(box.left()) + "," + N(box.bottom()) + "," + N(box.right()) + "," + N(box.top());

    private static C_OUTLINE Rectangle(int left, int bottom, int right, int top)
    {
        List<ICOORD> steps = new List<ICOORD>();
        for (int x = left; x < right; ++x)
        {
            steps.Add(new ICOORD(1, 0));
        }
        for (int y = bottom; y < top; ++y)
        {
            steps.Add(new ICOORD(0, 1));
        }
        for (int x = right; x > left; --x)
        {
            steps.Add(new ICOORD(-1, 0));
        }
        for (int y = top; y > bottom; --y)
        {
            steps.Add(new ICOORD(0, -1));
        }
        return new C_OUTLINE(new ICOORD((short)left, (short)bottom), steps);
    }

    private static C_BLOB Blob(params (int left, int bottom, int right, int top)[] rectangles)
    {
        List<C_OUTLINE> outlines = new List<C_OUTLINE>(rectangles.Length);
        foreach ((int left, int bottom, int right, int top) in rectangles)
        {
            outlines.Add(Rectangle(left, bottom, right, top));
        }
        return new C_BLOB(outlines);
    }

    private static (string Name, (int left, int bottom, int right, int top)[] Rectangles,
                    int Baseline, int Xheight)[] SyntheticScenarios() => new[]
    {
        ("underline_word", new[]
        {
            (0, -3, 31, -1), (3, 1, 8, 10), (12, 1, 17, 10), (21, 1, 26, 10),
        }, 0, 10),
        ("plain_word", new[]
        {
            (3, 1, 8, 10), (12, 1, 17, 10), (21, 1, 26, 10),
        }, 0, 10),
        ("overline_word", new[]
        {
            (0, 12, 31, 14), (3, 1, 8, 10), (12, 1, 17, 10), (21, 1, 26, 10),
        }, 0, 10),
        ("descender_word", new[]
        {
            (3, 1, 8, 10), (12, -5, 17, 10), (21, 1, 26, 10),
        }, 0, 10),
        ("touching_baseline", new[]
        {
            (5, 0, 15, 10),
        }, 0, 10),
    };

    private static QSPLINE ConstantBaseline(int left, int right, double y) =>
        new QSPLINE(1, new[] { left, right }, new[] { 0.0, 0.0, y });

    private static List<string> RunSyntheticBlkOcc()
    {
        List<string> lines = new List<string>();
        (string Name, (int left, int bottom, int right, int top)[] Rectangles,
         int Baseline, int Xheight)[] scenarios = SyntheticScenarios();
        lines.Add("SYNTHETIC " + N(scenarios.Length));
        foreach (var scenario in scenarios)
        {
            C_BLOB blob = Blob(scenario.Rectangles);
            TBOX box = blob.bounding_box();
            bool result = BlkOcc.test_underline(false, blob, (short)scenario.Baseline,
                                                (short)scenario.Xheight);
            lines.Add("G " + scenario.Name + " " + BoxText(box) + " " + N(scenario.Baseline) + " " +
                      N(scenario.Xheight) + " " + (result ? "1" : "0"));
        }
        return lines;
    }

    private static List<string> RunSyntheticUnderlin()
    {
        List<string> lines = new List<string>();
        (string Name, (int left, int bottom, int right, int top)[] Rectangles,
         int Baseline, int Xheight)[] scenarios = SyntheticScenarios();
        lines.Add("SYNTHETIC " + N(scenarios.Length));
        foreach (var scenario in scenarios)
        {
            C_BLOB blob = Blob(scenario.Rectangles);
            BLOBNBOX blobBox = new BLOBNBOX(blob);
            TBOX box = blob.bounding_box();
            QSPLINE baseline = ConstantBaseline(box.left() - 1, box.right() + 1, scenario.Baseline);
            List<ICOORDELT> cells = new List<ICOORDELT>();
            float xheight = scenario.Xheight;
            Underlin.find_underlined_blobs(blobBox, baseline, xheight, 0.0f, cells);
            StringBuilder line = new StringBuilder();
            line.Append("P ").Append(scenario.Name).Append(' ').Append(Hex32(FBits(xheight))).Append(' ')
                .Append(Hex32(FBits(0.0f))).Append(' ').Append(N(cells.Count));
            foreach (ICOORDELT cell in cells)
            {
                line.Append(' ').Append(N(cell.x())).Append(',').Append(N(cell.y()));
            }
            lines.Add(line.ToString());
        }
        return lines;
    }

    private static List<string> RunRowSelection()
    {
        List<string> lines = new List<string>();
        C_BLOB blob = Blob(SyntheticScenarios()[0].Rectangles);
        BLOBNBOX candidate = new BLOBNBOX(blob);
        List<TO_ROW> rows = new List<TO_ROW>();
        foreach (double y in new[] { 20.0, 0.0, -20.0 })
        {
            rows.Add(new TO_ROW
            {
                baseline = ConstantBaseline(-5, 35, y),
                xheight = 10.0f,
                ascrise = 2.0f,
                descdrop = 2.0f,
            });
        }
        TO_ROW? selected = Underlin.most_overlapping_row(rows, candidate);
        lines.Add("ROWSEL underline_word " + N(selected == null ? -1 : rows.IndexOf(selected)));

        C_BLOB emptyCandidateBlob = Blob(SyntheticScenarios()[0].Rectangles);
        BLOBNBOX emptyCandidate = new BLOBNBOX(emptyCandidateBlob);
        lines.Add("ROWSEL empty " + (Underlin.most_overlapping_row(Array.Empty<TO_ROW>(), emptyCandidate) == null
            ? "-1" : "0"));
        return lines;
    }

    private static string FullBlobText(C_BLOB blob)
    {
        StringBuilder text = new StringBuilder();
        TBOX box = blob.bounding_box();
        text.Append(BoxText(box)).Append(" area=").Append(N(blob.area()))
            .Append(" perimeter=").Append(N(blob.perimeter()))
            .Append(" outer=").Append(N(blob.outer_area())).Append(" outlines=");
        C_OUTLINE_LIST outlines = blob.out_list();
        text.Append(N(outlines.Length()));
        C_OUTLINE_IT it = new C_OUTLINE_IT(outlines);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            AppendOutline(text, it.Data());
        }
        return text.ToString();
    }

    private static void AppendOutline(StringBuilder text, C_OUTLINE outline)
    {
        TBOX box = outline.bounding_box();
        text.Append('{').Append(N(outline.start_pos().x())).Append(',').Append(N(outline.start_pos().y()))
            .Append(';').Append(BoxText(box)).Append(';')
            .Append(outline.flag(C_OUTLINE_FLAGS.COUT_INVERSE) ? '1' : '0').Append(';')
            .Append(N(outline.pathlength())).Append(':');
        for (int i = 0; i < outline.pathlength(); ++i)
        {
            if (i != 0)
            {
                text.Append(',');
            }
            text.Append(N(outline.chain_code(i)));
        }
        C_OUTLINE_LIST children = outline.child();
        text.Append(';').Append(N(children.Length()));
        C_OUTLINE_IT childIt = new C_OUTLINE_IT(children);
        for (childIt.MarkCyclePt(); !childIt.CycledList(); childIt.Forward())
        {
            AppendOutline(text, childIt.Data());
        }
        text.Append('}');
    }

    private static List<BLOBNBOX> SnapshotBlobs(BLOBNBOX_LIST blobs)
    {
        List<BLOBNBOX> result = new List<BLOBNBOX>(blobs.Length());
        BLOBNBOX_IT iterator = new BLOBNBOX_IT(blobs);
        for (iterator.MarkCyclePt(); !iterator.CycledList(); iterator.Forward())
        {
            result.Add(iterator.Data());
        }
        return result;
    }

    private static void AppendBlobList(List<string> lines, string label, List<BLOBNBOX> blobs)
    {
        for (int index = 0; index < blobs.Count; ++index)
        {
            lines.Add(label + " " + N(index) + " " + FullBlobText(blobs[index].cblob()!));
        }
        lines.Add(label + "_COUNT " + N(blobs.Count));
    }

    private static List<string> RunRestore()
    {
        List<string> lines = new List<string>();
        {
            TO_BLOCK block = new TO_BLOCK();
            BLOBNBOX_IT underlineIterator = new BLOBNBOX_IT(block.underlines);
            underlineIterator.AddToEnd(new BLOBNBOX(Blob(SyntheticScenarios()[0].Rectangles)));
            Underlin.restore_underlined_blobs(block);
            lines.Add("RESTORE no_rows");
            AppendBlobList(lines, "U", SnapshotBlobs(block.underlines));
        }
        {
            TO_BLOCK block = new TO_BLOCK();
            TO_ROW row = new TO_ROW
            {
                baseline = ConstantBaseline(-5, 35, 0.0),
                xheight = 10.0f,
                ascrise = 0.0f,
                descdrop = 0.0f,
            };
            TO_ROW_IT rowIterator = new TO_ROW_IT(block.get_rows());
            rowIterator.AddToEnd(row);
            BLOBNBOX_IT underlineIterator = new BLOBNBOX_IT(block.underlines);
            underlineIterator.AddToEnd(new BLOBNBOX(Blob(SyntheticScenarios()[0].Rectangles)));
            Underlin.restore_underlined_blobs(block);
            lines.Add("RESTORE one_row");
            AppendBlobList(lines, "R", SnapshotBlobs(row.blob_list()));
            AppendBlobList(lines, "U", SnapshotBlobs(block.underlines));
        }
        return lines;
    }

    private static List<string> RunSortflts()
    {
        float negativeZero = BitConverter.UInt32BitsToSingle(0x80000000U);
        (bool Add, int Key, float Value)[] actions =
        {
            (true, 30, 3.0f), (true, 20, -2.0f), (true, 15, 1.5f),
            (true, 31, 3.0f), (true, 1, 0.0f), (true, 0, negativeZero),
            (false, 31, 0.0f), (false, 99, 0.0f), (true, 8, -1.0f),
            (false, 20, 0.0f), (true, 21, -2.0f), (false, 30, 0.0f),
        };
        SORTED_FLOATS values = new SORTED_FLOATS();
        List<int> activeKeys = new List<int>();
        List<string> lines = new List<string>();
        for (int step = 0; step < actions.Length; ++step)
        {
            var action = actions[step];
            if (action.Add)
            {
                values.add(action.Value, action.Key);
                activeKeys.Add(action.Key);
            }
            else
            {
                values.remove(action.Key);
                int keyIndex = activeKeys.IndexOf(action.Key);
                if (keyIndex >= 0)
                {
                    activeKeys.RemoveAt(keyIndex);
                }
            }

            Assert.Equal(activeKeys.Count, values.length());
            StringBuilder line = new StringBuilder();
            line.Append("SORT ").Append(N(step)).Append(' ').Append(action.Add ? "add" : "remove")
                .Append(' ').Append(N(action.Key)).Append(' ')
                .Append(action.Add ? Hex32(FBits(action.Value)) : "--------")
                .Append(' ').Append(N(activeKeys.Count));
            for (int index = 0; index < activeKeys.Count; ++index)
            {
                line.Append(' ').Append(Hex32(FBits(values[index])));
            }
            lines.Add(line.ToString());
        }
        return lines;
    }

    private sealed class ImageResults
    {
        internal readonly List<string> BlkOcc = new List<string>();
        internal readonly List<string> Underlin = new List<string>();
    }

    private static ImageResults RunImage(string key, Pix pix)
    {
        ImageResults results = new ImageResults();
        int width = pix.Width;
        int height = pix.Height;
        PDBLK block = new PDBLK(0, 0, (short)width, (short)height);
        C_OUTLINE_LIST outlines = new C_OUTLINE_LIST();
        C_OUTLINE_IT outlineIt = new C_OUTLINE_IT(outlines);
        ScanEdg.block_edges(new Image(pix), block, outlineIt);
        int outlineCount = outlines.Length();

        C_BLOB_LIST goodBlobs = new C_BLOB_LIST();
        C_BLOB_LIST badBlobs = new C_BLOB_LIST();
        C_BLOB_IT goodIt = new C_BLOB_IT(goodBlobs);
        C_BLOB_IT badIt = new C_BLOB_IT(badBlobs);
        C_BLOB.ConstructBlobsFromOutlines(true, outlines, goodIt, badIt);

        List<C_BLOB> blobs = new List<C_BLOB>();
        C_BLOB_IT blobIt = new C_BLOB_IT(goodBlobs);
        for (blobIt.MarkCyclePt(); !blobIt.CycledList(); blobIt.Forward())
        {
            blobs.Add(blobIt.Data());
        }
        blobIt.SetToList(badBlobs);
        for (blobIt.MarkCyclePt(); !blobIt.CycledList(); blobIt.Forward())
        {
            blobs.Add(blobIt.Data());
        }

        string imageHeader = "IMAGE " + key + " " + N(width) + " " + N(height) + " " +
                             N(outlineCount) + " " + N(blobs.Count);
        results.BlkOcc.Add(imageHeader);
        results.Underlin.Add(imageHeader);
        for (int i = 0; i < blobs.Count; ++i)
        {
            C_BLOB blob = blobs[i];
            TBOX box = blob.bounding_box();
            int blobHeight = Math.Max(1, (int)box.height());
            int firstBaselineDelta = blobHeight / 3;
            int firstBaseline = (int)box.bottom() + firstBaselineDelta;
            int firstXheight = Math.Max(1, blobHeight - firstBaselineDelta);
            int secondBaselineDelta = blobHeight / 2;
            int secondBaseline = (int)box.bottom() + secondBaselineDelta;
            int secondXheight = Math.Max(1, blobHeight - secondBaselineDelta);
            int[] baselines = { firstBaseline, secondBaseline };
            int[] xheights = { firstXheight, secondXheight };
            for (int variant = 0; variant < 2; ++variant)
            {
                bool result = BlkOcc.test_underline(false, blob, (short)baselines[variant],
                                                    (short)xheights[variant]);
                results.BlkOcc.Add("C " + N(i) + " " + N(variant) + " " + BoxText(box) + " " +
                                   N(baselines[variant]) + " " + N(xheights[variant]) + " " +
                                   (result ? "1" : "0"));
            }

            float xheight = firstXheight;
            float offset = xheight * 0.1f;
            QSPLINE baseline = ConstantBaseline(box.left() - 1, box.right() + 1, firstBaseline);
            BLOBNBOX blobBox = new BLOBNBOX(blob);
            List<ICOORDELT> cells = new List<ICOORDELT>();
            Underlin.find_underlined_blobs(blobBox, baseline, xheight, offset, cells);
            StringBuilder line = new StringBuilder();
            line.Append("F ").Append(N(i)).Append(' ').Append(BoxText(box)).Append(' ')
                .Append(N(firstBaseline)).Append(' ').Append(Hex32(FBits(xheight))).Append(' ')
                .Append(Hex32(FBits(offset))).Append(' ').Append(N(cells.Count));
            foreach (ICOORDELT cell in cells)
            {
                line.Append(' ').Append(N(cell.x())).Append(',').Append(N(cell.y()));
            }
            results.Underlin.Add(line.ToString());
        }
        return results;
    }

    private static void RunCorpus(List<string>? blkocc, List<string>? underlin, string binarize)
    {
        string[] names = Directory.GetFiles(binarize, "*.pnm");
        Array.Sort(names, StringComparer.Ordinal);
        int images = 0;
        foreach (string path in names)
        {
            string name = Path.GetFileName(path);
            if (name.StartsWith("rect__", StringComparison.Ordinal) || !name.EndsWith("__0.pnm", StringComparison.Ordinal))
            {
                continue;
            }
            Pix pix = Pix.Read(path);
            Assert.Equal(1, pix.Depth);
            ImageResults result = RunImage("binarize/" + name, pix);
            blkocc?.AddRange(result.BlkOcc);
            underlin?.AddRange(result.Underlin);
            ++images;
        }
        Assert.Equal(15, images);
        blkocc?.Add("END " + N(images));
        underlin?.Add("END " + N(images));
    }

    private static string? Env(string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static bool IsCi() =>
        string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);

    private static void Compare(string expectedPath, List<string> actual, string family)
    {
        Assert.True(File.Exists(expectedPath), "Missing " + family + " reference: " + expectedPath);
        string[] expected = File.ReadAllLines(expectedPath);
        Assert.Equal(expected.Length, actual.Count);
        for (int index = 0; index < expected.Length; ++index)
        {
            Assert.True(expected[index] == actual[index],
                family + " differs at line " + N(index + 1) + ".\nexpected: " + expected[index] +
                "\nactual:   " + actual[index]);
        }
    }

    [Fact]
    public void BlockOccupancyMatchesPinnedUpstream()
    {
        string? expected = Env("TESS_BLKOCC_EXPECTED");
        string? binarize = Env("TESS_BINARIZE_REFERENCE");
        if (expected == null || binarize == null)
        {
            Assert.False(IsCi(), "TESS_BLKOCC_EXPECTED and TESS_BINARIZE_REFERENCE are required in CI.");
            return;
        }
        List<string> actual = RunSyntheticBlkOcc();
        RunCorpus(actual, null, binarize);
        Compare(expected, actual, "blkocc.cpp");
    }

    [Fact]
    public void UnderlineAlgorithmsMatchPinnedUpstream()
    {
        string? expected = Env("TESS_UNDERLIN_EXPECTED");
        string? binarize = Env("TESS_BINARIZE_REFERENCE");
        if (expected == null || binarize == null)
        {
            Assert.False(IsCi(), "TESS_UNDERLIN_EXPECTED and TESS_BINARIZE_REFERENCE are required in CI.");
            return;
        }
        List<string> actual = RunSyntheticUnderlin();
        actual.AddRange(RunRowSelection());
        actual.AddRange(RunRestore());
        RunCorpus(null, actual, binarize);
        Compare(expected, actual, "underlin.cpp/fpchop.cpp");
    }

    [Fact]
    public void SortedFloatsMatchPinnedUpstream()
    {
        string? expected = Env("TESS_SORTFLTS_EXPECTED");
        if (expected == null)
        {
            Assert.False(IsCi(), "TESS_SORTFLTS_EXPECTED is required in CI.");
            return;
        }
        List<string> actual = RunSortflts();
        actual.Add("END");
        Compare(expected, actual, "sortflts.cpp");
    }
}
