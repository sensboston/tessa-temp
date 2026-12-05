// Differential scenarios against the upstream Tesseract 5.5.5 list templates.
using System;
using System.IO;
using System.Text;
using Tesseract.CCUtil;
using Xunit;
using Xunit.Abstractions;

namespace Tesseract.Tests.CCUtil;

public sealed class ListDifferentialTests
{
    private readonly ITestOutputHelper output;

    public ListDifferentialTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    private sealed class ForwardItem : IntrusiveForwardList<ForwardItem>.Link
    {
        public ForwardItem(int id) { Id = id; }
        public int Id { get; }
    }

    private sealed class DoublyItem : IntrusiveList<DoublyItem>.Link
    {
        public DoublyItem(int id) { Id = id; }
        public int Id { get; }
    }

    private sealed class ConsItem
    {
        public ConsItem(int id) { Id = id; }
        public int Id { get; }
    }

    private interface IScenario
    {
        bool Empty();
        bool CurrentExtracted();
        void Reset();
        void Add(int choice, int id);
        bool HasCyclePt();
        bool ExtractedCyclePt();
        void Sort();
        int Backward();
        void AddToEnd(int id);
        void CloneIterator();
        void Clear();
        bool IsSorted();
        int AddSorted(int id, bool unique, bool find);
        int Forward();
        int Extract();
        int MoveToFirst();
        int MoveToLast();
        void MarkCyclePt();
        int DataRelative(int offset);
        string Snapshot(int scenario, int step, int choice, int result);
    }

    private sealed class ForwardScenario : IScenario
    {
        private readonly IntrusiveForwardList<ForwardItem> list = new IntrusiveForwardList<ForwardItem>();
        private IntrusiveForwardList<ForwardItem>.Iterator it;

        public ForwardScenario()
        {
            it = new IntrusiveForwardList<ForwardItem>.Iterator(list);
        }

        public bool Empty() => list.Empty();
        public bool CurrentExtracted() => it.CurrentExtracted();
        public void Reset() => it.SetToList(list);
        public bool HasCyclePt() => it.cycle_pt != null;
        public bool ExtractedCyclePt() => it.ex_current_was_cycle_pt;
        public void Sort() => it.Sort((a, b) => (a.Id % 5).CompareTo(b.Id % 5));
        public void AddToEnd(int id) => it.AddToEnd(new ForwardItem(id));
        public void CloneIterator() => it = it.Clone();
        public void Clear() => list.Clear();
        public bool IsSorted()
        {
            ForwardItem link = list.last!.next!;
            while (link != list.last)
            {
                if (link.Id % 5 > link.next!.Id % 5)
                {
                    return false;
                }
                link = link.next!;
            }
            return true;
        }

        public int AddSorted(int id, bool unique, bool find)
        {
            ForwardItem item = new ForwardItem(id);
            if (find)
            {
                return list.AddSortedAndFind((a, b) => (a.Id % 5).CompareTo(b.Id % 5), unique, item).Id;
            }
            return list.AddSorted((a, b) => (a.Id % 5).CompareTo(b.Id % 5), unique, item) ? 1 : 0;
        }
        public int Backward() => throw new InvalidOperationException();
        public int Forward() => it.Forward()?.Id ?? -1;
        public int Extract() => it.Extract()?.Id ?? -1;
        public int MoveToFirst() => it.MoveToFirst()?.Id ?? -1;
        public int MoveToLast() => it.MoveToLast()?.Id ?? -1;
        public void MarkCyclePt() => it.MarkCyclePt();
        public int DataRelative(int offset) => it.DataRelative(offset).Id;

        public void Add(int choice, int id)
        {
            ForwardItem item = new ForwardItem(id);
            switch (choice)
            {
                case 0:
                    it.AddAfterThenMove(item);
                    break;
                case 1:
                    it.AddBeforeThenMove(item);
                    break;
                case 2:
                    it.AddAfterStayPut(item);
                    break;
                default:
                    it.AddBeforeStayPut(item);
                    break;
            }
        }

