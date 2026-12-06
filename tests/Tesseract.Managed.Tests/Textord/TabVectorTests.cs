// Port of upstream unittest/tabvector_test.cc geometry tests.

using Tesseract.CCStruct;
using Tesseract.Textord;
using Xunit;

namespace Tesseract.Tests.Textord;

public sealed class TabVectorTests
{
    private static TabVector MakeVector(int x1, int y1, int x2, int y2)
    {
        TabVector vector = new TabVector();
        vector.set_startpt(new ICOORD((short)x1, (short)y1));
        vector.set_endpt(new ICOORD((short)x2, (short)y2));
        return vector;
    }

    [Fact]
    public void SetStartAndEndPointsMatch()
    {
        TabVector vector = new TabVector();
        ICOORD start = new ICOORD(51, 65);
        ICOORD end = new ICOORD(7568, 234);
        vector.set_startpt(start);
        vector.set_endpt(end);
        Assert.Equal(start.x(), vector.startpt().x());
        Assert.Equal(start.y(), vector.startpt().y());
        Assert.Equal(end.x(), vector.endpt().x());
        Assert.Equal(end.y(), vector.endpt().y());
    }

    [Fact]
    public void XAtYMatchesUpstreamGeometryCases()
    {
        TabVector vector = MakeVector(0, 0, 100, 100);
        for (int y = 0; y <= 100; y++)
        {
            Assert.Equal(y, vector.XAtY(y));
        }
        vector = MakeVector(120, 0, 120, 100);
        for (int y = 0; y <= 100; y++)
        {
            Assert.Equal(120, vector.XAtY(y));
        }
        vector = MakeVector(0, 76, 100, 76);
        Assert.Equal(0, vector.XAtY(76));
        Assert.Equal(0, vector.XAtY(10));
        vector = MakeVector(7804, 504, 7968, 11768);
        Assert.Equal(7886, vector.XAtY(6136));
        vector = MakeVector(50, 120, 150, 120);
        Assert.Equal(50, vector.XAtY(120));
        vector = MakeVector(0, 0, 2, 10000);
        Assert.Equal(0, vector.XAtY(1));
        Assert.Equal(0, vector.XAtY(4999));
        Assert.Equal(1, vector.XAtY(5001));
        Assert.Equal(1, vector.XAtY(9999));
    }

    [Fact]
    public void VOverlapMatchesUpstreamGeometryCases()
    {
        TabVector vector = MakeVector(0, 0, 100, 100);
        Assert.Equal(80, vector.VOverlap(90, 10));
        Assert.Equal(100, vector.VOverlap(100, 0));
        vector = MakeVector(0, 10, 100, 90);
        Assert.Equal(80, vector.VOverlap(100, 0));
    }

    [Fact]
    public void CompatibleEndpointConstraintsAreAppliedToBothVectors()
    {
        TabVector first = MakeVector(10, 0, 10, 100);
        TabVector second = MakeVector(20, 10, 20, 110);
        first.set_extended_ymin(0);
        first.set_extended_ymax(120);
        second.set_extended_ymin(0);
        second.set_extended_ymax(120);
        first.SetupConstraints();
        second.SetupConstraints();
        first.SetupPartnerConstraints(second);
        first.ApplyConstraints();
        Assert.Equal(0, first.startpt().y());
        Assert.Equal(115, first.endpt().y());
        Assert.Equal(0, second.startpt().y());
        Assert.Equal(115, second.endpt().y());
    }

    [Fact]
    public void SimilarVectorsMergeAndRetainOnePartner()
    {
        TabVector keep = MakeVector(10, 0, 10, 100);
        TabVector merge = MakeVector(12, 0, 12, 100);
        keep.set_alignment(TabAlignment.TA_LEFT_ALIGNED);
        merge.set_alignment(TabAlignment.TA_LEFT_ALIGNED);
        Assert.True(merge.SimilarTo(new ICOORD(0, 100), keep));

        TabVector partner = MakeVector(100, 0, 100, 100);
        partner.set_alignment(TabAlignment.TA_RIGHT_ALIGNED);
        keep.AddPartner(partner);
        Assert.Same(partner, keep.GetSinglePartner());
        Assert.True(keep.IsAPartner(partner));
        Assert.False(keep.Partnerless());

        merge.MergeWith(new ICOORD(0, 100), keep);
        Assert.Equal(100, merge.endpt().y() - merge.startpt().y());
        Assert.Same(partner, merge.GetSinglePartner());
        merge.Delete(null);
        Assert.True(partner.Partnerless());
    }

    [Fact]
    public void XYFlipSwapsCoordinates()
    {
        TabVector vector = MakeVector(1, 2, 3, 4);
        vector.XYFlip();
        Assert.Equal(2, vector.startpt().x());
        Assert.Equal(1, vector.startpt().y());
        Assert.Equal(4, vector.endpt().x());
        Assert.Equal(3, vector.endpt().y());
    }
}
