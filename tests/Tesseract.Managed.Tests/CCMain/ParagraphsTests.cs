// Tests paragraphs.cpp: AsciiLikelyListItem against the paragraph marker cases from
// unittest/paragraphs_test.cc (ParagraphsTest.ListItemsIdentified).

using Tesseract.CCMain;
using Tesseract.CCStruct;
using Xunit;

namespace Tesseract.Tests.CCMain;

public sealed class ParagraphsTests
{
    // unittest/paragraphs_test.cc: ParagraphsTest.ListItemsIdentified.
    [Fact]
    public void ListItemsIdentified()
    {
        Assert.True(Paragraphs.AsciiLikelyListItem("iii"));
        Assert.True(Paragraphs.AsciiLikelyListItem("A."));
        Assert.True(Paragraphs.AsciiLikelyListItem("B."));
        Assert.True(Paragraphs.AsciiLikelyListItem("C."));
        Assert.True(Paragraphs.AsciiLikelyListItem("1."));
        Assert.True(Paragraphs.AsciiLikelyListItem("2."));
        Assert.True(Paragraphs.AsciiLikelyListItem("3."));
        Assert.True(Paragraphs.AsciiLikelyListItem("1"));
        Assert.True(Paragraphs.AsciiLikelyListItem("2"));
        Assert.True(Paragraphs.AsciiLikelyListItem("3"));
        Assert.True(Paragraphs.AsciiLikelyListItem("[[1]]"));
        Assert.True(Paragraphs.AsciiLikelyListItem("A-1."));
        Assert.True(Paragraphs.AsciiLikelyListItem("A-2"));
        Assert.True(Paragraphs.AsciiLikelyListItem("(A)(i)"));
        Assert.True(Paragraphs.AsciiLikelyListItem("*"));
        Assert.True(Paragraphs.AsciiLikelyListItem("+"));
        Assert.True(Paragraphs.AsciiLikelyListItem("."));

        Assert.False(Paragraphs.AsciiLikelyListItem("The"));
        Assert.False(Paragraphs.AsciiLikelyListItem("first"));
        Assert.False(Paragraphs.AsciiLikelyListItem("house"));
        Assert.False(Paragraphs.AsciiLikelyListItem("Oregonian."));
        Assert.False(Paragraphs.AsciiLikelyListItem("on."));
        Assert.True(Paragraphs.AsciiLikelyListItem(""));
        Assert.False(Paragraphs.AsciiLikelyListItem("AB"));
    }

    // paragraphs.cpp: LeftWordAttributes and RightWordAttributes, ASCII fallback.
    [Fact]
    public void AsciiWordAttributesMatchParagraphHeuristics()
    {
        Paragraphs.LeftWordAttributes(null, null, "A.", out bool leftList, out bool leftStarts, out bool leftEnds);
        Assert.True(leftList);
        Assert.True(leftStarts);
        Assert.False(leftEnds);

        Paragraphs.RightWordAttributes(null, null, "A.", out bool rightList, out bool rightStarts, out bool rightEnds);
        Assert.True(rightList);
        Assert.True(rightStarts);
        Assert.True(rightEnds);

        Paragraphs.LeftWordAttributes(null, null, string.Empty, out bool emptyList, out bool emptyStarts,
                                     out bool emptyEnds);
        Assert.False(emptyList);
        Assert.False(emptyStarts);
        Assert.True(emptyEnds);
    }

    // paragraphs.cpp: RowScratchRegisters::Init, AddStartLine and GetLineType.
    [Fact]
    public void RowScratchRegistersTrackStartAndBodyHypotheses()
    {
        var info = new RowInfo
        {
            pix_ldistance = 20,
            pix_rdistance = 5
        };
        var row = new RowScratchRegisters();
        row.Init(info);
        var model = new ParagraphModel(ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0);

        Assert.Equal(20, row.lindent_);
        Assert.Equal(5, row.rindent_);
        Assert.Equal(LineType.LT_UNKNOWN, row.GetLineType());

        row.AddStartLine(model);
        Assert.Equal(LineType.LT_START, row.GetLineType());
        Assert.Equal(LineType.LT_START, row.GetLineType(model));

        row.AddBodyLine(model);
        Assert.Equal(LineType.LT_MULTIPLE, row.GetLineType(model));
        row.SetUnknown();
        Assert.Equal(LineType.LT_UNKNOWN, row.GetLineType());
    }

    // paragraphs.cpp: ValidFirstLine and ValidBodyLine.
    [Fact]
    public void ParagraphModelMatchesExpectedLeftIndents()
    {
        var model = new ParagraphModel(ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0);
        var first = new RowScratchRegisters();
        first.Init(new RowInfo { pix_ldistance = 20 });
        var body = new RowScratchRegisters();
        body.Init(new RowInfo { pix_ldistance = 0 });
        var rows = new System.Collections.Generic.List<RowScratchRegisters> { first, body };

        Assert.True(Paragraphs.ValidFirstLine(rows, 0, model));
        Assert.False(Paragraphs.ValidBodyLine(rows, 0, model));
        Assert.True(Paragraphs.ValidBodyLine(rows, 1, model));
        Assert.False(Paragraphs.ValidFirstLine(rows, 1, model));
        Assert.True(Paragraphs.RowsFitModel(rows, 0, 2, model));
    }

    // paragraphs.cpp: ParagraphTheory::AddModel, Fits and IndexOf.
    [Fact]
    public void ParagraphTheoryReusesComparableModels()
    {
        var models = new System.Collections.Generic.List<ParagraphModel>();
        var theory = new ParagraphTheory(models);
        var first = new ParagraphModel(ParagraphJustification.JUSTIFICATION_LEFT, 0, 20, 0, 0);
        ParagraphModel stored = theory.AddModel(first);
        ParagraphModel same = theory.AddModel(new ParagraphModel(ParagraphJustification.JUSTIFICATION_LEFT,
                                                                 0, 20, 0, 0));
        Assert.Same(stored, same);
        Assert.Equal(0, theory.IndexOf(stored));
        Assert.Equal(-1, theory.IndexOf(first));
    }

    // paragraphs.cpp: GeometricClassify, the three-tab-stop paragraph case.
    [Fact]
    public void GeometricClassifyFindsFirstLineIndent()
    {
        var rows = new System.Collections.Generic.List<RowScratchRegisters>();
        int[] left = { 20, 0, 0, 0 };
        for (int i = 0; i < left.Length; ++i)
        {
            var info = new RowInfo
            {
                ltr = true,
                num_words = 1,
                pix_ldistance = left[i],
                pix_rdistance = 0,
                average_interword_space = 5,
                lword_box = new TBOX(0, 0, 10, 10),
                rword_box = new TBOX(0, 0, 10, 10)
            };
            var row = new RowScratchRegisters();
            row.Init(info);
            rows.Add(row);
        }
        var models = new System.Collections.Generic.List<ParagraphModel>();
        var theory = new ParagraphTheory(models);

        Paragraphs.GeometricClassify(rows, 0, rows.Count, theory);

        Assert.Single(models);
        Assert.Equal(LineType.LT_START, rows[0].GetLineType(models[0]));
        Assert.Equal(LineType.LT_BODY, rows[1].GetLineType(models[0]));
        Assert.Equal(ParagraphJustification.JUSTIFICATION_LEFT, models[0].justification());
        Assert.Equal(20, models[0].first_indent());
        Assert.Equal(0, models[0].body_indent());
    }
}
