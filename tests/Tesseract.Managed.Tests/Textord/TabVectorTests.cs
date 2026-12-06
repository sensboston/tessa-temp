using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using Xunit;

namespace Tesseract.Tests.Textord;

public sealed class TabVectorTests
{
    private static BLOBNBOX MakeBlob(int left, int bottom, int right, int top)
    {
        return new BLOBNBOX(C_BLOB.FakeBlob(new TBOX((short)left, (short)bottom, (short)right, (short)top)));
    }

    private static TabVector MakeVector(int x, ref int vertical_x, ref int vertical_y)
    {
        ConsList<BLOBNBOX> blobs = new ConsList<BLOBNBOX>();
        ConsList<BLOBNBOX>.Iterator it = new ConsList<BLOBNBOX>.Iterator(blobs);
        it.AddToEnd(MakeBlob(x, 10, x + 8, 25));
        it.AddToEnd(MakeBlob(x, 45, x + 8, 60));
        return TabVector.FitVector(TabAlignment.TA_LEFT_ALIGNED, new ICOORD(0, 100), 0, 100,
                                   blobs, ref vertical_x, ref vertical_y)!;
    }

    [Fact]
    public void ShallowCopyAndSetYKeepVectorGeometry()
    {
        int vertical_x = 0;
        int vertical_y = 1;
        TabVector vector = MakeVector(100, ref vertical_x, ref vertical_y);
        vector.SetYStart(20);
        TabVector copy = vector.ShallowCopy();
        Assert.Equal(20, vector.startpt().y());
        Assert.Equal(vector.startpt().x(), copy.startpt().x());
        Assert.Equal(vector.endpt().x(), copy.endpt().x());
        Assert.Equal(0, copy.BoxCount());
        Assert.Equal(vector.extended_ymin(), copy.extended_ymin());
        Assert.Equal(vector.extended_ymax(), copy.extended_ymax());
    }

    [Fact]
    public void PartnerConstraintsApplySharedTopAndBottom()
    {
        int vertical_x = 0;
        int vertical_y = 1;
        TabVector first = MakeVector(100, ref vertical_x, ref vertical_y);
        TabVector second = MakeVector(120, ref vertical_x, ref vertical_y);
        first.AddPartner(second);
        second.AddPartner(first);
        first.SetupConstraints();
        second.SetupConstraints();
        first.SetupPartnerConstraints();
        first.ApplyConstraints();
        Assert.Equal(first.startpt().y(), second.startpt().y());
        Assert.Equal(first.endpt().y(), second.endpt().y());
    }

    [Fact]
    public void MergeRepointsPartnersFromDeletedVector()
    {
        int vertical_x = 0;
        int vertical_y = 1;
        TabVector first = MakeVector(100, ref vertical_x, ref vertical_y);
        TabVector second = MakeVector(104, ref vertical_x, ref vertical_y);
        TabVector partner = new TabVector();
        first.AddPartner(partner);
        partner.AddPartner(first);
        ConsList<TabVector> vectors = new ConsList<TabVector>();
        ConsList<TabVector>.Iterator it = new ConsList<TabVector>.Iterator(vectors);
        it.AddToEnd(first);
        it.AddToEnd(second);
        TabVector.MergeSimilarTabVectors(new ICOORD(0, 100), vectors, null);
        Assert.True(first.Partnerless());
        Assert.True(partner.IsAPartner(second));
        Assert.True(second.IsAPartner(partner));
    }

    [Fact]
    public void AddPartnerIgnoresSeparatorAndDeduplicatesLastPartner()
    {
        TabVector vector = new TabVector();
        TabVector partner = new TabVector();
        TabVector separator = new TabVector(vector, TabAlignment.TA_SEPARATOR, new ICOORD(0, 1),
                                            MakeBlob(0, 0, 10, 20));
        Assert.True(vector.Partnerless());
        vector.AddPartner(separator);
        Assert.True(vector.Partnerless());
        vector.AddPartner(partner);
        vector.AddPartner(partner);
        Assert.False(vector.Partnerless());
        Assert.True(vector.IsAPartner(partner));
        Assert.Same(partner, vector.GetSinglePartner());
    }

    [Fact]
    public void RaggedCopyUsesBlobGeometryAndSourceExtensions()
    {
        int vertical_x = 0;
        int vertical_y = 1;
        TabVector source = MakeVector(100, ref vertical_x, ref vertical_y);
        BLOBNBOX blob = MakeBlob(140, 30, 150, 55);
        TabVector copy = new TabVector(source, TabAlignment.TA_LEFT_RAGGED, new ICOORD(0, 100), blob);
        Assert.Equal(1, copy.BoxCount());
        Assert.Equal(30, copy.startpt().y());
        Assert.Equal(55, copy.endpt().y());
        Assert.Equal(source.extended_ymin(), copy.extended_ymin());
        Assert.Equal(source.extended_ymax(), copy.extended_ymax());
    }

    [Fact]
    public void MergeSimilarVectorsCombinesBoxesAndExtensions()
    {
        int vertical_x = 0;
        int vertical_y = 1;
        TabVector first = MakeVector(100, ref vertical_x, ref vertical_y);
        TabVector second = MakeVector(104, ref vertical_x, ref vertical_y);
        ConsList<TabVector> vectors = new ConsList<TabVector>();
        ConsList<TabVector>.Iterator it = new ConsList<TabVector>.Iterator(vectors);
        it.AddToEnd(first);
        it.AddToEnd(second);
        TabVector.MergeSimilarTabVectors(new ICOORD(0, 100), vectors, null);
        Assert.Equal(1, vectors.Length());
        Assert.Equal(4, first.BoxCount() + second.BoxCount());
    }
}
