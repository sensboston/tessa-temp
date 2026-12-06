// Differential tests for paragraphs.cpp: DetectParagraphs on 400 broad and 6 targeted synthetic RowInfo cases,
// plus a direct both-open-edge ParagraphModelSmearer case.
// The generator is mirrored by tests/native/paragraphs/harness.cpp. Every output row is compared
// with the real upstream paragraph detector in paragraphs-expected.txt.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Tesseract.CCMain;
using Tesseract.CCStruct;
using Xunit;
using PARA_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.PARA>;

namespace Tesseract.Tests.CCMain;

public sealed class ParagraphsReferenceTests
{
    private readonly struct RowCase
    {
        internal readonly int left;
        internal readonly int right;
        internal readonly int width;
        internal readonly int words;
        internal readonly bool ltr;
        internal readonly bool leaders;
        internal readonly bool drop_cap;
        internal readonly bool left_list;
        internal readonly bool left_starts;
        internal readonly bool left_ends;
        internal readonly bool right_list;
        internal readonly bool right_starts;
        internal readonly bool right_ends;

        // tests/native/paragraphs/harness.cpp: RowCase::RowCase.
        internal RowCase(int leftValue, int rightValue, int wordWidth, int wordCount, bool leftToRight,
                         bool hasLeaders, bool hasDropCap, bool leftList, bool leftStarts, bool leftEnds,
                         bool rightList, bool rightStarts, bool rightEnds)
        {
            left = leftValue;
            right = rightValue;
            width = wordWidth;
            words = wordCount;
            ltr = leftToRight;
            leaders = hasLeaders;
            drop_cap = hasDropCap;
            left_list = leftList;
            left_starts = leftStarts;
            left_ends = leftEnds;
            right_list = rightList;
            right_starts = rightStarts;
            right_ends = rightEnds;
        }
    }

    // tests/native/paragraphs/harness.cpp: kOneTabCases. Right indents and first-word widths of
    // left-aligned blocks with one left tab stop and three right tab stops (cases 402-405).
    private static readonly int[][] OneTabRights =
    {
        new[] { 40, 40, 40, 70, 0 },
        new[] { 40, 70, 40, 40, 70, 0 },
        new[] { 12, 6, 0, 70, 0, 3 },
        new[] { 3, 6, 0, 70, 0, 3, 3, 6 }
    };

    private static readonly int[][] OneTabWidths =
    {
        new[] { 12, 22, 42, 22, 42 },
        new[] { 22, 12, 12, 42, 12, 2 },
        new[] { 12, 2, 2, 42, 32, 42 },
        new[] { 12, 22, 32, 32, 32, 42, 12, 42 }
    };

    private const int FirstOneTabCase = 402;
    private const int CaseCount = FirstOneTabCase + 4;

    // tests/native/paragraphs/harness.cpp: GenerateRow.
    private static RowCase GenerateRow(int case_id, int row_id)
    {
        if (case_id >= FirstOneTabCase)
        {
            return new RowCase(0, OneTabRights[case_id - FirstOneTabCase][row_id],
                OneTabWidths[case_id - FirstOneTabCase][row_id], 2,
                true, false, false, false, false, false, false, false, false);
        }
        if (case_id == 400)
        {
            int[] leftStops = { 15, 15, 0, 0, 0, 0, 0, 0, 0, 0, 0, 8 };
            int[] rightStops = { 20, 20, 0, 0, 0, 0, 0, 0, 0, 0, 20, 20 };
            return new RowCase(leftStops[row_id], rightStops[row_id], row_id == 11 ? 16 : 5, row_id == 11 ? 1 : 2,
                true, false, false, false, false, false, false, row_id != 0, false);
        }
        if (case_id == 401)
        {
            int[] rightStops = { 0, 0, 12, 12, 30, 30, 12, 12 };
            return new RowCase(0, rightStops[row_id], 8, row_id == 7 ? 1 : 2,
                true, false, false, false, false, false, false, row_id != 0, false);
        }
        int kind = case_id % 10;
        int left = 0;
        int right = 0;
        switch (kind)
        {
            case 0:
                left = row_id % 5 == 0 ? 20 : 0;
                break;
            case 1:
                right = row_id % 5 == 0 ? 20 : 0;
                break;
            case 2:
                left = row_id % 2 == 0 ? 5 : 12;
                right = row_id % 2 == 0 ? 12 : 5;
                break;
            case 3:
                left = row_id % 3 == 0 ? 30 : 10;
                right = row_id % 4 == 0 ? 20 : 0;
                break;
            case 4:
                left = row_id % 3 == 0 ? 16 : 0;
                right = row_id % 4 == 0 ? 12 : 0;
                break;
            case 5:
                left = ((case_id * 11 + row_id * 7) % 5) * 6;
                right = ((case_id * 13 + row_id * 3) % 4) * 7;
                break;
            case 6:
                left = row_id < 2 ? 24 : row_id % 3 * 4;
                right = row_id % 4 == 0 ? 14 : row_id % 2 * 3;
                break;
            case 7:
                left = row_id % 4 == 0 ? 28 : 0;
                right = row_id % 4 == 0 ? 0 : 18;
                break;
            case 8:
                left = row_id % 2 * 18;
                right = row_id % 3 * 9;
                break;
            default:
                left = 0;
                right = row_id % 5 * 6;
                break;
        }
        return new RowCase(left, right, 5 + (case_id * 13 + row_id * 7) % 30,
            (case_id + row_id) % 17 == 0 ? 0 : 1 + (case_id + row_id) % 3,
            case_id % 4 != 0, kind == 3 && row_id % 2 == 0, case_id % 17 == 0 && row_id == 0,
            kind == 4 && row_id % 2 == 0, row_id % 4 == 0, row_id % 5 == 0,
            kind == 7 && row_id % 3 == 0, row_id % 3 == 1, row_id % 4 == 3);
    }

