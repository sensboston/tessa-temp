// Tests paragraphs.cpp: AsciiLikelyListItem against the paragraph marker cases from
// unittest/paragraphs_test.cc (ParagraphsTest.ListItemsIdentified).

using Tesseract.CCMain;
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
        Assert.False(Paragraphs.AsciiLikelyListItem(""));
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
}
