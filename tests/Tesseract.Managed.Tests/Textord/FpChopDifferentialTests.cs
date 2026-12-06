// Direct differential coverage for the fixed-pitch chopping core in fpchop.cpp. The native
// harness calls the file-local upstream helpers directly and serializes fragments and outlines;
// the managed replay uses the same hand-built orthogonal shapes and chop boundaries.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_OUTLINE_FRAG_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.Textord.C_OUTLINE_FRAG>.Iterator;
using C_OUTLINE_FRAG_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.Textord.C_OUTLINE_FRAG>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using C_OUTLINE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>;
using ICOORDELT_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>.Iterator;
using WERD_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.WERD>.Iterator;

namespace Tesseract.Tests.Textord;

public sealed class FpChopDifferentialTests
{
    private sealed class ChopShape
    {
        internal string Name { get; }
        internal (int X, int Y)[][] Paths { get; }

        internal ChopShape(string name, (int X, int Y)[][] paths)
        {
            Name = name;
            Paths = paths;
        }
    }

    private readonly struct ChopBoundary
    {
        internal string Name { get; }
        internal int Offset { get; }
        internal float PitchError { get; }

        internal ChopBoundary(string name, int offset, float pitchError)
        {
            Name = name;
            Offset = offset;
            PitchError = pitchError;
        }
    }

    private static readonly ChopShape[] choppingShapes =
    {
        new ChopShape("rectangle", new[] { new[] { (2, 0), (10, 0), (10, 8), (2, 8) } }),
        new ChopShape("l_shape", new[] { new[] { (2, 0), (10, 0), (10, 3), (6, 3), (6, 8), (2, 8) } }),
        new ChopShape("multi_runs", new[]
        {
            new[] { (2, 0), (10, 0), (10, 2), (4, 2), (4, 4), (10, 4), (10, 6), (2, 6) },
        }),
        // Right-starting contour with two separated leftmost runs, probing scan-start ties.
        new ChopShape("notch_min_runs", new[]
        {
            new[] { (10, 0), (10, 8), (2, 8), (2, 6), (8, 6), (8, 2), (2, 2), (2, 0) },
        }),
        new ChopShape("hole", new[]
        {
            new[] { (2, 0), (10, 0), (10, 8), (2, 8) },
            new[] { (4, 2), (4, 6), (8, 6), (8, 2) },
        }),
    };

    // Every chop coordinate is left_edge (2) + offset. left_plus_pitch_error2 hits equality in the
    // error guard; repeated leftmost x values exercise the scan's cyclic start-point handling.
    private static readonly ChopBoundary[] choppingBoundaries =
    {
        new ChopBoundary("one_pixel_outside", -1, 0.0f),
        new ChopBoundary("left_edge", 0, 0.0f),
        new ChopBoundary("one_pixel_inside", 1, 0.0f),
        new ChopBoundary("one_pixel_inside_error2", 1, 2.0f),
        new ChopBoundary("left_plus_pitch_error1", 1, 1.0f),
        new ChopBoundary("left_plus_pitch_error2", 2, 2.0f),
        new ChopBoundary("left_plus_pitch_error5", 5, 5.0f),
        new ChopBoundary("middle_error0", 4, 0.0f),
        new ChopBoundary("middle_error_half", 4, 0.5f),
        new ChopBoundary("right_edge", 8, 1.0f),
        new ChopBoundary("outside_right", 9, 0.0f),
    };

