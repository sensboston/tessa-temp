// Differential tests for topitch.cpp, pithsync.cpp and pitsync1.cpp against
// tests/native/topitch/harness.cpp. Native and managed scenarios use matching outline-backed blobs.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using Xunit;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using C_OUTLINE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>;
using ICOORDELT_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>.Iterator;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;
using TO_BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>.Iterator;
using TO_ROW_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>.Iterator;

namespace Tesseract.Tests.Textord;

public sealed class TopPitchDifferentialTests
{
    private sealed record Scenario(string Name, int[] Positions, int[] Widths);

    private static readonly Scenario[] Scenarios =
    {
        new("fixed_equal", new[] { 10, 22, 34, 46, 58, 70, 82, 94 }, new[] { 7, 7, 7, 7, 7, 7, 7, 7 }),
        new("mixed_spacing", new[] { 10, 20, 30, 45, 55, 65, 85, 95 }, new[] { 6, 6, 6, 6, 6, 6, 6, 6 }),
    };

    private static C_OUTLINE Rectangle(int left, int bottom, int right, int top)
    {
        List<ICOORD> steps = new List<ICOORD>();
        for (int x = left; x < right; x++)
        {
            steps.Add(new ICOORD(1, 0));
        }
        for (int y = bottom; y < top; y++)
        {
            steps.Add(new ICOORD(0, 1));
        }
        for (int x = right; x > left; x--)
        {
            steps.Add(new ICOORD(-1, 0));
        }
        for (int y = top; y > bottom; y--)
        {
            steps.Add(new ICOORD(0, -1));
        }
        return new C_OUTLINE(new ICOORD((short)left, (short)bottom), steps);
    }

    private static C_BLOB MakeBlob(int left, int bottom, int right, int top)
    {
        C_OUTLINE_LIST outlines = new C_OUTLINE_LIST();
        C_OUTLINE_IT outlineIt = new C_OUTLINE_IT(outlines);
        outlineIt.AddToEnd(Rectangle(left, bottom, right, top));
        return new C_BLOB(outlines);
    }

    private static string Hex32(float value) =>
        BitConverter.SingleToUInt32Bits(value).ToString("x8", CultureInfo.InvariantCulture);

    private static string Hex64(double value) =>
        BitConverter.DoubleToUInt64Bits(value).ToString("x", CultureInfo.InvariantCulture);

