// Port of unittest/colpartition_test.cc (Tesseract 5.5.5) to xUnit.
//
// Upstream subclasses ColPartition to reach set_first_column and set_last_column. The managed
// ColPartition is sealed, and these setters are internal, so the tests set the column range
// directly on a ColPartition instance. The cases and expected values are the same.

using Tesseract.Textord;
using Xunit;

namespace Tesseract.Tests.Textord;

public sealed class ColPartitionTests
{
    // colpartition_test.cc: ColPartitionTest::IsInSameColumnAsReflexive.
    [Fact]
    public void IsInSameColumnAsReflexive()
    {
        ColPartition a = new ColPartition();
        ColPartition b = new ColPartition();
        SetColumnRange(a, 1, 2);
        SetColumnRange(b, 3, 3);
        Assert.True(a.IsInSameColumnAs(a));
        Assert.True(b.IsInSameColumnAs(b));
    }

    // colpartition_test.cc: ColPartitionTest::IsInSameColumnAsBorders.
    [Fact]
    public void IsInSameColumnAsBorders()
    {
        ColPartition a = new ColPartition();
        ColPartition b = new ColPartition();
        ColPartition c = new ColPartition();
        ColPartition d = new ColPartition();
        SetColumnRange(a, 0, 1);
        SetColumnRange(b, 1, 2);
        SetColumnRange(c, 2, 3);
        SetColumnRange(d, 4, 5);
        Assert.True(a.IsInSameColumnAs(b));
        Assert.True(b.IsInSameColumnAs(a));
        Assert.False(c.IsInSameColumnAs(d));
        Assert.False(d.IsInSameColumnAs(c));
        Assert.False(a.IsInSameColumnAs(d));
    }

    // colpartition_test.cc: ColPartitionTest::IsInSameColumnAsSuperset.
    [Fact]
    public void IsInSameColumnAsSuperset()
    {
        ColPartition a = new ColPartition();
        ColPartition b = new ColPartition();
        SetColumnRange(a, 4, 7);
        SetColumnRange(b, 2, 8);
        Assert.True(a.IsInSameColumnAs(b));
        Assert.True(b.IsInSameColumnAs(a));
    }

    // colpartition_test.cc: ColPartitionTest::IsInSameColumnAsPartialOverlap.
    [Fact]
    public void IsInSameColumnAsPartialOverlap()
    {
        ColPartition a = new ColPartition();
        ColPartition b = new ColPartition();
        SetColumnRange(a, 3, 8);
        SetColumnRange(b, 6, 10);
        Assert.True(a.IsInSameColumnAs(b));
        Assert.True(b.IsInSameColumnAs(a));
    }

    // colpartition_test.cc: TestableColPartition::SetColumnRange.
    private static void SetColumnRange(ColPartition part, int first, int last)
    {
        part.set_first_column(first);
        part.set_last_column(last);
    }
}