    private static string N(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static uint FBits(float value) => BitConverter.SingleToUInt32Bits(value);

    private static string Hex32(uint value) => value.ToString("x8", CultureInfo.InvariantCulture);

    private static string Hex64(ulong value) => value.ToString("x16", CultureInfo.InvariantCulture);

    private static string BoxText(TBOX box) =>
        N(box.left()) + "," + N(box.bottom()) + "," + N(box.right()) + "," + N(box.top());

    private static C_OUTLINE Polygon((int X, int Y)[] vertices)
    {
        List<ICOORD> steps = new List<ICOORD>();
        for (int index = 0; index < vertices.Length; ++index)
        {
            (int X, int Y) from = vertices[index];
            (int X, int Y) to = vertices[(index + 1) % vertices.Length];
            int dx = to.X - from.X;
            int dy = to.Y - from.Y;
            if ((dx == 0) == (dy == 0))
            {
                throw new InvalidOperationException("fixed-chop polygon edges must be nonzero and axis-aligned");
            }
            if (dx != 0)
            {
                short step = (short)Math.Sign(dx);
                for (int count = 0; count < Math.Abs(dx); ++count)
                {
                    steps.Add(new ICOORD(step, 0));
                }
            }
            else
            {
                short step = (short)Math.Sign(dy);
                for (int count = 0; count < Math.Abs(dy); ++count)
                {
                    steps.Add(new ICOORD(0, step));
                }
            }
        }
        return new C_OUTLINE(new ICOORD((short)vertices[0].X, (short)vertices[0].Y), steps);
    }

    private static C_BLOB ChopBlob(ChopShape shape)
    {
        List<C_OUTLINE> outlines = new List<C_OUTLINE>();
        foreach ((int X, int Y)[] path in shape.Paths)
        {
            outlines.Add(Polygon(path));
        }
        return new C_BLOB(outlines);
    }

    private static C_OUTLINE RootOutline(C_BLOB blob)
    {
        C_OUTLINE_IT it = new C_OUTLINE_IT(blob.out_list());
        Assert.False(it.Empty());
        return it.Data();
    }

    private static C_OUTLINE ExtractRootOutline(C_BLOB blob)
    {
        C_OUTLINE_IT it = new C_OUTLINE_IT(blob.out_list());
        Assert.False(it.Empty());
        C_OUTLINE outline = it.Extract()!;
        it.Forward();
        return outline;
    }

    private static ulong OutlineStepHash(C_OUTLINE outline)
    {
        ulong hash = 14695981039346656037UL;
        unchecked
        {
            for (int step = 0; step < outline.pathlength(); ++step)
            {
                hash ^= (byte)outline.chain_code(step);
                hash *= 1099511628211UL;
            }
        }
        return hash;
    }

    private static List<C_OUTLINE> Children(C_OUTLINE outline)
    {
        List<C_OUTLINE> children = new List<C_OUTLINE>();
        C_OUTLINE_IT it = new C_OUTLINE_IT(outline.child());
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            children.Add(it.Data());
        }
        return children;
    }

    private static void AppendOutlineSummary(List<string> lines, string path, int depth,
                                             C_OUTLINE outline)
    {
        TBOX box = outline.bounding_box();
        List<C_OUTLINE> children = Children(outline);
        lines.Add("O " + path + " " + N(depth) + " " + N(outline.start_pos().x()) + "," +
                  N(outline.start_pos().y()) + " " + N(outline.pathlength()) + " " +
                  Hex64(OutlineStepHash(outline)) + " " + BoxText(box) + " " +
                  (outline.flag(C_OUTLINE_FLAGS.COUT_INVERSE) ? "1" : "0") + " " + N(children.Count));
        for (int index = 0; index < children.Count; ++index)
        {
            AppendOutlineSummary(lines, path + "." + N(index), depth + 1, children[index]);
        }
    }