        private static string Id(ForwardItem? link)
        {
            return link == null ? "-" : link.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public string Snapshot(int scenario, int step, int choice, int result)
        {
            StringBuilder line = new StringBuilder();
            line.Append(scenario).Append(' ').Append(step).Append(' ').Append(choice).Append(' ');
            if (list.last != null)
            {
                ForwardItem? first = list.last.next;
                ForwardItem? link = first;
                do
                {
                    line.Append(Id(link)).Append(',');
                    link = link!.next;
                }
                while (link != first);
            }
            line.Append('|').Append(Id(it.prev)).Append(',').Append(Id(it.current)).Append(',');
            line.Append(Id(it.next)).Append(',').Append(Id(it.cycle_pt)).Append('|');
            line.Append(it.ex_current_was_last ? '1' : '0');
            line.Append(it.ex_current_was_cycle_pt ? '1' : '0');
            line.Append(it.started_cycling ? '1' : '0').Append('|');
            line.Append(it.AtFirst() ? '1' : '0');
            line.Append(it.AtLast() ? '1' : '0');
            line.Append(it.CycledList() ? '1' : '0');
            line.Append(it.CurrentExtracted() ? '1' : '0').Append('|');
            line.Append(result < 0 ? "-" : result.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return line.ToString();
        }
    }

    private sealed class DoublyScenario : IScenario
    {
        private readonly IntrusiveList<DoublyItem> list = new IntrusiveList<DoublyItem>();
        private IntrusiveList<DoublyItem>.Iterator it;

        public DoublyScenario()
        {
            it = new IntrusiveList<DoublyItem>.Iterator(list);
        }

        public bool Empty() => list.Empty();
        public bool CurrentExtracted() => it.CurrentExtracted();
        public void Reset() => it.SetToList(list);
        public bool HasCyclePt() => it.cycle_pt != null;
        public bool ExtractedCyclePt() => it.ex_current_was_cycle_pt;
        public void Sort() => it.Sort((a, b) => (a.Id % 5).CompareTo(b.Id % 5));
        public void AddToEnd(int id) => it.AddToEnd(new DoublyItem(id));
        public void CloneIterator() => it = it.Clone();
        public void Clear() => list.Clear();
        public bool IsSorted()
        {
            DoublyItem link = list.last!.next!;
            while (link != list.last)
            {
                if (link.Id % 5 > link.next!.Id % 5)
                {
                    return false;
                }
                link = link.next!;
            }
            return true;
        }

        public int AddSorted(int id, bool unique, bool find)
        {
            DoublyItem item = new DoublyItem(id);
            list.AddSorted((a, b) => (a.Id % 5).CompareTo(b.Id % 5), item);
            return 1;
        }
        public int Backward() => it.Backward()?.Id ?? -1;
        public int Forward() => it.Forward()?.Id ?? -1;
        public int Extract() => it.Extract()?.Id ?? -1;
        public int MoveToFirst() => it.MoveToFirst()?.Id ?? -1;
        public int MoveToLast() => it.MoveToLast()?.Id ?? -1;
        public void MarkCyclePt() => it.MarkCyclePt();
        public int DataRelative(int offset) => it.DataRelative(offset).Id;

        public void Add(int choice, int id)
        {
            DoublyItem item = new DoublyItem(id);
            switch (choice)
            {
                case 0:
                    it.AddAfterThenMove(item);
                    break;
                case 1:
                    it.AddBeforeThenMove(item);
                    break;
                case 2:
                    it.AddAfterStayPut(item);
                    break;
                default:
                    it.AddBeforeStayPut(item);
                    break;
            }
        }

        private static string Id(DoublyItem? link)
        {
            return link == null ? "-" : link.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public string Snapshot(int scenario, int step, int choice, int result)
        {
            StringBuilder line = new StringBuilder();
            line.Append(scenario).Append(' ').Append(step).Append(' ').Append(choice).Append(' ');
            if (list.last != null)
            {
                DoublyItem? first = list.last.next;
                DoublyItem? link = first;
                do
                {
                    line.Append(Id(link)).Append(',');
                    link = link!.next;
                }
                while (link != first);
            }
            line.Append('|').Append(Id(it.prev)).Append(',').Append(Id(it.current)).Append(',');
            line.Append(Id(it.next)).Append(',').Append(Id(it.cycle_pt)).Append('|');
            line.Append(it.ex_current_was_last ? '1' : '0');
            line.Append(it.ex_current_was_cycle_pt ? '1' : '0');
            line.Append(it.started_cycling ? '1' : '0').Append('|');
            line.Append(it.AtFirst() ? '1' : '0');
            line.Append(it.AtLast() ? '1' : '0');
            line.Append(it.CycledList() ? '1' : '0');
            line.Append(it.CurrentExtracted() ? '1' : '0').Append('|');
            line.Append(result < 0 ? "-" : result.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return line.ToString();
        }
    }

    private sealed class ConsScenario : IScenario
    {
        private readonly ConsList<ConsItem> list = new ConsList<ConsItem>();
        private ConsList<ConsItem>.Iterator it;

        public ConsScenario()
        {
            it = new ConsList<ConsItem>.Iterator(list);
        }

        public bool Empty() => list.Empty();
        public bool CurrentExtracted() => it.CurrentExtracted();
        public void Reset() => it.SetToList(list);
        public bool HasCyclePt() => it.cycle_pt != null;
        public bool ExtractedCyclePt() => it.ex_current_was_cycle_pt;
        public void Sort() => it.Sort((a, b) => (a.Id % 5).CompareTo(b.Id % 5));
        public void AddToEnd(int id) => it.AddToEnd(new ConsItem(id));
        public void CloneIterator() => it = it.Clone();
        public void Clear() => list.ShallowClear();
        public bool IsSorted()
        {
            ConsList<ConsItem>.Link link = list.last!.next!;
            while (link != list.last)
            {
                if (link.data!.Id % 5 > link.next!.data!.Id % 5)
                {
                    return false;
                }
                link = link.next!;
            }
            return true;
        }

        public int AddSorted(int id, bool unique, bool find)
        {
            ConsItem item = new ConsItem(id);
            return list.AddSorted((a, b) => (a.Id % 5).CompareTo(b.Id % 5), unique, item) ? 1 : 0;
        }
        public int Backward() => throw new InvalidOperationException();
        public int Forward() => it.Forward()?.Id ?? -1;
        public int Extract() => it.Extract()?.Id ?? -1;
        public int MoveToFirst() => it.MoveToFirst()?.Id ?? -1;
        public int MoveToLast() => it.MoveToLast()?.Id ?? -1;
        public void MarkCyclePt() => it.MarkCyclePt();
        public int DataRelative(int offset) => it.DataRelative(offset).Id;

        public void Add(int choice, int id)
        {
            ConsItem item = new ConsItem(id);
            switch (choice)
            {
                case 0:
                    it.AddAfterThenMove(item);
                    break;
                case 1:
                    it.AddBeforeThenMove(item);
                    break;
                case 2:
                    it.AddAfterStayPut(item);
                    break;
                default:
                    it.AddBeforeStayPut(item);
                    break;
            }
        }

        private static string Id(ConsList<ConsItem>.Link? link)
        {
            return link == null ? "-" : link.data!.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public string Snapshot(int scenario, int step, int choice, int result)
        {
            StringBuilder line = new StringBuilder();
            line.Append(scenario).Append(' ').Append(step).Append(' ').Append(choice).Append(' ');
            if (list.last != null)
            {
                ConsList<ConsItem>.Link? first = list.last.next;
                ConsList<ConsItem>.Link? link = first;
                do
                {
                    line.Append(Id(link)).Append(',');
                    link = link!.next;
                }
                while (link != first);
            }
            line.Append('|').Append(Id(it.prev)).Append(',').Append(Id(it.current)).Append(',');
            line.Append(Id(it.next)).Append(',').Append(Id(it.cycle_pt)).Append('|');
            line.Append(it.ex_current_was_last ? '1' : '0');
            line.Append(it.ex_current_was_cycle_pt ? '1' : '0');
            line.Append(it.started_cycling ? '1' : '0').Append('|');
            line.Append(it.AtFirst() ? '1' : '0');
            line.Append(it.AtLast() ? '1' : '0');
            line.Append(it.CycledList() ? '1' : '0');
            line.Append(it.CurrentExtracted() ? '1' : '0').Append('|');
            line.Append(result < 0 ? "-" : result.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return line.ToString();
        }
    }

    private interface IMulti
    {
        void Add(int index, int id);
        void Reset(int index, int list);
        void Last(int index);
        void Extract(int index);
        void Forward(int index);
        void Mark(int index);
        bool Cycled(int index);
        void Exchange(int first, int second);
        void CopyIterator(int source, int destination);
        void AddBefore(int index, int source);
        void AddAfter(int index, int source);
        void Sublist();
        void DeepCopy();
        void SortSource();
        void Subtract();
        void ShallowCopy();
        void PartialSublist();
        void Clear2();
        void SubtractAll();
        void SubtractSome();
        void AddSameData();
        bool AddExistingUnique();
        string Snapshot(int scenario, int step, string operation);
    }

    private sealed class ForwardMulti : IMulti
    {
        private readonly IntrusiveForwardList<ForwardItem>[] lists = { new IntrusiveForwardList<ForwardItem>(), new IntrusiveForwardList<ForwardItem>(), new IntrusiveForwardList<ForwardItem>() };
        private readonly IntrusiveForwardList<ForwardItem>.Iterator[] its;
        public ForwardMulti()
        {
            its = new[] { new IntrusiveForwardList<ForwardItem>.Iterator(lists[0]), new IntrusiveForwardList<ForwardItem>.Iterator(lists[1]), new IntrusiveForwardList<ForwardItem>.Iterator(lists[2]) };
        }
        public void Add(int index, int id) => its[index].AddToEnd(new ForwardItem(id));
        public void Reset(int index, int list) => its[index].SetToList(lists[list]);
        public void Last(int index) => its[index].MoveToLast();
        public void Extract(int index) => its[index].Extract();
        public void Forward(int index) => its[index].Forward();
        public void Mark(int index) => its[index].MarkCyclePt();
        public bool Cycled(int index) => its[index].CycledList();
        public void Exchange(int first, int second) => its[first].Exchange(its[second]);
        public void CopyIterator(int source, int destination) => its[destination] = its[source].Clone();
        public void AddBefore(int index, int source) => its[index].AddListBefore(lists[source]);
        public void AddAfter(int index, int source) => its[index].AddListAfter(lists[source]);
        public void Sublist() => lists[1].AssignToSublist(its[0], its[1]);
        public void DeepCopy() => lists[0].DeepCopy(lists[1], item => new ForwardItem(item.Id + 10000));
        public void SortSource() => throw new InvalidOperationException();
        public void Subtract() => throw new InvalidOperationException();
        public void ShallowCopy() => lists[2].ShallowCopy(lists[1]);
        public void PartialSublist() => lists[2].AssignToSublist(its[0], its[1]);
        public void Clear2() => lists[2].Clear();
        public void SubtractAll() => throw new InvalidOperationException();
        public void SubtractSome() => throw new InvalidOperationException();
        public void AddSameData() => throw new InvalidOperationException();
        public bool AddExistingUnique() => throw new InvalidOperationException();
        private static string Id(ForwardItem? link)
        {
            return link == null ? "-" : link.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        public string Snapshot(int scenario, int step, string operation)
        {
            StringBuilder line = new StringBuilder();
            line.Append("multi ").Append(scenario).Append(' ').Append(step).Append(' ').Append(operation);
            foreach (IntrusiveForwardList<ForwardItem> list in lists)
            {
                line.Append('|');
                if (list.last != null)
                {
                    ForwardItem? first = list.last.next;
                    ForwardItem? link = first;
                    do
                    {
                        line.Append(Id(link)).Append(',');
                        link = link!.next;
                    }
                    while (link != first);
                }
            }
            foreach (IntrusiveForwardList<ForwardItem>.Iterator it in its)
            {
                line.Append('|').Append(Id(it.prev)).Append(',').Append(Id(it.current)).Append(',');
                line.Append(Id(it.next)).Append(',').Append(Id(it.cycle_pt)).Append(':');
                line.Append(it.ex_current_was_last ? '1' : '0');
                line.Append(it.ex_current_was_cycle_pt ? '1' : '0');
                line.Append(it.started_cycling ? '1' : '0').Append(':');
                line.Append(it.AtFirst() ? '1' : '0');
                line.Append(it.AtLast() ? '1' : '0');
                line.Append(it.CycledList() ? '1' : '0');
                line.Append(it.CurrentExtracted() ? '1' : '0');
            }
            return line.ToString();
        }
    }

    private sealed class DoublyMulti : IMulti
    {
        private readonly IntrusiveList<DoublyItem>[] lists = { new IntrusiveList<DoublyItem>(), new IntrusiveList<DoublyItem>(), new IntrusiveList<DoublyItem>() };
        private readonly IntrusiveList<DoublyItem>.Iterator[] its;
        public DoublyMulti()
        {
            its = new[] { new IntrusiveList<DoublyItem>.Iterator(lists[0]), new IntrusiveList<DoublyItem>.Iterator(lists[1]), new IntrusiveList<DoublyItem>.Iterator(lists[2]) };
        }
        public void Add(int index, int id) => its[index].AddToEnd(new DoublyItem(id));
        public void Reset(int index, int list) => its[index].SetToList(lists[list]);
        public void Last(int index) => its[index].MoveToLast();
        public void Extract(int index) => its[index].Extract();
        public void Forward(int index) => its[index].Forward();
        public void Mark(int index) => its[index].MarkCyclePt();
        public bool Cycled(int index) => its[index].CycledList();
        public void Exchange(int first, int second) => its[first].Exchange(its[second]);
        public void CopyIterator(int source, int destination) => its[destination] = its[source].Clone();
        public void AddBefore(int index, int source) => its[index].AddListBefore(lists[source]);
        public void AddAfter(int index, int source) => its[index].AddListAfter(lists[source]);
        public void Sublist() => throw new InvalidOperationException();
        public void DeepCopy() => lists[1].DeepCopy(lists[0], item => new DoublyItem(item.Id + 10000));
        public void SortSource() => throw new InvalidOperationException();
        public void Subtract() => throw new InvalidOperationException();
        public void ShallowCopy() => lists[2].ShallowCopy(lists[1]);
        public void PartialSublist() => throw new InvalidOperationException();
        public void Clear2() => lists[2].Clear();
        public void SubtractAll() => throw new InvalidOperationException();
        public void SubtractSome() => throw new InvalidOperationException();
        public void AddSameData() => throw new InvalidOperationException();
        public bool AddExistingUnique() => throw new InvalidOperationException();
        private static string Id(DoublyItem? link)
        {
            return link == null ? "-" : link.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        public string Snapshot(int scenario, int step, string operation)
        {
            StringBuilder line = new StringBuilder();
            line.Append("multi ").Append(scenario).Append(' ').Append(step).Append(' ').Append(operation);
            foreach (IntrusiveList<DoublyItem> list in lists)
            {
                line.Append('|');
                if (list.last != null)
                {
                    DoublyItem? first = list.last.next;
                    DoublyItem? link = first;
                    do
                    {
                        line.Append(Id(link)).Append(',');
                        link = link!.next;
                    }
                    while (link != first);
                }
            }
            foreach (IntrusiveList<DoublyItem>.Iterator it in its)
            {
                line.Append('|').Append(Id(it.prev)).Append(',').Append(Id(it.current)).Append(',');
                line.Append(Id(it.next)).Append(',').Append(Id(it.cycle_pt)).Append(':');
                line.Append(it.ex_current_was_last ? '1' : '0');
                line.Append(it.ex_current_was_cycle_pt ? '1' : '0');
                line.Append(it.started_cycling ? '1' : '0').Append(':');
                line.Append(it.AtFirst() ? '1' : '0');
                line.Append(it.AtLast() ? '1' : '0');
                line.Append(it.CycledList() ? '1' : '0');
                line.Append(it.CurrentExtracted() ? '1' : '0');
            }
            return line.ToString();
        }
    }

    private sealed class ConsMulti : IMulti
    {
        private readonly ConsList<ConsItem>[] lists = { new ConsList<ConsItem>(), new ConsList<ConsItem>(), new ConsList<ConsItem>() };
        private readonly ConsList<ConsItem>.Iterator[] its;
        public ConsMulti()
        {
            its = new[] { new ConsList<ConsItem>.Iterator(lists[0]), new ConsList<ConsItem>.Iterator(lists[1]), new ConsList<ConsItem>.Iterator(lists[2]) };
        }
        public void Add(int index, int id) => its[index].AddToEnd(new ConsItem(id));
        public void Reset(int index, int list) => its[index].SetToList(lists[list]);
        public void Last(int index) => its[index].MoveToLast();
        public void Extract(int index) => its[index].Extract();
        public void Forward(int index) => its[index].Forward();
        public void Mark(int index) => its[index].MarkCyclePt();
        public bool Cycled(int index) => its[index].CycledList();
        public void Exchange(int first, int second) => its[first].Exchange(its[second]);
        public void CopyIterator(int source, int destination) => its[destination] = its[source].Clone();
        public void AddBefore(int index, int source) => its[index].AddListBefore(lists[source]);
        public void AddAfter(int index, int source) => its[index].AddListAfter(lists[source]);
        public void Sublist() => lists[1].AssignToSublist(its[0], its[1]);
        public void DeepCopy() => throw new InvalidOperationException();
        public void SortSource() => lists[1].Sort((a, b) => (a.Id % 5).CompareTo(b.Id % 5));
        public void Subtract() => lists[0].SetSubtract((a, b) => (a.Id % 5).CompareTo(b.Id % 5), true, lists[1], lists[2]);
        public void ShallowCopy() => lists[2].ShallowCopy(lists[1]);
        public void PartialSublist() => lists[2].AssignToSublist(its[0], its[1]);
        public void Clear2() => lists[2].ShallowClear();
        public void SubtractAll() => lists[0].SetSubtract((a, b) => (a.Id % 5).CompareTo(b.Id % 5), false, lists[1], lists[2]);
        public void SubtractSome() => lists[0].SetSubtract((a, b) => (a.Id % 5).CompareTo(b.Id % 5), true, lists[1], lists[2]);
        public void AddSameData() => lists[2].AddSorted((a, b) => (a.Id % 5).CompareTo(b.Id % 5), false, lists[1].last!.next!.data!);
        public bool AddExistingUnique() => lists[1].AddSorted((a, b) => (a.Id % 5).CompareTo(b.Id % 5), true, lists[1].last!.next!.data!);
        private static string Id(ConsList<ConsItem>.Link? link)
        {
            return link == null ? "-" : link.data!.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        public string Snapshot(int scenario, int step, string operation)
        {
            StringBuilder line = new StringBuilder();
            line.Append("multi ").Append(scenario).Append(' ').Append(step).Append(' ').Append(operation);
            foreach (ConsList<ConsItem> list in lists)
            {
                line.Append('|');
                if (list.last != null)
                {
                    ConsList<ConsItem>.Link? first = list.last.next;
                    ConsList<ConsItem>.Link? link = first;
                    do
                    {
                        line.Append(Id(link)).Append(',');
                        link = link!.next;
                    }
                    while (link != first);
                }
            }
            foreach (ConsList<ConsItem>.Iterator it in its)
            {
                line.Append('|').Append(Id(it.prev)).Append(',').Append(Id(it.current)).Append(',');
                line.Append(Id(it.next)).Append(',').Append(Id(it.cycle_pt)).Append(':');
                line.Append(it.ex_current_was_last ? '1' : '0');
                line.Append(it.ex_current_was_cycle_pt ? '1' : '0');
                line.Append(it.started_cycling ? '1' : '0').Append(':');
                line.Append(it.AtFirst() ? '1' : '0');
                line.Append(it.AtLast() ? '1' : '0');
                line.Append(it.CycledList() ? '1' : '0');
                line.Append(it.CurrentExtracted() ? '1' : '0');
            }
            return line.ToString();
        }
    }
    private static void CompareEdge(StreamReader expected, int kind, int size)
    {
        int scenario = 3000 + kind * 3 + size;
        IScenario world = kind switch
        {
            0 => new ForwardScenario(),
            1 => new DoublyScenario(),
            _ => new ConsScenario(),
        };
        int step = 0;
        void Check(int choice)
        {
            string actual = world.Snapshot(scenario, step, choice, -1);
            string? reference = expected.ReadLine();
            Assert.True(actual == reference,
                $"Edge scenario {scenario}, operation {step}:\nExpected: {reference ?? "<end of file>"}\nActual:   {actual}");
            step++;
        }
        for (int i = 0; i < size; i++)
        {
            world.AddToEnd(i + 1);
            Check(15);
        }
        world.MoveToFirst();
        Check(6);
        world.MarkCyclePt();
        Check(8);
        while (!world.Empty())
        {
            world.Extract();
            Check(5);
            world.Forward();
            Check(4);
        }
    }

    private static void CompareMulti(StreamReader expected, int scenario)
    {
        int kind = scenario % 3;
        ulong state = (ulong)scenario + 5001;
        int base_id = (int)(Next(ref state) % 100) * 100;
        int[] sizes = new int[3];
        for (int i = 0; i < 3; i++)
        {
            sizes[i] = 2 + (int)(Next(ref state) % 3);
        }
        if (scenario % 4 == 0)
        {
            sizes[2] = 0;
        }
        IMulti world = kind switch
        {
            0 => new ForwardMulti(),
            1 => new DoublyMulti(),
            _ => new ConsMulti(),
        };
        int step = 0;
        void Check(string operation)
        {
            string actual = world.Snapshot(scenario, step, operation);
            string? reference = expected.ReadLine();
            Assert.True(actual == reference,
                $"Multi scenario {scenario}, operation {step}:\nExpected: {reference ?? "<end of file>"}\nActual:   {actual}");
            step++;
        }
        for (int list = 0; list < 3; list++)
        {
            for (int i = 0; i < sizes[list]; i++)
            {
                world.Add(list, base_id + list * 10 + i + 1);
                Check("add");
            }
        }
        world.Reset(0, 0);
        Check("reset0");
        world.Reset(1, 1);
        Check("reset1");
        world.Reset(2, 2);
        Check("reset2");
        world.Last(0);
        Check("last0");
        world.Exchange(0, 1);
        Check("exchange_cross");
        world.Reset(0, 0);
        Check("reset0");
        world.Reset(1, 0);
        Check("reset1");
        world.Last(1);
        Check("last1");
        world.Exchange(0, 1);
        Check("exchange_ends");
        world.Reset(0, 0);
        Check("reset0");
        world.Reset(1, 0);
        Check("reset1");
        world.Forward(1);
        Check("forward1");
        world.Exchange(0, 1);
        Check("exchange_adjacent");
        world.Reset(0, 0);
        Check("reset0");
        world.Reset(1, 0);
        Check("reset1");
        if (scenario % 5 == 0 && sizes[0] + sizes[1] + sizes[2] >= 5)
        {
            if (scenario % 2 == 0)
            {
                world.Last(0);
                Check("last0");
            }
            world.Extract(0);
            Check("extract0");
        }
        world.AddBefore(0, 2);
        Check("before2");
        world.Reset(2, 2);
        Check("reset2");
        world.AddAfter(0, 1);
        Check("after1");
        world.Reset(0, 0);
        Check("reset0");
        world.CopyIterator(0, 1);
        Check("copy0to1");
        world.Forward(1);
        Check("forward1");
        world.Forward(1);
        Check("forward1");
        world.Exchange(0, 1);
        Check("exchange_nonadjacent");
        world.Reset(0, 0);
        Check("reset0");
        world.Mark(0);
        Check("mark0");
        while (!world.Cycled(0))
        {
            world.Forward(0);
            Check("forward0");
        }
        for (int i = 0; i < 12; i++)
        {
            world.Forward(0);
            Check("forward0");
        }
        world.Reset(0, 0);
        Check("reset0");
        world.Reset(1, 0);
        Check("reset1");
        world.Last(1);
        Check("last1");
        if (kind != 1)
        {
            world.Mark(0);
            Check("mark0");
            world.Mark(1);
            Check("mark1");
            world.Sublist();
            Check("sublist");
            world.Reset(0, 0);
            Check("reset0");
            world.Reset(1, 0);
            Check("reset1");
            world.AddAfter(0, 1);
            Check("after_empty0");
            world.Reset(1, 1);
            Check("reset1_1");
            world.AddBefore(1, 0);
            Check("before_empty1");
            world.Reset(0, 0);
            Check("reset0");
            world.Reset(1, 0);
            Check("reset1");
        }
        else
        {
            world.AddAfter(2, 0);
            Check("after_empty2");
            world.Reset(1, 0);
            Check("reset1");
            world.AddBefore(1, 2);
            Check("before_empty0");
            world.Reset(0, 0);
            Check("reset0");
            world.Reset(1, 0);
            Check("reset1");
            world.Reset(2, 2);
            Check("reset2");
        }
        if (kind == 2)
        {
            world.SortSource();
            Check("sort_source");
            world.Subtract();
            Check("subtract");
        }
        else
        {
            world.DeepCopy();
            Check("deep");
        }
        if (kind != 1)
        {
            world.Reset(0, 0);
            Check("reset0");
            world.Reset(1, 0);
            Check("reset1");
            if (scenario % 2 == 0)
            {
                world.Last(0);
                Check("last0");
                world.Forward(1);
                Check("forward1");
            }
            else
            {
                world.Forward(0);
                Check("forward0");
                for (int i = 0; i < 3; i++)
                {
                    world.Forward(1);
                    Check("forward1");
                }
            }
            world.Mark(0);
            Check("mark0");
            world.Mark(1);
            Check("mark1");
            world.PartialSublist();
            Check("partial_sublist");
            world.Clear2();
            Check("clear2");
        }
        if (kind == 2)
        {
            world.Reset(0, 1);
            Check("reset0_1");
            world.Reset(1, 1);
            Check("reset1_1");
            world.AddSameData();
            Check("same_data_first");
            world.SubtractSome();
            Check("subtract_some");
            world.AddSameData();
            Check("same_data_second");
            world.Clear2();
            Check("clear2");
        }
        world.ShallowCopy();
        Check("shallow");
        if (kind == 2)
        {
            bool added = world.AddExistingUnique();
            Check(added ? "duplicate_added" : "duplicate_rejected");
            world.SubtractAll();
            Check("subtract_all");
        }
    }

    private static uint Next(ref ulong state)
    {
        state = unchecked(state * 6364136223846793005UL + 1442695040888963407UL);
        return (uint)(state >> 33);
    }

    [Fact]
    public void NativeScenariosMatch()
    {
        string? path = Environment.GetEnvironmentVariable("TESS_LISTS_EXPECTED");
        if (string.IsNullOrEmpty(path))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_LISTS_EXPECTED is required in CI.");
            output.WriteLine("TESS_LISTS_EXPECTED is not set; native list comparison was not run.");
            return;
        }
        using StreamReader expected = new StreamReader(path);
        for (int scenario = 0; scenario < 3000; scenario++)
        {
            IScenario world = (scenario % 3) switch
            {
                0 => new ForwardScenario(),
                1 => new DoublyScenario(),
                _ => new ConsScenario(),
            };
            bool need_reset = false;
            bool empty_ready = true;
            ulong state = (ulong)scenario + 1;
            int operations = 50 + (int)(Next(ref state) % 151);
            for (int step = 0; step < operations; step++)
            {
                int choice = (int)(Next(ref state) % 20);
                if (need_reset)
                {
                    choice = 20;
                    need_reset = false;
                }
                else if (world.Empty())
                {
                    if (empty_ready)
                    {
                        choice %= 4;
                    }
                    else
                    {
                        choice = 20;
                    }
                }
                else if (world.CurrentExtracted())
                {
                    choice %= 5;
                    if (world.ExtractedCyclePt() && (choice == 2 || choice == 3))
                    {
                        choice = 4;
                    }
                }
                if (choice == 13 && world.HasCyclePt())
                {
                    choice = 4;
                }
                if (choice == 14 && scenario % 3 != 1)
                {
                    choice = 4;
                }
                if ((choice == 18 || choice == 19) && !world.IsSorted())
                {
                    choice = 4;
                }
                if (choice == 19 && scenario % 3 != 0)
                {
                    choice = 18;
                }
                int result = -1;
                if (choice < 4)
                {
                    world.Add(choice, step + 1);
                }
                else
                {
                    switch (choice)
                    {
                        case 4:
                            result = world.Forward();
                            break;
                        case 5:
                            result = world.Extract();
                            break;
                        case 6:
                            result = world.MoveToFirst();
                            break;
                        case 7:
                            result = world.MoveToLast();
                            break;
                        case 8:
                            world.MarkCyclePt();
                            break;
                        case 9:
                        case 10:
                        case 11:
                        case 12:
                            result = world.DataRelative(choice - 10);
                            break;
                        case 13:
                            world.Sort();
                            break;
                        case 14:
                            result = world.Backward();
                            break;
                        case 15:
                            world.AddToEnd(step + 1);
                            break;
                        case 16:
                            world.CloneIterator();
                            break;
                        case 17:
                            world.Clear();
                            break;
                        case 18:
                        case 19:
                            result = world.AddSorted(step + 1, step % 2 == 0, choice == 19);
                            need_reset = true;
                            break;
                        default:
                            world.Reset();
                            empty_ready = true;
                            break;
                    }
                }
                if ((choice == 5 || choice == 17) && world.Empty())
                {
                    empty_ready = false;
                }
                string actual = world.Snapshot(scenario, step, choice, result);
                string? reference = expected.ReadLine();
                Assert.True(actual == reference,
                    $"Scenario {scenario}, operation {step}:\nExpected: {reference ?? "<end of file>"}\nActual:   {actual}");
            }
        }
        for (int size = 0; size < 3; size++)
        {
            for (int kind = 0; kind < 3; kind++)
            {
                CompareEdge(expected, kind, size);
            }
        }
        for (int scenario = 0; scenario < 3000; scenario++)
        {
            CompareMulti(expected, scenario);
        }
        Assert.Null(expected.ReadLine());
    }
}
