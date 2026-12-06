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
}