    private static void DumpOutlineList(List<string> lines, string label, C_OUTLINE_LIST list)
    {
        lines.Add("OUTS " + label + " " + N(list.Length()));
        C_OUTLINE_IT it = new C_OUTLINE_IT(list);
        int index = 0;
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            AppendOutlineSummary(lines, label + "/" + N(index++), 0, it.Data());
        }
    }

    private static List<(char Side, C_OUTLINE_FRAG Frag)> CollectFragments(C_OUTLINE_FRAG_LIST list,
                                                                            char side)
    {
        List<(char Side, C_OUTLINE_FRAG Frag)> result = new List<(char, C_OUTLINE_FRAG)>();
        C_OUTLINE_FRAG_IT it = new C_OUTLINE_FRAG_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            result.Add((side, it.Data()));
        }
        return result;
    }

    private static void AppendFragmentList(List<string> lines, C_OUTLINE_FRAG_LIST list, char side,
                                           Dictionary<C_OUTLINE_FRAG, int> ids)
    {
        lines.Add("FRAGS " + side + " " + N(list.Length()));
        C_OUTLINE_FRAG_IT it = new C_OUTLINE_FRAG_IT(list);
        int index = 0;
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            C_OUTLINE_FRAG frag = it.Data();
            C_OUTLINE_FRAG? otherEnd = frag.other_end;
            int other = otherEnd != null && ids.TryGetValue(otherEnd, out int id) ? id : -1;
            int fragIndex = index++;
            StringBuilder stepBits = new StringBuilder();
            if (frag.steps != null)
            {
                for (int step = 0; step < frag.stepcount; ++step)
                {
                    stepBits.Append(unchecked((byte)frag.steps[step].get_dir()).ToString("x2",
                        CultureInfo.InvariantCulture));
                }
            }
            lines.Add("F " + side + " " + N(fragIndex) + " " + N(other) + " " + N(frag.ycoord) + " " +
                      N(frag.start.x()) + "," + N(frag.start.y()) + " " + N(frag.end.x()) + "," +
                      N(frag.end.y()) + " " + (frag.steps != null ? "1" : "0") + " " +
                      N(frag.stepcount) + " " + stepBits);
            if (frag.steps != null)
            {
                C_OUTLINE? closed = frag.close();
                if (closed != null)
                {
                    AppendOutlineSummary(lines, "FC" + side + "/" + N(fragIndex), 0, closed);
                }
            }
        }
    }

    private static void DumpFragmentPair(List<string> lines, C_OUTLINE_FRAG_LIST left,
                                         C_OUTLINE_FRAG_LIST right)
    {
        List<(char Side, C_OUTLINE_FRAG Frag)> all = CollectFragments(left, 'L');
        all.AddRange(CollectFragments(right, 'R'));
        Dictionary<C_OUTLINE_FRAG, int> ids = new Dictionary<C_OUTLINE_FRAG, int>();
        for (int index = 0; index < all.Count; ++index)
        {
            ids.Add(all[index].Frag, index);
        }
        AppendFragmentList(lines, left, 'L', ids);
        AppendFragmentList(lines, right, 'R', ids);
    }

    private static string CaseName(ChopShape shape, ChopBoundary boundary) =>
        shape.Name + "." + boundary.Name;

    private static short ChopCoordinate(ChopBoundary boundary) => (short)(2 + boundary.Offset);

    private static void RunFixedChopCoutline(List<string> lines, ChopShape shape,
                                              ChopBoundary boundary)
    {
        C_BLOB blob = ChopBlob(shape);
        C_OUTLINE source = RootOutline(blob);
        C_OUTLINE_FRAG_LIST left = new C_OUTLINE_FRAG_LIST();
        C_OUTLINE_FRAG_LIST right = new C_OUTLINE_FRAG_LIST();
        bool chopped = FpChop.fixed_chop_coutline(source, ChopCoordinate(boundary),
                                                  boundary.PitchError, left, right);
        if (boundary.Name == "left_plus_pitch_error2")
        {
            Assert.False(chopped, "A cut exactly one pitch error from the left edge must be rejected.");
        }
        lines.Add("CHOP " + CaseName(shape, boundary) + " " + N(ChopCoordinate(boundary)) + " " +
                  Hex32(FBits(boundary.PitchError)) + " " + (chopped ? "1" : "0"));
        DumpFragmentPair(lines, left, right);
    }

    private static void RunFixedSplitCoutline(List<string> lines, ChopShape shape,
                                               ChopBoundary boundary)
    {
        C_BLOB blob = ChopBlob(shape);
        C_OUTLINE source = ExtractRootOutline(blob);
        C_OUTLINE_LIST left = new C_OUTLINE_LIST();
        C_OUTLINE_LIST right = new C_OUTLINE_LIST();
        FpChop.fixed_split_coutline(source, ChopCoordinate(boundary), boundary.PitchError,
                                    new C_OUTLINE_IT(left), new C_OUTLINE_IT(right));
        lines.Add("SPLIT " + CaseName(shape, boundary) + " " + N(ChopCoordinate(boundary)) + " " +
                  Hex32(FBits(boundary.PitchError)));
        DumpOutlineList(lines, "L", left);
        DumpOutlineList(lines, "R", right);
    }

    private static void RunFixedChopCblob(List<string> lines, ChopShape shape,
                                          ChopBoundary boundary)
    {
        C_BLOB blob = ChopBlob(shape);
        C_OUTLINE_LIST left = new C_OUTLINE_LIST();
        C_OUTLINE_LIST right = new C_OUTLINE_LIST();
        FpChop.fixed_chop_cblob(blob, ChopCoordinate(boundary), boundary.PitchError, left, right);
        lines.Add("CBLOB " + CaseName(shape, boundary) + " " + N(ChopCoordinate(boundary)) + " " +
                  Hex32(FBits(boundary.PitchError)));
        DumpOutlineList(lines, "L", left);
        DumpOutlineList(lines, "R", right);
    }

    private static void RunSplitToBlob(List<string> lines, ChopShape shape, ChopBoundary boundary)
    {
        C_OUTLINE_LIST left = new C_OUTLINE_LIST();
        C_OUTLINE_LIST right = new C_OUTLINE_LIST();
        FpChop.split_to_blob(new BLOBNBOX(ChopBlob(shape)), ChopCoordinate(boundary),
                             boundary.PitchError, left, right);
        lines.Add("SPLIT_TO_BLOB " + CaseName(shape, boundary) + " " + N(ChopCoordinate(boundary)) + " " +
                  Hex32(FBits(boundary.PitchError)));
        DumpOutlineList(lines, "L", left);
        DumpOutlineList(lines, "R", right);
    }

    private static void RunCarryoverCases(List<string> lines)
    {
        foreach (ChopShape shape in choppingShapes)
        {
            foreach (ChopBoundary boundary in choppingBoundaries)
            {
                if (boundary.Name != "left_plus_pitch_error2" && boundary.Name != "middle_error0")
                {
                    continue;
                }
                {
                    C_OUTLINE_LIST left = new C_OUTLINE_LIST();
                    C_OUTLINE_LIST right = new C_OUTLINE_LIST();
                    new C_OUTLINE_IT(right).AddToEnd(ExtractRootOutline(ChopBlob(shape)));
                    FpChop.fixed_chop_cblob(null, ChopCoordinate(boundary), boundary.PitchError,
                                             left, right);
                    lines.Add("CBLOB_CARRY " + CaseName(shape, boundary) + " " +
                              N(ChopCoordinate(boundary)) + " " + Hex32(FBits(boundary.PitchError)));
                    DumpOutlineList(lines, "L", left);
                    DumpOutlineList(lines, "R", right);
                }
                {
                    C_OUTLINE_LIST left = new C_OUTLINE_LIST();
                    C_OUTLINE_LIST right = new C_OUTLINE_LIST();
                    new C_OUTLINE_IT(right).AddToEnd(ExtractRootOutline(ChopBlob(shape)));
                    FpChop.split_to_blob(null, ChopCoordinate(boundary), boundary.PitchError,
                                         left, right);
                    lines.Add("SPLIT_TO_BLOB_CARRY " + CaseName(shape, boundary) + " " +
                              N(ChopCoordinate(boundary)) + " " + Hex32(FBits(boundary.PitchError)));
                    DumpOutlineList(lines, "L", left);
                    DumpOutlineList(lines, "R", right);
                }
            }
        }
    }

    private static List<ChopShape> TouchingRowShapes() => new List<ChopShape>
    {
        new ChopShape("touching_rect", new[] { new[] { (2, 0), (14, 0), (14, 8), (2, 8) } }),
        new ChopShape("touching_runs", new[]
        {
            new[] { (2, 0), (14, 0), (14, 2), (8, 2), (8, 4), (14, 4), (14, 6), (2, 6) },
        }),
    };

    private static string WordFlags(WERD word)
    {
        StringBuilder flags = new StringBuilder();
        for (int flag = 0; flag <= (int)WERD_FLAGS.W_INVERSE; ++flag)
        {
            flags.Append(word.flag((WERD_FLAGS)flag) ? '1' : '0');
        }
        return flags.ToString();
    }

    private static int DumpTouchingRow(List<string> lines, ChopShape shape, TO_ROW toRow, ROW row)
    {
        List<WERD> words = new List<WERD>();
        WERD_IT wordIt = new WERD_IT(row.word_list());
        for (wordIt.MarkCyclePt(); !wordIt.CycledList(); wordIt.Forward())
        {
            words.Add(wordIt.Data());
        }
        lines.Add("MONO " + shape.Name + " " + Hex32(FBits(toRow.fixed_pitch)) +
                  " cells=2,6,10,14 words=" + N(words.Count));
        int totalBlobs = 0;
        int totalOutlines = 0;
        for (int wordIndex = 0; wordIndex < words.Count; ++wordIndex)
        {
            WERD word = words[wordIndex];
            C_BLOB_IT blobIt = new C_BLOB_IT(word.cblob_list());
            lines.Add("WORD " + shape.Name + " " + N(wordIndex) + " " + N(word.space()) + " " +
                      WordFlags(word) + " " + BoxText(word.bounding_box()) + " " +
                      N(word.cblob_list().Length()) + " " + N(word.rej_cblob_list().Length()));
            int blobIndex = 0;
            for (blobIt.MarkCyclePt(); !blobIt.CycledList(); blobIt.Forward())
            {
                C_BLOB blob = blobIt.Data();
                lines.Add("MBLOB " + shape.Name + " " + N(wordIndex) + " " + N(blobIndex) + " " +
                          BoxText(blob.bounding_box()));
                DumpOutlineList(lines, "M" + shape.Name + "/" + N(wordIndex) + "/" + N(blobIndex),
                                blob.out_list());
                totalOutlines += blob.out_list().Length();
                ++blobIndex;
                ++totalBlobs;
            }
        }
        lines.Add("MONO_END " + shape.Name + " " + N(totalBlobs) + " " + N(totalOutlines));
        return totalBlobs;
    }

    private static void RunTouchingRows(List<string> lines)
    {
        LstmParams parameters = new LstmParams();
        Wordseg wordseg = new Wordseg(parameters.GlobalParams);
        foreach (ChopShape shape in TouchingRowShapes())
        {
            TO_ROW toRow = new TO_ROW
            {
                fixed_pitch = 4.0f,
                xheight = 8.0f,
                baseline = new QSPLINE(1, new[] { 0, 16 }, new[] { 0.0, 0.0, 0.0 }),
            };
            BLOBNBOX_IT blobIt = new BLOBNBOX_IT(toRow.blob_list());
            blobIt.AddToEnd(new BLOBNBOX(ChopBlob(shape)));
            ICOORDELT_IT cellIt = new ICOORDELT_IT(toRow.char_cells);
            foreach (int x in new[] { 2, 6, 10, 14 })
            {
                cellIt.AddToEnd(new ICOORDELT((short)x, 0));
            }
            ROW row = FpChop.fixed_pitch_words(toRow, wordseg.textord_fp_chop_error) ??
                      throw new InvalidOperationException("fixed_pitch_words returned no row for " + shape.Name);
            Assert.True(DumpTouchingRow(lines, shape, toRow, row) > 1,
                "fixed_pitch_words did not split the touching monospaced input " + shape.Name);
        }
    }

    private static List<string> RunActual()
    {
        List<string> lines = new List<string> { "DIRECT 1" };
        foreach (ChopShape shape in choppingShapes)
        {
            foreach (ChopBoundary boundary in choppingBoundaries)
            {
                RunFixedChopCoutline(lines, shape, boundary);
                RunFixedSplitCoutline(lines, shape, boundary);
                RunFixedChopCblob(lines, shape, boundary);
                RunSplitToBlob(lines, shape, boundary);
            }
        }
        RunCarryoverCases(lines);
        RunTouchingRows(lines);
        lines.Add("END");
        return lines;
    }

    private static string? Env(string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static bool IsCi() =>
        string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);

    private static void Compare(string expectedPath, List<string> actual)
    {
        Assert.True(File.Exists(expectedPath), "Missing fpchop reference: " + expectedPath);
        string[] expected = File.ReadAllLines(expectedPath);
        Assert.Equal(expected.Length, actual.Count);
        for (int index = 0; index < expected.Length; ++index)
        {
            Assert.True(expected[index] == actual[index],
                "fpchop.cpp differs at line " + N(index + 1) + ".\nexpected: " + expected[index] +
                "\nactual:   " + actual[index]);
        }
    }

    [Fact]
    public void DirectChopCasesMatchPinnedUpstream()
    {
        string? expected = Env("TESS_FPCHOP_EXPECTED");
        if (expected == null)
        {
            Assert.False(IsCi(), "TESS_FPCHOP_EXPECTED is required in CI.");
            return;
        }
        Compare(expected, RunActual());
    }
}
