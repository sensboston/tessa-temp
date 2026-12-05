// Differential test for textord/devanagari_processing (ShiroRekhaSplitter, PixelHistogram) and textord/cjkpitch
// (compute_fixed_pitch_cjk) against the real upstream code (tests/native/m314/harness.cpp).
//
// The expected file has the inputs and the results of every case, in the order of the harness:
//  - "DEV name xheight" starts a Devanagari case. Its input image is cases/name.pbm (binary PBM, P4). The test
//    repeats the histograms, the mode height, Split for every strategy (with and without the close operation, for
//    the page segmentation and the OCR paths), and for every connected component GetXheightForCC,
//    GetShiroRekhaYExtents and SplitWordShiroRekha. The lines must be identical.
//  - "CJK name space-size-is-variable blocks" starts a CJK case. The following CJKBLOCK, CJKROW and CJKBLOB lines
//    are the input (the blobs of every row), the CJKOUT lines are the results of compute_fixed_pitch_cjk for every
//    row. The test rebuilds the TO_BLOCK_LIST from the input and writes the same CJKOUT lines.
// Floats are compared by their bits (8 hex digits), hashes of images and histograms by FNV-1a (16 hex digits).
//
// TESS_M314_REFERENCE names the directory of the reference (m314-expected.txt and cases/) and TESS_M314_EXPECTED
// the expected file (default: m314-expected.txt in that directory). In CI a missing reference is a failure;
// locally the test is skipped.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using Xunit.Abstractions;
using Image = Tesseract.CCStruct.Image;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using ICOORDELT_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>.Iterator;
using TO_BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>.Iterator;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;
using TO_ROW_IT = Tesseract.CCUtil.IntrusiveList<Tesseract.CCStruct.TO_ROW>.Iterator;

namespace Tesseract.Tests.Textord;

public sealed class M314ReferenceTests
{
    // leptonica: L_CLONE (allocflags.h).
    private const int L_CLONE = 2;

    private const ulong kBasis = 14695981039346656037UL;
    private const ulong kPrime = 1099511628211UL;

    private readonly ITestOutputHelper output;

    public M314ReferenceTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    // One CJK row of the input: the xheight of the row and its blobs (x0, y0, x1, y1, leader).
    private sealed class CjkInputRow
    {
        internal int XHeight;
        internal readonly List<int[]> Blobs = new List<int[]>();
    }

    // One CJK block of the input.
    private sealed class CjkInputBlock
    {
        internal int XHeight;
        internal readonly List<CjkInputRow> Rows = new List<CjkInputRow>();
    }

    [Fact]
    public void MatchesNativeReference()
    {
        if (!TryGetEnvironment(out string reference, out string expectedPath))
        {
            return;
        }
        string[] expected = File.ReadAllLines(expectedPath);
        Assert.True(expected.Length > 2, "The expected file is empty: " + expectedPath);
        Assert.Equal("M314 1", expected[0]);
        Assert.Equal("END", expected[expected.Length - 1]);

        int devanagariCases = 0;
        int cjkCases = 0;
        int i = 1;
        while (i < expected.Length - 1)
        {
            string line = expected[i];
            if (line.StartsWith("DEV ", StringComparison.Ordinal))
            {
                int start = i;
                i++;
                while (i < expected.Length - 1 && !IsCaseStart(expected[i]))
                {
                    i++;
                }
                string[] parts = line.Split(' ');
                string name = parts[1];
                int xheight = int.Parse(parts[2], CultureInfo.InvariantCulture);
                Pix pix = LoadPbm(Path.Combine(reference, "cases", name + ".pbm"));
                List<string> actual = DevanagariLines(name, pix, xheight);
                CompareBlock("DEV " + name, expected, start, i, actual);
                devanagariCases++;
            }
            else if (line.StartsWith("CJK ", StringComparison.Ordinal))
            {
                int start = i;
                string[] header = line.Split(' ');
                string name = header[1];
                int spaceVariable = int.Parse(header[2], CultureInfo.InvariantCulture);
                int blockCount = int.Parse(header[3], CultureInfo.InvariantCulture);
                i++;
                List<CjkInputBlock> input = new List<CjkInputBlock>();
                List<string> actual = new List<string> { line };
                while (i < expected.Length - 1 && (expected[i].StartsWith("CJKBLOCK ", StringComparison.Ordinal)
                       || expected[i].StartsWith("CJKROW ", StringComparison.Ordinal)
                       || expected[i].StartsWith("CJKBLOB ", StringComparison.Ordinal)))
                {
                    ReadCjkInput(expected[i], input);
                    actual.Add(expected[i]);
                    i++;
                }
                Assert.Equal(blockCount, input.Count);
                List<string> results = ComputeCjk(name, input, spaceVariable != 0);
                actual.AddRange(results);
                while (i < expected.Length - 1 && expected[i].StartsWith("CJKOUT ", StringComparison.Ordinal))
                {
                    i++;
                }
                CompareBlock("CJK " + name, expected, start, i, actual);
                cjkCases++;
            }
            else
            {
                Assert.Fail("Unexpected line " + (i + 1) + " of the reference: " + line);
            }
        }
        output.WriteLine("Devanagari cases: " + devanagariCases + ", CJK cases: " + cjkCases);
        Assert.True(devanagariCases > 0 && cjkCases > 0, "The reference has no cases.");
    }

