// Port of unittest/list_test.cc (Tesseract 5.5.5).

using Tesseract.CCUtil;

namespace Tesseract.Tests.CCUtil;

public class ListTests
{
    private const int ListSize = 5;

    private sealed class Clst
    {
        public Clst(int n) => Value = n;
        public int Value { get; }
    }

    private sealed class Elst : IntrusiveForwardList<Elst>.Link
    {
        public Elst(int n) => Value = n;
        public int Value { get; }
    }

    private sealed class Elst2 : IntrusiveList<Elst2>.Link
    {
        public Elst2(int n) => Value = n;
        public int Value { get; }
    }

    [Fact]
    public void TestCLIST()
    {
        var list = new ConsList<Clst>();
        Assert.True(list.Empty());
        Assert.Equal(0, list.Length());
        var it = new ConsList<Clst>.Iterator(list);
        for (int i = 0; i < ListSize; i++)
        {
            it.AddToEnd(new Clst(i));
        }
        Assert.False(list.Empty());
        Assert.Equal(ListSize, list.Length());
        it.MoveToFirst();
        int n = 0;
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            Assert.True(n == 0 || !it.AtFirst());
            Assert.Equal(n, it.Data().Value);
            n++;
            Assert.True(n != ListSize || it.AtLast());
        }
        it.Forward();
        n++;
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            Clst? lst = it.Extract();
            Assert.NotNull(lst);
            Assert.Equal(n % ListSize, lst!.Value);
            n++;
        }
    }

    [Fact]
    public void TestELIST()
    {
        var list = new IntrusiveForwardList<Elst>();
        Assert.True(list.Empty());
        Assert.Equal(0, list.Length());
        var it = new IntrusiveForwardList<Elst>.Iterator(list);
        for (int i = 0; i < ListSize; i++)
        {
            it.AddToEnd(new Elst(i));
        }
        Assert.False(list.Empty());
        Assert.Equal(ListSize, list.Length());
        it.MoveToFirst();
        int n = 0;
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            Assert.True(n == 0 || !it.AtFirst());
            Assert.Equal(n, it.Data().Value);
            n++;
            Assert.True(n != ListSize || it.AtLast());
        }
        it.Forward();
        n++;
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            Elst? elst = it.Extract();
            Assert.NotNull(elst);
            Assert.Equal(n % ListSize, elst!.Value);
            n++;
        }
    }

    [Fact]
    public void TestELIST2()
    {
        var list = new IntrusiveList<Elst2>();
        Assert.True(list.Empty());
        Assert.Equal(0, list.Length());
        var it = new IntrusiveList<Elst2>.Iterator(list);
        for (int i = 0; i < ListSize; i++)
        {
            it.AddToEnd(new Elst2(i));
        }
        Assert.False(list.Empty());
        Assert.Equal(ListSize, list.Length());
        it.MoveToFirst();
        int n = 0;
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            Assert.True(n == 0 || !it.AtFirst());
            Assert.Equal(n, it.Data().Value);
            n++;
            Assert.True(n != ListSize || it.AtLast());
        }
        it.Backward();
        n--;
        for (it.MarkCyclePt(); !it.CycledList(); it.Backward())
        {
            Assert.Equal(n, it.Data().Value);
            n--;
        }
        it.Forward();
        n++;
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            Elst2? lst = it.Extract();
            Assert.NotNull(lst);
            Assert.Equal(n % ListSize, lst!.Value);
            n++;
        }
    }
}