    private static List<string> BuildManagedOutput()
    {
        LstmParams parameters = new LstmParams();
        TopPitch pitch = new TopPitch(parameters.GlobalParams);
        List<string> lines = new List<string> { "TESS_TOPITCH_REFERENCE 1" };
        foreach (Scenario scenario in Scenarios)
        {
            BLOCK block = new BLOCK("", true, 0, 0, 0, 0, 600, 100);
            block.pdblk.set_poly_block(new POLY_BLOCK(new TBOX(0, 0, 600, 100), PolyBlockType.PT_FLOWING_TEXT));
            TO_BLOCK toBlock = new TO_BLOCK(block);
            toBlock.xheight = 10.0f;
            TO_ROW row = new TO_ROW
            {
                xheight = 10.0f,
                ascrise = 2.0f,
                descdrop = 2.0f,
            };
            row.set_limits(0.0f, 12.0f);
            BLOBNBOX_IT blobIt = new BLOBNBOX_IT(row.blob_list());
            List<BLOBNBOX> blobs = new List<BLOBNBOX>();
            for (int i = 0; i < scenario.Positions.Length; i++)
            {
                BLOBNBOX blob = new BLOBNBOX(MakeBlob(scenario.Positions[i], 0,
                    scenario.Positions[i] + scenario.Widths[i], 10));
                blobIt.AddToEnd(blob);
                blobs.Add(blob);
            }
            TO_ROW_IT rowIt = new TO_ROW_IT(toBlock.get_rows());
            rowIt.AddToEnd(row);
            TO_BLOCK_LIST blocks = new TO_BLOCK_LIST();
            TO_BLOCK_IT blockIt = new TO_BLOCK_IT(blocks);
            blockIt.AddToEnd(toBlock);
            row.compute_vertical_projection();

            // This direct assertion is intentional: upstream try_doc_fixed returns false, and
            // changing that decision must be caught even on the synthetic data that does not
            // otherwise produce a page-wide fixed-pitch solution.
            Assert.False(pitch.try_doc_fixed(blocks, 0.0f));
            pitch.compute_fixed_pitch(new ICOORD(600, 100), blocks, 0.0f, false);
            lines.Add("CASE\t" + scenario.Name);
            lines.Add("BLOCK\t" + (int)toBlock.pitch_decision + "\t" + Hex32(toBlock.fixed_pitch) +
                "\t" + Hex32(toBlock.kern_size) + "\t" + Hex32(toBlock.space_size));
            lines.Add("ROW\t" + (int)row.pitch_decision + "\t" + Hex32(row.fixed_pitch) + "\t" +
                Hex32(row.kern_size) + "\t" + Hex32(row.space_size) + "\t" + Hex32(row.pr_nonsp) + "\t" +
                Hex32(row.pr_space) + "\t" + row.projection_left.ToString(CultureInfo.InvariantCulture) +
                "\t" + row.projection_right.ToString(CultureInfo.InvariantCulture) + "\t" +
                row.projection.get_total().ToString(CultureInfo.InvariantCulture));
            ICOORDELT_IT cellIt = new ICOORDELT_IT(row.char_cells);
            for (cellIt.MarkCyclePt(); !cellIt.CycledList(); cellIt.Forward())
            {
                lines.Add("CELL\t" + cellIt.Data().x().ToString(CultureInfo.InvariantCulture) +
                    "\t" + cellIt.Data().y().ToString(CultureInfo.InvariantCulture));
            }

            double projectionScale = row.xheight * ParamsLookup.FindDouble(parameters.GlobalParams,
                "textord_projection_scale").Value;
            double balanceFactor = ParamsLookup.FindDouble(parameters.GlobalParams,
                "textord_balance_factor").Value;
            bool fastPitchTest = ParamsLookup.FindBool(parameters.GlobalParams,
                "textord_fast_pitch_test").Value;
            List<FPSEGPT> sync1 = new List<FPSEGPT>();
            double score1 = PitSync1.check_pitch_sync(blobs, 12, 2, row.projection,
                ParamsLookup.FindDouble(parameters.GlobalParams, "pitsync_joined_edge").Value,
                out _, sync1);
            AppendSync(lines, "SYNC1", score1, 0, sync1);
            List<FPSEGPT> sync2 = new List<FPSEGPT>();
            double score2 = PithSync.check_pitch_sync2(blobs, (short)blobs.Count, 12, 2,
                row.projection, row.projection_left, row.projection_right, (float)projectionScale,
                balanceFactor, fastPitchTest,
                ParamsLookup.FindDouble(parameters.GlobalParams, "pitsync_joined_edge").Value,
                ParamsLookup.FindInt(parameters.GlobalParams, "pitsync_linear_version").Value,
                0, 0, out short occupation2, sync2);
            AppendSync(lines, "SYNC2", score2, occupation2, sync2);
            List<FPSEGPT> sync3 = new List<FPSEGPT>();
            double score3 = PithSync.check_pitch_sync3(row.projection_left, row.projection_right,
                0, 12, 2, row.projection, (float)projectionScale, balanceFactor, fastPitchTest,
                ParamsLookup.FindDouble(parameters.GlobalParams, "pitsync_joined_edge").Value,
                0, 0, out short occupation3, sync3);
            AppendSync(lines, "SYNC3", score3, occupation3, sync3);
            lines.Add("ENDCASE");
        }
        lines.Add("END");
        return lines;
    }

    private static void AppendSync(List<string> output, string tag, double rating, short occupation,
                                   List<FPSEGPT> points)
    {
        string line = tag + "\t" + Hex64(rating) + "\t" + occupation.ToString(CultureInfo.InvariantCulture);
        foreach (FPSEGPT point in points)
        {
            line += "\t" + point.position().ToString(CultureInfo.InvariantCulture) + "," +
                (point.faked ? "1" : "0") + "," + point.fake_count.ToString(CultureInfo.InvariantCulture) + "," +
                point.cheap_cuts().ToString(CultureInfo.InvariantCulture) + "," + Hex64(point.cost_function()) + "," +
                Hex64(point.sum()) + "," + Hex64(point.squares());
        }
        output.Add(line);
    }

    [Fact]
    public void FixedPitchMatchesNativeReference()
    {
        string? expectedFile = Environment.GetEnvironmentVariable("TESS_TOPITCH_EXPECTED");
        if (string.IsNullOrEmpty(expectedFile) || !File.Exists(expectedFile))
        {
            if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Fail("TESS_TOPITCH_EXPECTED is required in CI.");
            }
            return;
        }
        string[] expected = File.ReadAllLines(expectedFile);
        string[] actual = BuildManagedOutput().ToArray();
        Assert.Equal(expected, actual);
    }
}
