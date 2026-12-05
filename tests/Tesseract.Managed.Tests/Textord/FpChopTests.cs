// Focused regression checks for the fixed-pitch chopping helpers in fpchop.cpp.

using Tesseract.CCStruct;
using Tesseract.Textord;

namespace Tesseract.Tests.Textord;

public sealed class FpChopTests
{
    [Fact]
    public void JoiningSegmentsExtendsToTheTopEndpoint()
    {
        C_OUTLINE_FRAG otherEnd = new C_OUTLINE_FRAG();
        C_OUTLINE_FRAG bottom = new C_OUTLINE_FRAG
        {
            start = new ICOORD(4, 1),
            end = new ICOORD(5, 2),
            steps = new[] { new DIR128(0) },
            stepcount = 1,
            other_end = otherEnd,
        };
        C_OUTLINE_FRAG top = new C_OUTLINE_FRAG
        {
            start = new ICOORD(5, 6),
            end = new ICOORD(8, 10),
            steps = new[] { new DIR128(32) },
            stepcount = 1,
        };

        FpChop.join_segments(bottom, top);

        Assert.Equal(new ICOORD(8, 10), bottom.end);
        Assert.Equal(new ICOORD(8, 10), otherEnd.end);
        Assert.Equal(6, bottom.stepcount);
        Assert.Equal((sbyte)96, bottom.steps![1].get_dir());
        Assert.Equal((sbyte)32, bottom.steps![5].get_dir());
    }
}