    // tests/native/paragraphs/harness.cpp: MakeRow.
    private static RowInfo MakeRow(RowCase spec, int case_id, int row_id)
    {
        int row_height = case_id == 400 ? 30 : case_id == 401 ? 24 : 10;
        int bottom = -row_height * (row_id + 1);
        int top = -row_height * row_id;
        return new RowInfo
        {
            text = "synthetic paragraph case",
            ltr = spec.ltr,
            has_leaders = spec.leaders,
            has_drop_cap = spec.drop_cap,
            pix_ldistance = spec.left,
            pix_rdistance = spec.right,
            pix_xheight = 10.0f + case_id % 3,
            average_interword_space = case_id >= 400 ? 5 : 4 + case_id % 6,
            num_words = spec.words,
            lword_box = new TBOX((short)spec.left, (short)bottom, (short)(spec.left + spec.width), (short)top),
            rword_box = new TBOX((short)(500 - spec.right - spec.width), (short)bottom,
                                 (short)(500 - spec.right), (short)top),
            lword_text = spec.left_list ? "1." : "word",
            rword_text = spec.right_list ? "*" : "sentence.",
            lword_indicates_list_item = spec.left_list,
            lword_likely_starts_idea = spec.left_starts,
            lword_likely_ends_idea = spec.left_ends,
            rword_indicates_list_item = spec.right_list,
            rword_likely_starts_idea = spec.right_starts,
            rword_likely_ends_idea = spec.right_ends
        };
    }

    // tests/native/paragraphs/harness.cpp: PrintCase.
    private static void PrintCase(StringBuilder output, int case_id)
    {
        int row_count = case_id == 0 ? 0 : case_id == 400 ? 12 : case_id == 401 ? 8 : 1 + case_id * 7 % 12;
        if (case_id >= FirstOneTabCase)
        {
            row_count = OneTabRights[case_id - FirstOneTabCase].Length;
        }
        var row_infos = new List<RowInfo>();
        for (int row_id = 0; row_id < row_count; ++row_id)
        {
            row_infos.Add(MakeRow(GenerateRow(case_id, row_id), case_id, row_id));
        }
        var row_owners = new List<PARA?>();
        var paragraphs = new PARA_LIST();
        var models = new List<ParagraphModel>();
        Paragraphs.DetectParagraphs(0, row_infos, row_owners, paragraphs, models);
        var paragraph_ids = new Dictionary<PARA, int>();
        var paragraph_iterator = new PARA_LIST.Iterator(paragraphs);
        int paragraph_id = 0;
        for (paragraph_iterator.MarkCyclePt(); !paragraph_iterator.CycledList(); paragraph_iterator.Forward())
        {
            paragraph_ids.Add(paragraph_iterator.Data(), paragraph_id++);
        }
        for (int row_id = 0; row_id < row_count; ++row_id)
        {
            PARA paragraph = row_owners[row_id]!;
            int id = paragraph_ids[paragraph];
            int justification = -1;
            int margin = -1;
            int first_indent = -1;
            int body_indent = -1;
            int tolerance = -1;
            if (paragraph.model != null)
            {
                justification = (int)paragraph.model.justification();
                margin = paragraph.model.margin();
                first_indent = paragraph.model.first_indent();
                body_indent = paragraph.model.body_indent();
                tolerance = paragraph.model.tolerance();
            }
            output.Append("ROW\t").Append(N(case_id)).Append('\t').Append(N(row_id)).Append('\t').Append(N(id))
                  .Append('\t').Append(N(justification)).Append('\t').Append(B(paragraph.is_list_item))
                  .Append('\t').Append(B(paragraph.is_very_first_or_continuation))
                  .Append('\t').Append(B(paragraph.has_drop_cap)).Append('\t').Append(N(margin))
                  .Append('\t').Append(N(first_indent)).Append('\t').Append(N(body_indent)).Append('\t')
                  .Append(N(tolerance)).Append('\n');
        }
    }