    private static bool IsCaseStart(string line)
    {
        return line.StartsWith("DEV ", StringComparison.Ordinal) || line.StartsWith("CJK ", StringComparison.Ordinal)
            || line == "END";
    }

    private bool TryGetEnvironment(out string reference, out string expectedPath)
    {
        reference = Environment.GetEnvironmentVariable("TESS_M314_REFERENCE") ?? string.Empty;
        string? expectedFile = Environment.GetEnvironmentVariable("TESS_M314_EXPECTED");
        expectedPath = string.IsNullOrWhiteSpace(expectedFile) ? Path.Combine(reference, "m314-expected.txt") : expectedFile;
        if (string.IsNullOrWhiteSpace(reference))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_M314_REFERENCE is required in CI.");
            output.WriteLine("The m314 reference is not available; the check is skipped locally.");
            return false;
        }
        Assert.True(File.Exists(expectedPath), "Missing " + expectedPath);
        return true;
    }

    // Compares the lines of one case of the expected file (from start, up to end) with the port's lines.
    private static void CompareBlock(string what, string[] expected, int start, int end, List<string> actual)
    {
        int count = end - start;
        int n = Math.Min(count, actual.Count);
        for (int k = 0; k < n; k++)
        {
            if (expected[start + k] != actual[k])
            {
                Assert.Fail($"{what}: line {k + 1} of the case differs.\nexpected: {expected[start + k]}\nactual:   {actual[k]}");
            }
        }
        Assert.Equal(count, actual.Count);
    }

    private static void ReadCjkInput(string line, List<CjkInputBlock> input)
    {
        string[] t = line.Split(' ');
        switch (t[0])
        {
            case "CJKBLOCK":
                // CJKBLOCK name block xheight rows
                input.Add(new CjkInputBlock { XHeight = int.Parse(t[3], CultureInfo.InvariantCulture) });
                break;
            case "CJKROW":
                // CJKROW name block row xheight blobs
                input[input.Count - 1].Rows.Add(new CjkInputRow { XHeight = int.Parse(t[4], CultureInfo.InvariantCulture) });
                break;
            default:
                // CJKBLOB name block row index x0 y0 x1 y1 leader
                CjkInputRow row = input[input.Count - 1].Rows[input[input.Count - 1].Rows.Count - 1];
                row.Blobs.Add(new[]
                {
                    int.Parse(t[5], CultureInfo.InvariantCulture), int.Parse(t[6], CultureInfo.InvariantCulture),
                    int.Parse(t[7], CultureInfo.InvariantCulture), int.Parse(t[8], CultureInfo.InvariantCulture),
                    int.Parse(t[9], CultureInfo.InvariantCulture),
                });
                break;
        }
    }

    // Builds the TO_BLOCK_LIST of the input (the same blobs and rows as the harness), runs compute_fixed_pitch_cjk
    // and writes the attributes of every row.
    private static List<string> ComputeCjk(string name, List<CjkInputBlock> input, bool spaceVariable)
    {
        int pageWidth = 0;
        int pageHeight = 0;
        TO_BLOCK_LIST blocks = new TO_BLOCK_LIST();
        TO_BLOCK_IT block_it = new TO_BLOCK_IT(blocks);
        foreach (CjkInputBlock cb in input)
        {
            foreach (CjkInputRow cr in cb.Rows)
            {
                foreach (int[] blob in cr.Blobs)
                {
                    pageWidth = Math.Max(pageWidth, blob[2] + 1);
                    pageHeight = Math.Max(pageHeight, blob[3] + 1);
                }
            }
        }
        foreach (CjkInputBlock cb in input)
        {
            // The extents of the block are not read by compute_fixed_pitch_cjk; the page size is its page_tr.
            BLOCK block = new BLOCK("", true, 0, 0, 0, 0, (short)pageWidth, (short)pageHeight);
            TO_BLOCK to_block = new TO_BLOCK(block);
            to_block.xheight = cb.XHeight;
            TO_ROW_IT row_it = new TO_ROW_IT(to_block.get_rows());
            foreach (CjkInputRow cr in cb.Rows)
            {
                TO_ROW row = new TO_ROW();
                row.xheight = cr.XHeight;
                BLOBNBOX_IT blob_it = new BLOBNBOX_IT(row.blob_list());
                foreach (int[] blob in cr.Blobs)
                {
                    BLOBNBOX bb = new BLOBNBOX();
                    bb.set_bounding_box(new TBOX(new ICOORD((short)blob[0], (short)blob[1]),
                                                 new ICOORD((short)blob[2], (short)blob[3])));
                    if (blob[4] != 0)
                    {
                        bb.set_flow(BlobTextFlowType.BTFT_LEADER);
                    }
                    blob_it.AddToEnd(bb);
                }
                row_it.AddToEnd(row);
            }
            block_it.AddToEnd(to_block);
        }

        CjkPitch.compute_fixed_pitch_cjk(new ICOORD((short)pageWidth, (short)pageHeight), blocks, spaceVariable);

        List<string> lines = new List<string>();
        int b = 0;
        TO_BLOCK_IT out_block_it = new TO_BLOCK_IT(blocks);
        for (out_block_it.MarkCyclePt(); !out_block_it.CycledList(); out_block_it.Forward())
        {
            TO_BLOCK to_block = out_block_it.Data();
            TO_ROW_IT row_it = new TO_ROW_IT(to_block.get_rows());
            int r = 0;
            for (row_it.MarkCyclePt(); !row_it.CycledList(); row_it.Forward())
            {
                TO_ROW row = row_it.Data();
                StringBuilder cells = new StringBuilder();
                int count = 0;
                ICOORDELT_IT cell_it = new ICOORDELT_IT(row.char_cells);
                for (cell_it.MarkCyclePt(); !cell_it.CycledList(); cell_it.Forward())
                {
                    if (count > 0)
                    {
                        cells.Append(',');
                    }
                    cells.Append(cell_it.Data().x().ToString(CultureInfo.InvariantCulture));
                    count++;
                }
                if (count == 0)
                {
                    cells.Append('-');
                }
                lines.Add("CJKOUT " + name + " " + b + " " + r + " " + ((int)row.pitch_decision).ToString(CultureInfo.InvariantCulture)
                          + " " + Bits(row.fixed_pitch) + " " + Bits(row.kern_size) + " " + Bits(row.pr_nonsp) + " "
                          + Bits(row.body_size) + " " + Bits(row.space_size) + " " + Bits(row.pr_space) + " "
                          + row.min_space.ToString(CultureInfo.InvariantCulture) + " "
                          + row.max_nonspace.ToString(CultureInfo.InvariantCulture) + " "
                          + row.space_threshold.ToString(CultureInfo.InvariantCulture) + " "
                          + (row.used_dm_model ? "1" : "0") + " " + count.ToString(CultureInfo.InvariantCulture) + " "
                          + cells);
                r++;
            }
            b++;
        }
        return lines;
    }

    // The lines of one Devanagari case, in the order of the harness.
    private static List<string> DevanagariLines(string name, Pix pix, int xheight)
    {
        List<string> lines = new List<string>();
        lines.Add("DEV " + name + " " + xheight.ToString(CultureInfo.InvariantCulture));

        PixelHistogram vertical = new PixelHistogram();
        vertical.ConstructVerticalCountHist(new Image(pix));
        int verticalCount;
        int verticalBest = vertical.GetHistogramMaximum(out verticalCount);
        lines.Add("HIST " + name + " V " + Hex16(HashHistogram(vertical)) + " " + vertical.length() + " " + verticalBest + " "
                  + verticalCount);

        PixelHistogram horizontal = new PixelHistogram();
        horizontal.ConstructHorizontalCountHist(new Image(pix));
        int horizontalCount;
        int horizontalBest = horizontal.GetHistogramMaximum(out horizontalCount);
        lines.Add("HIST " + name + " H " + Hex16(HashHistogram(horizontal)) + " " + horizontal.length() + " " + horizontalBest
                  + " " + horizontalCount);

        lines.Add("MODE " + name + " " + ShiroRekhaSplitter.GetModeHeight(new Image(pix)).ToString(CultureInfo.InvariantCulture));

        ShiroRekhaSplitter.SplitStrategy[] strategies =
        {
            ShiroRekhaSplitter.SplitStrategy.NO_SPLIT,
            ShiroRekhaSplitter.SplitStrategy.MINIMAL_SPLIT,
            ShiroRekhaSplitter.SplitStrategy.MAXIMAL_SPLIT,
        };
        int[] globalValues = { ShiroRekhaSplitter.kUnspecifiedXheight, xheight };
        for (int s = 0; s < 3; s++)
        {
            for (int close = 0; close < 2; close++)
            {
                foreach (int gxh in globalValues)
                {
                    ShiroRekhaSplitter splitter = new ShiroRekhaSplitter();
                    splitter.set_orig_pix(new Image(pix));
                    splitter.set_pageseg_split_strategy(strategies[s]);
                    splitter.set_ocr_split_strategy(strategies[s]);
                    splitter.set_global_xheight(gxh);
                    splitter.set_perform_close(close != 0);
                    bool returned = splitter.Split(true);
                    lines.Add("SPLIT " + name + " " + s + " " + close + " " + Int(gxh) + " P " + (returned ? "1" : "0") + " "
                              + Hex16(HashPix(splitter.splitted_image()?.Pix)));
                    returned = splitter.Split(false);
                    lines.Add("SPLIT " + name + " " + s + " " + close + " " + Int(gxh) + " O " + (returned ? "1" : "0") + " "
                              + Hex16(HashPix(splitter.splitted_image()?.Pix)));
                }
            }
        }

        ShiroRekhaSplitter ccSplitter = new ShiroRekhaSplitter();
        ccSplitter.set_orig_pix(new Image(pix));
        ccSplitter.set_global_xheight(xheight);
        Boxa all = pix.ConnComp(out Pixa ccs, 8);
        _ = all;
        int numCcs = ccs == null ? 0 : ccs.Count;
        for (int i = 0; i < numCcs; i++)
        {
            Box box = ccs.GetBox(i, L_CLONE) ?? throw new InvalidOperationException("pixaGetBox failed.");
            box.GetGeometry(out int x, out int y, out int w, out int h);
            int ccXheight = ccSplitter.GetXheightForCC(box);
            lines.Add("CC " + name + " " + i + " " + Int(x) + " " + Int(y) + " " + Int(w) + " " + Int(h) + " " + Int(ccXheight));

            Pix? clipped = pix.ClipRectangle(box, out _);
            if (clipped == null)
            {
                throw new InvalidOperationException("pixClipRectangle failed.");
            }
            Image word = new Image(clipped);
            ShiroRekhaSplitter.GetShiroRekhaYExtents(word, out int top, out int bottom, out int ylevel);
            lines.Add("YEXT " + name + " " + i + " " + Int(top) + " " + Int(bottom) + " " + Int(ylevel));

            ShiroRekhaSplitter.SplitStrategy[] splitStrategies =
            {
                ShiroRekhaSplitter.SplitStrategy.MINIMAL_SPLIT,
                ShiroRekhaSplitter.SplitStrategy.MAXIMAL_SPLIT,
            };
            for (int s = 0; s < 2; s++)
            {
                Boxa regions = Boxa.Create(0);
                ccSplitter.SplitWordShiroRekha(splitStrategies[s], word, xheight, x, y, regions);
                int count = regions.Count;
                StringBuilder sb = new StringBuilder();
                sb.Append("SWS ").Append(name).Append(' ').Append(i).Append(' ').Append(s + 1).Append(' ').Append(count);
                for (int r = 0; r < count; r++)
                {
                    Box region = regions.GetBox(r, L_CLONE);
                    region.GetGeometry(out int rx, out int ry, out int rw, out int rh);
                    sb.Append(' ').Append(Int(rx)).Append(' ').Append(Int(ry)).Append(' ').Append(Int(rw)).Append(' ').Append(Int(rh));
                }
                lines.Add(sb.ToString());
            }
        }
        return lines;
    }

    private static string Int(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string Hex16(ulong value)
    {
        return value.ToString("x16", CultureInfo.InvariantCulture);
    }

    // The bits of a float, as 8 hex digits.
    private static string Bits(float value)
    {
        return ((uint)BitConverter.SingleToInt32Bits(value)).ToString("x8", CultureInfo.InvariantCulture);
    }

    // FNV-1a over the pixels, row by row, bit by bit. A null image has hash 0.
    private static ulong HashPix(Pix? pix)
    {
        if (pix == null)
        {
            return 0;
        }
        ulong h = kBasis;
        int width = pix.Width;
        int height = pix.Height;
        int wpl = pix.Wpl;
        uint[] data = pix.Data;
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<uint> line = data.AsSpan(y * wpl, wpl);
            for (int x = 0; x < width; x++)
            {
                h ^= (ulong)ArrayAccess.GetDataBit(line, x);
                h *= kPrime;
            }
        }
        return h;
    }

    // FNV-1a over the histogram values, as unsigned 32-bit values.
    private static ulong HashHistogram(PixelHistogram histogram)
    {
        ulong h = kBasis;
        int[]? values = histogram.hist();
        for (int i = 0; i < histogram.length(); i++)
        {
            h ^= (ulong)(uint)values![i];
            h *= kPrime;
        }
        return h;
    }

    // Reads a binary PBM (P4) file: the header tokens, one white space, then the packed rows (bit 1 = ink).
    private static Pix LoadPbm(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        int pos = 0;
        string magic = ReadToken(bytes, ref pos);
        Assert.Equal("P4", magic);
        int width = int.Parse(ReadToken(bytes, ref pos), CultureInfo.InvariantCulture);
        int height = int.Parse(ReadToken(bytes, ref pos), CultureInfo.InvariantCulture);
        pos++;
        Pix pix = Pix.Create(width, height, 1);
        int wpl = pix.Wpl;
        uint[] data = pix.Data;
        int rowBytes = (width + 7) / 8;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int bit = (bytes[pos + y * rowBytes + x / 8] >> (7 - (x % 8))) & 1;
                if (bit != 0)
                {
                    data[y * wpl + (x >> 5)] |= 1u << (31 - (x & 31));
                }
            }
        }
        return pix;
    }

    private static string ReadToken(byte[] bytes, ref int pos)
    {
        while (pos < bytes.Length && char.IsWhiteSpace((char)bytes[pos]))
        {
            pos++;
        }
        int start = pos;
        while (pos < bytes.Length && !char.IsWhiteSpace((char)bytes[pos]))
        {
            pos++;
        }
        return Encoding.ASCII.GetString(bytes, start, pos - start);
    }
}
