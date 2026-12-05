// Tests for DENORM (normalis.h, normalis.cpp). The first three tests are the cases of
// unittest/denorm_test.cc of upstream Tesseract 5.5.5. The transforms of chains, maps and blocks
// are checked bit for bit by BlobsDifferentialTests.

using System.Collections.Generic;
using Tesseract.CCStruct;
using Tesseract.CCUtil;

namespace Tesseract.Tests.CCStruct;

public sealed class DenormTests
{
    // denorm_test.cc: DENORMTest::ExpectCorrectTransform.
    private static void ExpectCorrectTransform(DENORM denorm, TPOINT src, TPOINT result, bool local)
    {
        TPOINT normed;
        if (local)
        {
            denorm.LocalNormTransform(src, out normed);
        }
        else
        {
            denorm.NormTransform(null, src, out normed);
        }
        Assert.Equal(result.x, normed.x);
        Assert.Equal(result.y, normed.y);
        // Now undo
        TPOINT denormed;
        if (local)
        {
            denorm.LocalDenormTransform(normed, out denormed);
        }
        else
        {
            denorm.DenormTransform(null, normed, out denormed);
        }
        Assert.Equal(src.x, denormed.x);
        Assert.Equal(src.y, denormed.y);
    }

    // denorm_test.cc: DENORMTest.NoRotations. Tests a simple baseline-style normalization.
    [Fact]
    public void NoRotations()
    {
        DENORM denorm = new DENORM();
        denorm.SetupNormalization(null, null, null, 1000.0f, 2000.0f, 2.0f, 3.0f, 0.0f,
                                  (float)DENORM.kBlnBaselineOffset);
        TPOINT pt1 = new TPOINT(1100, 2000);
        TPOINT result1 = new TPOINT(200, DENORM.kBlnBaselineOffset);
        ExpectCorrectTransform(denorm, pt1, result1, true);
        ExpectCorrectTransform(denorm, pt1, result1, false);
        TPOINT pt2 = new TPOINT(900, 2100);
        TPOINT result2 = new TPOINT(-200, 300 + DENORM.kBlnBaselineOffset);
        ExpectCorrectTransform(denorm, pt2, result2, true);
        ExpectCorrectTransform(denorm, pt2, result2, false);
    }

    // denorm_test.cc: DENORMTest.WithRotations. Tests a simple baseline-style normalization with a
    // rotation.
    [Fact]
    public void WithRotations()
    {
        DENORM denorm = new DENORM();
        FCOORD rotation90 = new FCOORD(0.0f, 1.0f);
        denorm.SetupNormalization(null, rotation90, null, 1000.0f, 2000.0f, 2.0f, 3.0f, 0.0f,
                                  (float)DENORM.kBlnBaselineOffset);

        TPOINT pt1 = new TPOINT(1100, 2000);
        TPOINT result1 = new TPOINT(0, 200 + DENORM.kBlnBaselineOffset);
        ExpectCorrectTransform(denorm, pt1, result1, true);
        ExpectCorrectTransform(denorm, pt1, result1, false);
        TPOINT pt2 = new TPOINT(900, 2100);
        TPOINT result2 = new TPOINT(-300, DENORM.kBlnBaselineOffset - 200);
        ExpectCorrectTransform(denorm, pt2, result2, true);
        ExpectCorrectTransform(denorm, pt2, result2, false);
    }

    // denorm_test.cc: DENORMTest.Multiple. Tests a simple baseline-style normalization with a
    // second rotation and scale.
    [Fact]
    public void Multiple()
    {
        DENORM denorm = new DENORM();
        denorm.SetupNormalization(null, null, null, 1000.0f, 2000.0f, 2.0f, 3.0f, 0.0f,
                                  (float)DENORM.kBlnBaselineOffset);

        DENORM denorm2 = new DENORM();
        FCOORD rotation90 = new FCOORD(0.0f, 1.0f);
        denorm2.SetupNormalization(null, rotation90, denorm, 128.0f, 128.0f, 0.5f, 0.25f, 0.0f,
                                   0.0f);
        TPOINT pt1 = new TPOINT(1050, 2000);
        TPOINT result1 = new TPOINT(100, DENORM.kBlnBaselineOffset);
        ExpectCorrectTransform(denorm, pt1, result1, true);
        ExpectCorrectTransform(denorm, pt1, result1, false);
        TPOINT result2 = new TPOINT(DENORM.kBlnBaselineOffset / 4, -14);
        ExpectCorrectTransform(denorm2, result1, result2, true);
        ExpectCorrectTransform(denorm2, pt1, result2, false);
    }