    // tests/native/paragraphs/harness.cpp: MakeSmearRow and PrintBothOpenSmearCase.
    private static RowInfo MakeSmearRow(int left, int right, int width, bool startsIdea, bool endsIdea)
    {
        return new RowInfo
        {
            text = "smear regression",
            ltr = true,
            has_leaders = false,
            has_drop_cap = false,
            pix_ldistance = left,
            pix_rdistance = right,
            pix_xheight = 10.0f,
            average_interword_space = 0,
            num_words = 1,
            lword_box = new TBOX((short)left, -20, (short)(left + width), -10),
            rword_box = new TBOX((short)(500 - right - width), -20, (short)(500 - right), -10),
            lword_text = "word",
            rword_text = "word.",
            lword_indicates_list_item = false,
            lword_likely_starts_idea = startsIdea,
            lword_likely_ends_idea = false,
            rword_indicates_list_item = false,
            rword_likely_starts_idea = false,
            rword_likely_ends_idea = endsIdea
        };
    }

    private static void PrintBothOpenSmearCase(StringBuilder output)
    {
        var infos = new List<RowInfo>
        {
            MakeSmearRow(0, 0, 10, false, false),
            MakeSmearRow(0, 20, 10, false, true),
            MakeSmearRow(0, 0, 10, true, false)
        };
        var rows = new List<RowScratchRegisters>();
        foreach (RowInfo info in infos)
        {
            var row = new RowScratchRegisters();
            row.Init(info);
            rows.Add(row);
        }
        var leftModel = new ParagraphModel(ParagraphJustification.JUSTIFICATION_LEFT, 0, 0, 0, 100);
        var rightModel = new ParagraphModel(ParagraphJustification.JUSTIFICATION_RIGHT, 0, 0, 0, 100);
        rows[0].AddStartLine(leftModel);
        rows[1].AddStartLine(rightModel);
        var models = new List<ParagraphModel> { leftModel, rightModel };
        var theory = new ParagraphTheory(models);
        var smearer = new ParagraphModelSmearer(rows, 0, rows.Count, theory);
        smearer.Smear();
        output.Append("SMEAR\t").Append((char)rows[2].GetLineType(leftModel)).Append('\t')
              .Append((char)rows[2].GetLineType(rightModel)).Append('\n');
    }

    // tests/native/paragraphs/harness.cpp: integer formatting helper N.
    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    // tests/native/paragraphs/harness.cpp: bool formatting helper.
    private static string B(bool value) => value ? "1" : "0";

    // tests/native/paragraphs/harness.cpp: main.
    [Fact]
    public void ParagraphDetectionMatchesNativeSyntheticCases()
    {
        string? expected_path = Environment.GetEnvironmentVariable("TESS_PARAGRAPHS_EXPECTED");
        string? reference_dir = Environment.GetEnvironmentVariable("TESS_PARAGRAPHS_REFERENCE");
        if (string.IsNullOrEmpty(expected_path) || string.IsNullOrEmpty(reference_dir))
        {
            if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Fail("CI must set TESS_PARAGRAPHS_EXPECTED and TESS_PARAGRAPHS_REFERENCE.");
            }
            return;
        }
        string reference_expected = Path.Combine(reference_dir, "paragraphs-expected.txt");
        Assert.True(File.Exists(expected_path), "Missing paragraphs expected file: " + expected_path);
        Assert.True(File.Exists(reference_expected), "Missing paragraphs reference file: " + reference_expected);
        string expected = File.ReadAllText(expected_path);
        Assert.Equal(expected, File.ReadAllText(reference_expected));

        var actual = new StringBuilder();
        actual.Append("HARNESS\tparagraphs\t1\n");
        for (int case_id = 0; case_id < CaseCount; ++case_id)
        {
            PrintCase(actual, case_id);
        }
        PrintBothOpenSmearCase(actual);
        actual.Append("DONE\t").Append(N(CaseCount)).Append('\n');
        Assert.Equal(expected, actual.ToString());
    }
}