    [Fact]
    public void DefaultsAndAccessors()
    {
        DENORM denorm = new DENORM();
        Assert.Equal(1.0f, denorm.x_scale());
        Assert.Equal(1.0f, denorm.y_scale());
        Assert.Null(denorm.block());
        Assert.Null(denorm.predecessor());
        Assert.Null(denorm.pix());
        Assert.False(denorm.inverse());
        Assert.Same(denorm, denorm.RootDenorm());
        // The default final y shift is the baseline offset.
        denorm.LocalNormTransform(new TPOINT(5, 6), out TPOINT p);
        Assert.Equal(new TPOINT(5, 6 + DENORM.kBlnBaselineOffset), p);
        DENORM next = new DENORM();
        next.SetupNormalization(null, null, denorm, 0.0f, 0.0f, 1.0f, 1.0f, 0.0f, 0.0f);
        Assert.Same(denorm, next.RootDenorm());
        Assert.Same(denorm, next.predecessor());
    }

    [Fact]
    public void BlockRotationIsAppliedOnlyWithoutFirstNorm()
    {
        BLOCK block = new BLOCK("b", true, 0, 0, 0, 0, 100, 100);
        block.set_re_rotation(new FCOORD(0.0f, 1.0f));
        DENORM denorm = new DENORM();
        denorm.SetupNormalization(block, null, null, 0.0f, 0.0f, 1.0f, 1.0f, 0.0f, 0.0f);
        // NormTransform turns by the inverse of the re-rotation first: (10, 0) -> (0, -10).
        denorm.NormTransform(null, new TPOINT(10, 0), out TPOINT normed);
        Assert.Equal(new TPOINT(0, -10), normed);
        denorm.DenormTransform(null, normed, out TPOINT back);
        Assert.Equal(new TPOINT(10, 0), back);
        // With the denorm itself as the first or last one, the block rotation is not used.
        denorm.NormTransform(denorm, new TPOINT(10, 0), out normed);
        Assert.Equal(new TPOINT(10, 0), normed);
        denorm.DenormTransform(denorm, new TPOINT(10, 0), out back);
        Assert.Equal(new TPOINT(10, 0), back);
    }

    [Fact]
    public void NonLinearMapsEvenOutTheEdgeDensity()
    {
        // A box 4 wide and 2 high with an edge in the middle of every row: x_coords has one edge at
        // x = 2 per row, y_coords is empty.
        TBOX box = new TBOX(10, 20, 14, 22);
        List<List<int>> xc = new List<List<int>> { new List<int> { 2 }, new List<int> { 2 } };
        List<List<int>> yc = new List<List<int>>
        {
            new List<int>(), new List<int>(), new List<int>(), new List<int>()
        };
        DENORM denorm = new DENORM();
        denorm.SetupNonLinear(null, box, 100.0f, 50.0f, 0.0f, 0.0f, xc, yc);
        Assert.NotNull(denorm.x_map_);
        Assert.NotNull(denorm.y_map_);
        Assert.Equal(5, denorm.x_map_.Length);
        Assert.Equal(3, denorm.y_map_.Length);
        // The maps end at the target size and are non-decreasing.
        Assert.Equal(100.0f, denorm.x_map_[4]);
        Assert.Equal(50.0f, denorm.y_map_[2]);
        for (int i = 1; i < denorm.x_map_.Length; ++i)
        {
            Assert.True(denorm.x_map_[i] >= denorm.x_map_[i - 1]);
        }
        // The origin of the box maps to the origin, anything past the top right to the maximum.
        denorm.LocalNormTransform(new FCOORD(10.0f, 20.0f), out FCOORD low);
        Assert.Equal(denorm.x_map_[0], low.x());
        Assert.Equal(denorm.y_map_[0], low.y());
        denorm.LocalNormTransform(new FCOORD(500.0f, 500.0f), out FCOORD high);
        Assert.Equal(100.0f, high.x());
        Assert.Equal(50.0f, high.y());
        // The inverse of a map value is the integer offset.
        denorm.LocalDenormTransform(new FCOORD(denorm.x_map_[2], denorm.y_map_[1]), out FCOORD back);
        Assert.Equal(12.0f, back.x());
        Assert.Equal(21.0f, back.y());
        // A copy of a DENORM does not copy the maps, as upstream.
        DENORM copy = new DENORM(denorm);
        Assert.Null(copy.x_map_);
        Assert.Null(copy.y_map_);
    }

    [Fact]
    public void XHeightRangeAcceptsAnythingWithoutTopAndBottom()
    {
        UNICHARSET u = new UNICHARSET();
        u.unichar_insert("a");
        u.post_load_setup();
        DENORM denorm = new DENORM();
        denorm.XHeightRange((int)SpecialUnicharCodes.SPECIAL_UNICHAR_CODES_COUNT, u, new TBOX(0, 0, 10, 10),
                            out float min_xht, out float max_xht, out float yshift);
        Assert.Equal(0.0f, min_xht);
        Assert.Equal(float.MaxValue, max_xht);
        Assert.Equal(0.0f, yshift);
    }
}
